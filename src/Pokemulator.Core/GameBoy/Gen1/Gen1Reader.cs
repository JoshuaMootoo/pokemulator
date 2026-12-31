using System.Buffers.Binary;
using System.Numerics;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.GameBoy.Gen1;

/// <summary>Reads game state out of Red, Blue or Yellow while it runs.</summary>
internal sealed class Gen1Reader : GameBoyReader
{
    private const int BoxesPerBank = 6, BoxSize = 0x462;
    private const uint SaveMemory = 0xA000;

    private const int NoType = 9; // Types before this are physical and those after are special.

    private readonly Gen1Tables _tables;

    private Gen1Reader(IGameMemory memory, Gen1Layout layout, Gen1Tables tables)
        : base(memory, tables.Data, PokemonShape.Gen1, layout.Party)
    {
        Layout = layout;
        _tables = tables;
    }

    public Gen1Layout Layout { get; }

    protected override PokemonList CurrentBox => Layout.CurrentBox;

    protected override int CurrentBoxNumber => Memory.ReadU8(Layout.BoxNumber) & 0x7F;

    protected override bool CanBeShiny => false;

    protected override bool HasSave => Memory.ReadU16(Gen1Layout.SavedPlayerId) == Memory.ReadU16(Layout.PlayerId)
        && Memory.ReadU8(Gen1Layout.SaveSum) == Sum(Gen1Layout.SavedName, (int)(Gen1Layout.SaveSum - Gen1Layout.SavedName));

    protected override bool IsMidStep => Memory.ReadU8(Layout.StepsLeft) != 0;

    protected override void SaveGame()
    {
        foreach (SaveCopy copy in Layout.Save)
            copy.Run(Memory);
        Memory.Write(Gen1Layout.SaveSum, [Sum(Gen1Layout.SavedName, (int)(Gen1Layout.SaveSum - Gen1Layout.SavedName))]);
    }

    /// <summary>Each bank of boxes ends with a sum of all six, and then one for each.</summary>
    protected override void OnBoxChanged(PokemonList box)
    {
        uint bank = box.Address & 0xFFFF0000 | SaveMemory, sums = bank + BoxesPerBank * BoxSize;
        Memory.Write(sums, [Sum(bank, BoxesPerBank * BoxSize)]);
        for (uint i = 0; i < BoxesPerBank; i++)
            Memory.Write(sums + 1 + i, [Sum(bank + i * BoxSize, BoxSize)]);
    }

    private byte Sum(uint address, int length)
    {
        var data = new byte[length];
        Memory.Read(address, data);
        byte sum = 0;
        foreach (byte value in data)
            sum += value;
        return (byte)~sum;
    }

    /// <summary>The current box is kept with the party. The rest are in the save, once the player has first changed box.</summary>
    protected override IEnumerable<PokemonList> Boxes
    {
        get
        {
            yield return CurrentBox;
            const int boxes = 12;
            const uint firstBank = 2;
            byte number = Memory.ReadU8(Layout.BoxNumber);
            if ((number & 0x80) == 0)
                yield break;
            for (int box = 0; box < boxes; box++)
            {
                if (box != (number & 0x7F))
                    yield return CurrentBox with { Address = (firstBank + (uint)(box / BoxesPerBank)) << 16 | SaveMemory + (uint)(box % BoxesPerBank * BoxSize) };
            }
        }
    }

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static Gen1Reader? TryCreate(IGameMemory memory) =>
        Gen1Layout.For(memory) is { } layout ? new Gen1Reader(memory, layout, new Gen1Tables(memory, layout)) : null;

    public override GameSnapshot? Read()
    {
        const uint anyTrainer = 0x10000; // Keeps a player whose number is zero apart from no player at all.
        string name = Memory.ReadText(Layout.PlayerName, PokemonList.NameSize);
        if (Memory.ReadU8(Layout.PlayerName) == 0 || name.Length == 0 || ReadList(Party) is not { } party)
            return null;

        const int wild = 1, trainer = 2;
        int battle = Memory.ReadU8(Layout.InBattle), map = Memory.ReadU8(Layout.CurrentMap);
        bool inBattle = battle is wild or trainer;
        bool isTransformed = (Memory.ReadU8(Layout.EnemyStatus) & 0b1000) != 0;
        byte badges = Memory.ReadU8(Layout.Badges);
        // The clock runs once the opening is over, and the font is loaded whenever there is a menu or message.
        bool inOverworld = !inBattle && (Memory.ReadU8(Layout.ClockRunning) & 1) != 0 && (Memory.ReadU8(Layout.FontLoaded) & 1) == 0;
        GameBoyPokemon? enemy = WatchEnemy(inBattle, battle == wild, inBattle ? ReadEnemy() : null, isTransformed);

        return new GameSnapshot
        {
            TrainerId = anyTrainer | Memory.ReadU16BigEndian(Layout.PlayerId),
            PlayerName = name,
            Area = _tables.AreaOf(map),
            InOverworld = inOverworld,
            PlayerIsFree = inOverworld && Memory.ReadU8(Layout.IgnoredButtons) == 0 && Memory.ReadU8(Layout.ScriptedMovement) == 0,
            InBattle = inBattle,
            BattleTypes = inBattle ? ReadBattleTypes(battle == trainer, map) : BattleTypes.None,
            BattleText = inBattle ? ReadBattleText(Layout.Screen) : null,
            BattleOutcome = OutcomeWith(party),
            Party = party,
            Enemy = enemy,
            Badges = BitOperations.PopCount(badges),
            NextBoss = NextBoss(badges),
            HasPokeBalls = HasInBag(item => item is >= 1 and <= 4),
        };
    }

