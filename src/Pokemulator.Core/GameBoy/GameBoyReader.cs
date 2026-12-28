using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy;

/// <summary>The parts of reading a game that both Game Boy generations share.</summary>
internal abstract class GameBoyReader(IGameMemory memory, GameData data, PokemonShape shape, PokemonList party) : IGameReader
{
    protected const int PartySlots = 6;
    private const byte Egg = 0xFD;
    private const int MostSpecies = 251;

    private GameBoyPokemon? _enemyLastTime;
    private GameBoyPokemon? _wild;
    private bool _wildWasCaught;

    public GameData Data { get; } = data;

    protected IGameMemory Memory { get; } = memory;

    protected PokemonShape Shape { get; } = shape;

    protected PokemonList Party { get; } = party;

    /// <summary>The box that a catch goes to when the party is full.</summary>
    protected abstract PokemonList CurrentBox { get; }

    /// <summary>Every box, with the current one first.</summary>
    protected abstract IEnumerable<PokemonList> Boxes { get; }

    protected abstract bool CanBeShiny { get; }

    public abstract GameSnapshot? Read();

    protected abstract PokemonSheet ReadSheet(GameBoyPokemon pokemon, ReadOnlySpan<byte> raw, bool inParty);

    /// <summary>Turns off the offer to switch Pokemon after beating one of a trainer's.</summary>
    public abstract void UseSetMode();

    public IReadOnlyList<Pokemon> ReadBoxes() => [.. Boxes.SelectMany(box => ReadList(box) ?? [])];

    public PokemonSheet? ReadSheet(string key)
    {
        if (Find(key) is not (var list, var slot, var pokemon))
            return null;
        Span<byte> raw = stackalloc byte[list.PokemonSize];
        Memory.Read(list.PokemonAt(slot), raw);
        return ReadSheet(pokemon, raw, list == Party);
    }

    public bool CanEncode(string name) => GameBoyText.CanEncode(name);

    public bool TryRename(string key, string name)
    {
        if (name.Length > Pokemon.NicknameLength || !CanEncode(name) || Read() is not { PlayerIsFree: true, PartyIsBorrowed: false }
            || Find(key) is not (var list, var slot, { IsEgg: false } pokemon))
            return false;

        Span<byte> encoded = stackalloc byte[PokemonList.NameSize];
        encoded.Fill(GameBoyText.Terminator);
        if (string.IsNullOrWhiteSpace(name))
            Memory.Read(SpeciesNameAddress(pokemon.Species), encoded[..Pokemon.NicknameLength]);
        else
            GameBoyText.Encode(name).CopyTo(encoded);
        Memory.Write(list.NicknameOf(slot), encoded);
        return true;
    }

    public bool TrySwapParty(string firstKey, string secondKey)
    {
        if (Read() is not { PlayerIsFree: true, PartyIsBorrowed: false }
            || ReadList(Party) is not { } party)
            return false;
        int first = party.FindIndex(p => p.Key == firstKey), second = party.FindIndex(p => p.Key == secondKey);
        if (first < 0 || second < 0)
            return false;

        SwapBytes(Party.SpeciesOf(first), Party.SpeciesOf(second), 1);
        SwapBytes(Party.PokemonAt(first), Party.PokemonAt(second), Shape.PartySize);
        SwapBytes(Party.TrainerNameOf(first), Party.TrainerNameOf(second), PokemonList.NameSize);
        SwapBytes(Party.NicknameOf(first), Party.NicknameOf(second), PokemonList.NameSize);
        SwapExtras(first, second);
        return true;
    }

    /// <summary>Takes away any HP the given party members have been healed.</summary>
    public void KeepFainted(IReadOnlyCollection<string> keys)
    {
        if (keys.Count == 0 || ReadList(Party) is not { } party)
            return;
        for (int slot = 0; slot < party.Count; slot++)
        {
            if (party[slot].Hp > 0 && keys.Contains(party[slot].Key))
                Memory.Write(Party.PokemonAt(slot) + (uint)Shape.Hp, [0, 0]);
        }
    }

    /// <summary>What was caught in a contest that is still going on, if there is such a thing.</summary>
    protected virtual GameBoyPokemon? ReadContestCatch() => null;

    /// <summary>Swaps anything else kept for each party member, such as mail.</summary>
    protected virtual void SwapExtras(int first, int second) { }

    /// <summary>Where the game keeps a species name, padded to ten characters.</summary>
    protected abstract uint SpeciesNameAddress(int species);

