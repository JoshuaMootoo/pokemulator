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

    /// <summary>Which box is the current one, counting from zero.</summary>
    protected abstract int CurrentBoxNumber { get; }

    protected abstract bool CanBeShiny { get; }

    /// <summary>Whether there is a save of this playthrough, so that the app can bring it up to date.</summary>
    protected abstract bool HasSave { get; }

    /// <summary>Whether the player is between tiles. Saving then would leave them there.</summary>
    protected abstract bool IsMidStep { get; }

    /// <summary>Saves the game exactly as the game itself does, from where the player stands.</summary>
    protected abstract void SaveGame();

    /// <summary>Sums up a changed box, in the games that do.</summary>
    protected virtual void OnBoxChanged(PokemonList box) { }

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

    public abstract (int Reached, int Next)? ExperienceAround(int species, int level);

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

    public IReadOnlyList<PcBox> ReadStorage()
    {
        int current = CurrentBoxNumber;
        List<PokemonList> boxes = BoxesInOrder();
        bool hasSave = HasSave;
        return [.. boxes.Select(box =>
        {
            var slots = new Pokemon?[box.Capacity];
            List<GameBoyPokemon>? found = ReadList(box);
            (found ?? []).ToArray().CopyTo(slots, 0);
            bool isCurrent = box == CurrentBox;
            return new PcBox($"Box {(isCurrent ? current : boxes.IndexOf(box)) + 1}", slots, isCurrent || (hasSave && found is not null), !isCurrent);
        })];
    }

    private List<PokemonList> BoxesInOrder()
    {
        List<PokemonList> boxes = [.. Boxes];
        boxes.RemoveAt(0);
        boxes.Insert(Math.Min(CurrentBoxNumber, boxes.Count), CurrentBox);
        return boxes;
    }

    public BoxMoveResult TryMove(BoxMove move)
    {
        if (Read() is not { PlayerIsFree: true, PartyIsBorrowed: false } || ReadList(Party) is not { } party)
            return BoxMoveResult.Busy;

        // While the other boxes do not exist yet, the current one is the only one there is, whatever its number.
        List<PokemonList> boxes = BoxesInOrder();
        PokemonList current = move.BoxedKey is null ? boxes.ElementAtOrDefault(move.Box) : Find(move.BoxedKey) is (var holder, _, _) ? holder : default;
        if (current == default || current == Party)
            return BoxMoveResult.Gone;
        bool savesGame = current != CurrentBox;
        if (ReadList(current) is not { } box)
            return savesGame ? BoxMoveResult.OtherBox : BoxMoveResult.Busy;
        int from = party.FindIndex(p => p.Key == move.PartyKey), to = box.FindIndex(p => p.Key == move.BoxedKey);
        if (move.PartyKey is not null && from < 0)
            return BoxMoveResult.Gone;
        if (move.BoxedKey is not null && to < 0)
            return BoxMoveResult.Gone;
        if (move.PartyKey is null && party.Count >= PartySlots)
            return BoxMoveResult.PartyFull;
        if (move.BoxedKey is null && box.Count >= current.Capacity)
            return BoxMoveResult.BoxFull;
        if (move.PartyKey is not null && HoldsMail(Party.PokemonAt(from)))
            return BoxMoveResult.HoldsMail;
        if (savesGame && !HasSave)
            return BoxMoveResult.OtherBox;
        if (savesGame && IsMidStep)
            return BoxMoveResult.Busy;

        Entry? leaving = move.PartyKey is null ? null : ReadEntry(Party, from), joining = move.BoxedKey is null ? null : ReadEntry(current, to);
        if (joining is not null)
        {
            joining = joining with { Raw = ForParty(joining.Raw, box[to]) };
            Span<byte> hp = joining.Raw.AsSpan(Shape.Hp);
            if (move.Hp is { } wanted && wanted < BinaryPrimitives.ReadUInt16BigEndian(hp))
                BinaryPrimitives.WriteUInt16BigEndian(hp, (ushort)wanted);
        }
        if (leaving is not null)
            leaving = leaving with { Raw = ForBox(leaving.Raw) };

        if (joining is not null)
            WriteEntry(Party, leaving is null ? party.Count : from, joining);
        else
            Remove(Party, from, party.Count);
        if (leaving is not null)
            WriteEntry(current, joining is null ? box.Count : to, leaving);
        else
            Remove(current, to, box.Count);
        SetCount(Party, party.Count + (joining is null ? 0 : 1) - (leaving is null ? 0 : 1));
        SetCount(current, box.Count + (leaving is null ? 0 : 1) - (joining is null ? 0 : 1));
        if (savesGame)
        {
            OnBoxChanged(current);
            SaveGame();
        }
        return BoxMoveResult.Done;
    }

    public virtual bool IsFaintedInPc(string key) => false;

    /// <summary>Everything a list has about one Pokemon.</summary>
    private sealed record Entry(byte Species, byte[] Raw, byte[] TrainerName, byte[] Nickname);

    private Entry ReadEntry(PokemonList list, int slot) => new(Memory.ReadU8(list.SpeciesOf(slot)), ReadBytes(list.PokemonAt(slot), list.PokemonSize),
        ReadBytes(list.TrainerNameOf(slot), PokemonList.NameSize), ReadBytes(list.NicknameOf(slot), PokemonList.NameSize));

    private void WriteEntry(PokemonList list, int slot, Entry entry)
    {
        Memory.Write(list.SpeciesOf(slot), [entry.Species]);
        Memory.Write(list.PokemonAt(slot), entry.Raw);
        Memory.Write(list.TrainerNameOf(slot), entry.TrainerName);
        Memory.Write(list.NicknameOf(slot), entry.Nickname);
    }

    /// <summary>Moves everyone after a Pokemon up one place.</summary>
    private void Remove(PokemonList list, int slot, int count)
    {
        for (; slot < count - 1; slot++)
        {
            WriteEntry(list, slot, ReadEntry(list, slot + 1));
            if (list == Party)
                SwapExtras(slot, slot + 1);
        }
    }

    private void SetCount(PokemonList list, int count)
    {
        const byte end = 0xFF;
        Memory.Write(list.Address, [(byte)count]);
        Memory.Write(list.SpeciesOf(count), [end]);
    }

    protected byte[] ReadBytes(uint address, int length)
    {
        var data = new byte[length];
        Memory.Read(address, data);
        return data;
    }

    /// <summary>The PC keeps the same data without the stats, and the level somewhere else.</summary>
    private byte[] ForBox(byte[] raw)
    {
        byte[] boxed = raw[..Shape.BoxSize];
        boxed[Shape.BoxLevel] = raw[Shape.Level];
        return boxed;
    }

    /// <summary>Adds what the game works out when a Pokemon leaves the PC.</summary>
    private byte[] ForParty(byte[] boxed, GameBoyPokemon pokemon)
    {
        var raw = new byte[Shape.PartySize];
        boxed.CopyTo(raw, 0);
        raw[Shape.Level] = (byte)pokemon.Level;
        AddStats(pokemon, raw);
        return raw;
    }

    /// <summary>Works out a Pokemon's stats from the rest, and its HP if the PC does not keep that.</summary>
    protected abstract void AddStats(GameBoyPokemon pokemon, Span<byte> raw);

    /// <summary>The PC does not take Pokemon that hold mail.</summary>
    protected virtual bool HoldsMail(uint pokemon) => false;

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

    /// <summary>Reads the two lines of the message box off the screen.</summary>
    /// <param name="screen">Where the game keeps which tile goes where.</param>
    protected string ReadBattleText(uint screen)
    {
        const int width = 20, firstLine = 14, secondLine = 16;
        const byte arrow = 0xEE, space = 0x7F;
        Span<byte> line = stackalloc byte[width - 2];
        string text = "";
        foreach (int row in (ReadOnlySpan<int>)[firstLine, secondLine])
        {
            Memory.Read(screen + (uint)(row * width + 1), line);
            line.Replace(arrow, space); // Waiting for a button.
            text += GameBoyText.Decode(line) + " ";
        }
        return text.Trim();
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
            BinaryPrimitives.ReadUInt16BigEndian(raw[Shape.TrainerId..]), nickname) with { IsEgg = isEgg, Experience = Formulas.ReadExperience(raw[Shape.Experience..]),
                Condition = inParty ? Conditions.FromFlags(raw[Shape.Status]) : Condition.None };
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