    public override void UseSetMode()
    {
        const byte setMode = 1 << 6;
        byte options = Memory.ReadU8(Layout.Options);
        if ((options & setMode) == 0)
            Memory.Write(Layout.Options, [(byte)(options | setMode)]);
    }

    protected override uint SpeciesNameAddress(int species) =>
        Layout.SpeciesNames + (uint)((species - 1) * Gen1Tables.SpeciesNameLength);

    public override (int Reached, int Next)? ExperienceAround(int species, int level)
    {
        const int growthRates = 6;
        Span<byte> growth = stackalloc byte[4];
        Memory.Read(Layout.GrowthRates + (uint)Math.Min((int)Memory.ReadU8(_tables.BaseStatsOf(species) + 19), growthRates - 1) * 4, growth);
        return (Formulas.Experience(growth, level), Formulas.Experience(growth, level + 1));
    }

    protected override PokemonSheet ReadSheet(GameBoyPokemon pokemon, ReadOnlySpan<byte> raw, bool inParty)
    {
        Span<byte> info = stackalloc byte[28], growth = stackalloc byte[4];
        Memory.Read(_tables.BaseStatsOf(pokemon.Species), info);
        const int growthRates = 6;
        Memory.Read(Layout.GrowthRates + (uint)Math.Min((int)info[19], growthRates - 1) * 4, growth);
        int experience = Formulas.ReadExperience(raw[Shape.Experience..]);
        string first = _tables.TypeName(info[6]), second = _tables.TypeName(info[7]);

        return new PokemonSheet
        {
            Pokemon = pokemon,
            Species = Data.SpeciesName(pokemon.Species),
            Level = pokemon.Level,
            InParty = inParty,
            Gender = Gender.None,
            Types = first == second ? [first] : [first, second],
            Ability = null,
            AbilityDescription = null,
            Nature = null,
            CanHoldItems = false,
            HeldItem = null,
            Status = Conditions.FromFlags(raw[Shape.Status]).Name(),
            Met = null,
            Friendship = null,
            ExperienceToNextLevel = pokemon.Level >= Formulas.MaxLevel ? null : Math.Max(0, Formulas.Experience(growth, pokemon.Level + 1) - experience),
            UsesOldStats = true,
            Stats = ReadStats(pokemon, raw, info, inParty),
            Moves = ReadMoves(raw),
            NextMove = _tables.NextMove(pokemon.Species, pokemon.Level),
        };
    }

    public override bool IsFaintedInPc(string key)
    {
        List<GameBoyPokemon> box = ReadList(CurrentBox) ?? [];
        int slot = box.FindIndex(p => p.Key == key);
        return slot >= 0 && Memory.ReadU16(CurrentBox.PokemonAt(slot) + (uint)Shape.Hp) == 0;
    }

    /// <remarks>These games also keep HP and status in the PC, so nobody is healed there.</remarks>
    protected override void AddStats(GameBoyPokemon pokemon, Span<byte> raw)
    {
        Span<byte> info = stackalloc byte[28];
        Memory.Read(_tables.BaseStatsOf(pokemon.Species), info);
        for (int stat = 0; stat < 5; stat++)
        {
            int trained = BinaryPrimitives.ReadUInt16BigEndian(raw[(Shape.StatExperience + stat * 2)..]);
            BinaryPrimitives.WriteUInt16BigEndian(raw[(Shape.MaxHp + stat * 2)..],
                (ushort)Formulas.Stat(stat == 0, info[1 + stat], Formulas.Dv(pokemon.Dvs, stat), trained, pokemon.Level));
        }
    }