    /// <summary>Returns null if the list does not add up, because the game is part way through changing it.</summary>
    protected List<GameBoyPokemon>? ReadList(PokemonList list)
    {
        int count = Memory.ReadU8(list.Address);
        if (count > list.Capacity)
            return null;
        var found = new List<GameBoyPokemon>(count);
        Span<byte> raw = stackalloc byte[list.PokemonSize];
        for (int slot = 0; slot < count; slot++)
        {
            Memory.Read(list.PokemonAt(slot), raw);
            byte listed = Memory.ReadU8(list.SpeciesOf(slot));
            bool isEgg = listed == Egg;
            if (Decode(raw, list == Party, isEgg, Memory.ReadText(list.NicknameOf(slot), PokemonList.NameSize)) is not { } pokemon
                || (!isEgg && listed != pokemon.Species))
                return null;
            found.Add(pokemon);
        }
        return found;
    }

    /// <summary>Keeps an eye on the opponent, and once a wild battle is over, on whether it was caught.</summary>
    protected GameBoyPokemon? WatchEnemy(bool inBattle, bool isWild, GameBoyPokemon? enemy, bool isTransformed)
    {
        if (!inBattle)
        {
            _enemyLastTime = null;
            if (_wild is { } wild)
            {
                _wildWasCaught = (ReadList(Party) ?? []).Concat(ReadList(CurrentBox) ?? []).Append(ReadContestCatch()).Any(p => p?.Key == wild.Key);
                _wild = null;
            }
            return null;
        }

        // For a moment as a battle starts, the last opponent is still there. Believe what holds still.
        bool settled = enemy is not null && enemy.Key == _enemyLastTime?.Key && enemy.Level == _enemyLastTime.Level;
        _enemyLastTime = enemy;
        if (!settled || (isTransformed && _wild is not null))
            return _wild;
        if (isWild)
            _wild = enemy;
        return enemy;
    }

    /// <summary>How the last battle went. Only means something just after one.</summary>
    protected BattleOutcome OutcomeWith(IReadOnlyList<Pokemon> party) =>
        party.Any(p => !p.IsEgg) && party.All(p => p.IsEgg || p.Hp == 0) ? BattleOutcome.Lost
        : _wildWasCaught ? BattleOutcome.Caught : BattleOutcome.Won;

    protected GameBoyPokemon? Decode(ReadOnlySpan<byte> raw, bool inParty, bool isEgg, string nickname)
    {
        int species = raw[0], level = raw[inParty ? Shape.Level : Shape.BoxLevel];
        int hp = inParty ? BinaryPrimitives.ReadUInt16BigEndian(raw[Shape.Hp..]) : 0;
        int maxHp = inParty ? BinaryPrimitives.ReadUInt16BigEndian(raw[Shape.MaxHp..]) : 0;
        if (species is 0 or > MostSpecies || level is 0 or > Formulas.MaxLevel || (inParty && (maxHp is 0 or > 999 || hp > maxHp)))
            return null;
        return Make(species, level, hp, maxHp, BinaryPrimitives.ReadUInt16BigEndian(raw[Shape.Dvs..]),
            BinaryPrimitives.ReadUInt16BigEndian(raw[Shape.TrainerId..]), nickname) with { IsEgg = isEgg };
    }

    protected GameBoyPokemon Make(int species, int level, int hp, int maxHp, ushort dvs, ushort trainerId, string nickname) => new()
    {
        Species = species,
        Nickname = nickname,
        IsEgg = false,
        Level = level,
        Hp = hp,
        MaxHp = maxHp,
        Dvs = dvs,
        OriginalTrainerId = trainerId,
        EvolutionLine = Data.LineOf(species),
        CanBeShiny = CanBeShiny,
    };

    protected bool ReadBit(uint address, int bit) => (Memory.ReadU8(address + (uint)bit / 8) >> bit % 8 & 1) != 0;

    /// <summary>Whether a bag pocket, which lists each item and how many, holds an item.</summary>
    protected bool Holds(uint pocket, int slots, Func<byte, bool> isWanted)
    {
        int count = Math.Min((int)Memory.ReadU8(pocket), slots);
        return Enumerable.Range(0, count).Any(i => isWanted(Memory.ReadU8(pocket + 1 + (uint)i * 2)));
    }

    protected void SwapBytes(uint first, uint second, int length)
    {
        Span<byte> one = stackalloc byte[length], other = stackalloc byte[length];
        Memory.Read(first, one);
        Memory.Read(second, other);
        Memory.Write(first, other);
        Memory.Write(second, one);
    }

    private (PokemonList List, int Slot, GameBoyPokemon Pokemon)? Find(string key)
    {
        foreach (PokemonList list in Boxes.Prepend(Party))
        {
            if (ReadList(list) is { } found && found.FindIndex(p => p.Key == key) is >= 0 and var slot)
                return (list, slot, found[slot]);
        }
        return null;
    }
}