    private List<StatLine> ReadStats(GameBoyPokemon pokemon, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> info, bool inParty)
    {
        ReadOnlySpan<string> names = ["HP", "Attack", "Defense", "Speed", "Special"];
        ReadOnlySpan<int> order = [0, 1, 2, 4, 3]; // Speed goes last, as it does for every other game.
        var stats = new List<StatLine>(names.Length);
        foreach (int stat in order)
        {
            int dv = Formulas.Dv(pokemon.Dvs, stat);
            int trained = BinaryPrimitives.ReadUInt16BigEndian(raw[(Shape.StatExperience + stat * 2)..]);
            int value = inParty ? BinaryPrimitives.ReadUInt16BigEndian(raw[(Shape.MaxHp + stat * 2)..])
                : Formulas.Stat(stat == 0, info[1 + stat], dv, trained, pokemon.Level);
            stats.Add(new StatLine(names[stat], value, dv, trained, 0));
        }
        return stats;
    }

    private List<MoveLine> ReadMoves(ReadOnlySpan<byte> raw)
    {
        const int moveSize = 6;
        var moves = new List<MoveLine>(4);
        Span<byte> info = stackalloc byte[moveSize];
        for (int slot = 0; slot < 4; slot++)
        {
            int move = raw[Shape.Moves + slot], pp = raw[Shape.Pp + slot];
            if (move == 0)
                continue;
            Memory.Read(Layout.Moves + (uint)((move - 1) * moveSize), info);
            int power = info[2], type = info[3], basePp = info[5];
            moves.Add(new MoveLine(_tables.MoveName(move), _tables.TypeName(type),
                power == 0 ? MoveCategory.Status : type < NoType ? MoveCategory.Physical : MoveCategory.Special,
                power, Accuracy: (int)Math.Round(info[4] / 2.55), Pp: pp & 0x3F, MaxPp: basePp + basePp / 5 * (pp >> 6), Description: ""));
        }
        return moves;
    }

    private GameBoyPokemon? ReadEnemy()
    {
        // The Pokemon in battle are laid out a little differently.
        const int dvs = 12, level = 14, maxHp = 15, size = 17, mostHp = 999;
        Span<byte> raw = stackalloc byte[size];
        Memory.Read(Layout.Enemy, raw);
        int hp = BinaryPrimitives.ReadUInt16BigEndian(raw[1..]), most = BinaryPrimitives.ReadUInt16BigEndian(raw[maxHp..]);
        if (raw[0] == 0 || raw[level] is 0 or > Formulas.MaxLevel || most is 0 or > mostHp || hp > most)
            return null;
        // Whatever is caught is given the player's number.
        return Make(raw[0], raw[level], hp, most, BinaryPrimitives.ReadUInt16BigEndian(raw[dvs..]),
            Memory.ReadU16BigEndian(Layout.PlayerId), Data.SpeciesName(raw[0]));
    }

    private BattleTypes ReadBattleTypes(bool isTrainer, int map)
    {
        const int oaksLab = 0x28, towerBottom = 0x8E, towerTop = 0x94, firstSafariMap = 0xD9, lastSafariMap = 0xDC, silphScope = 0x48;
        const int linkBattle = 4, oldManCatching = 1, oakCatchingPikachu = 4, firstTrainer = 200;
        if (Memory.ReadU8(Layout.LinkState) == linkBattle)
            return BattleTypes.Link;
        if (isTrainer)
            return map == oaksLab ? BattleTypes.Trainer | BattleTypes.FirstBattle : BattleTypes.Trainer;
        if (Memory.ReadU8(Layout.BattleType) is oldManCatching or oakCatchingPikachu)
            return BattleTypes.WallyTutorial;
        if (map is >= towerBottom and <= towerTop)
        {
            // The restless soul on the way up is set up as an opponent, and cannot be caught even once it is seen.
            bool isScripted = Memory.ReadU8(Layout.Opponent) is > 0 and < firstTrainer;
            return isScripted || !HasInBag(item => item == silphScope) ? BattleTypes.Ghost : BattleTypes.None;
        }
        return map is >= firstSafariMap and <= lastSafariMap ? BattleTypes.Safari : BattleTypes.None;
    }

    private int? NextBoss(byte badges)
    {
        const int gyms = 8, lance = 8, champion = 9, beatLorelei = 0x8E1;
        for (int gym = 0; gym < gyms; gym++)
        {
            if ((badges & (1 << gym)) == 0)
                return gym;
        }
        return Memory.ReadU8(Layout.HallOfFameTeams) > 0 ? null : ReadBit(Layout.EventFlags, beatLorelei) ? champion : lance;
    }

    private bool HasInBag(Func<byte, bool> isWanted) => Holds(Layout.Bag, 20, isWanted);
}
