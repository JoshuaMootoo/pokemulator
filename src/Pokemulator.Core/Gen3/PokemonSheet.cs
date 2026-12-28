using System.Buffers.Binary;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

public enum Gender
{
    None,
    Male,
    Female,
}

public enum MoveCategory
{
    Status,
    Physical,
    Special,
}

/// <param name="Nature">1 when the nature raises this stat, -1 when it lowers it, otherwise 0.</param>
public sealed record StatLine(string Name, int Value, int Iv, int Ev, int Nature);

/// <param name="Power">Zero for status moves, and 1 for moves whose power varies.</param>
/// <param name="Accuracy">Zero for moves that skip the accuracy check.</param>
public sealed record MoveLine(string Name, string Type, MoveCategory Category, int Power, int Accuracy, int Pp, int MaxPp, string Description);

/// <summary>Everything the game's own summary screens show about one Pokemon, plus its IVs and EVs.</summary>
public sealed record PokemonSheet
{
    private const int EggMetLevel = 0;
    private const int NoType = 9; // The "???" type. Types before it are physical in Gen 3 and those after are special.
    private const int Shedinja = 303;

    public required Gen3Pokemon Pokemon { get; init; }
    public required string Species { get; init; }
    public required int Level { get; init; }
    public required bool InParty { get; init; }
    public required Gender Gender { get; init; }
    public required IReadOnlyList<string> Types { get; init; }
    public required string Ability { get; init; }
    public required string AbilityDescription { get; init; }
    public required string Nature { get; init; }
    public required string? HeldItem { get; init; }
    public required string? Status { get; init; }
    public required string Met { get; init; }
    public required int Friendship { get; init; }

    /// <summary>Null at level 100.</summary>
    public required int? ExperienceToNextLevel { get; init; }

    /// <summary>HP, Attack, Defense, Sp. Atk, Sp. Def, Speed.</summary>
    public required IReadOnlyList<StatLine> Stats { get; init; }
    public required IReadOnlyList<MoveLine> Moves { get; init; }

    /// <summary>The next move it learns by levelling up, if any.</summary>
    public required (int Level, string Name)? NextMove { get; init; }

    internal static PokemonSheet? Read(IGameMemory memory, GameLayout layout, GameData data, ReadOnlySpan<byte> raw)
    {
        Span<byte> blocks = stackalloc byte[Gen3Pokemon.BlocksSize];
        PokemonFormat format = layout.Family.PokemonFormat;
        TableSizes sizes = layout.Family.Sizes;
        if (!Gen3Pokemon.TryDecode(raw, format, out Gen3Pokemon? pokemon) || !Gen3Pokemon.TryReadBlocks(raw, format, blocks))
            return null;

        ReadOnlySpan<byte> attacks = blocks[Gen3Pokemon.AttacksBlock..];
        ReadOnlySpan<byte> effort = blocks[Gen3Pokemon.EffortBlock..];
        ReadOnlySpan<byte> misc = blocks[Gen3Pokemon.MiscBlock..];
        Span<byte> info = stackalloc byte[Tables.SpeciesInfoSize];
        memory.Read(layout.SpeciesInfo + (uint)(pokemon!.Species * Tables.SpeciesInfoSize), info);

        bool inParty = raw.Length >= Gen3Pokemon.PartySize;
        int item = BinaryPrimitives.ReadUInt16LittleEndian(blocks[2..]);
        uint experience = BinaryPrimitives.ReadUInt32LittleEndian(blocks[4..]);
        uint experienceTable = layout.ExperienceTables + (uint)(Math.Min((int)info[19], Tables.GrowthRates - 1) * sizes.LevelsPerGrowthRate * 4);
        int level = inParty ? pokemon.Level : LevelFor(memory, experienceTable, experience);
        uint ivs = BinaryPrimitives.ReadUInt32LittleEndian(misc[4..]);
        int ability = AbilityFor(layout.Family, info, pokemon.Personality, secondOrHidden: ivs >> 31 != 0);
        int nature = (int)(pokemon.Personality % 25);

        return new PokemonSheet
        {
            Pokemon = pokemon,
            Species = data.SpeciesName(pokemon.Species),
            Level = level,
            InParty = inParty,
            Gender = GenderFor(info[16], pokemon.Personality),
            Types = info[6] == info[7] ? [TypeName(memory, layout, info[6])] : [TypeName(memory, layout, info[6]), TypeName(memory, layout, info[7])],
            Ability = Name(memory, layout.AbilityNames, ability, sizes.Abilities, sizes.AbilityNameLength, sizes.AbilityNameLength),
            AbilityDescription = Description(memory, layout.AbilityDescriptions + (uint)ability * 4),
            Nature = Gen3Text.ToTitleCase(Description(memory, layout.NatureNames + (uint)nature * 4)),
            HeldItem = item == 0 ? null : Name(memory, layout.Items, item, layout.Family.ItemCount, Tables.ItemSize, Tables.ItemNameLength),
            Status = inParty ? StatusName(raw[80]) : null,
            Met = MetText(data, misc[1], misc[2] & 0x7F),
            Friendship = blocks[9],
            ExperienceToNextLevel = level >= 100 ? null
                : (int)Math.Max(0, (long)memory.ReadU32(experienceTable + (uint)(level + 1) * 4) - experience),
            Stats = ReadStats(memory, layout, raw, info, effort, ivs, level, nature, inParty, pokemon.Species),
            Moves = ReadMoves(memory, layout, attacks, blocks[8], knowsPp: inParty || layout.PackedBoxes.Length == 0),
            NextMove = FindNextMove(memory, layout, pokemon.Species, level),
        };
    }

    private static List<StatLine> ReadStats(IGameMemory memory, GameLayout layout, ReadOnlySpan<byte> raw, ReadOnlySpan<byte> info,
        ReadOnlySpan<byte> effort, uint ivs, int level, int nature, bool inParty, int species)
    {
        // The game keeps Speed third from last. People expect it at the end.
        ReadOnlySpan<int> order = [0, 1, 2, 4, 5, 3];
        ReadOnlySpan<string> names = ["HP", "Attack", "Defense", "Speed", "Sp. Atk", "Sp. Def"];
        var stats = new List<StatLine>(order.Length);
        foreach (int stat in order)
        {
            int iv = (int)(ivs >> (stat * 5)) & 31, ev = effort[stat];
            int change = stat == 0 ? 0 : (sbyte)memory.ReadU8(layout.NatureStats + (uint)(nature * 5 + stat - 1));
            int value = inParty ? BinaryPrimitives.ReadUInt16LittleEndian(raw[(88 + stat * 2)..]) : Calculate(stat, info[stat], iv, ev, change);
            stats.Add(new StatLine(names[stat], value, iv, ev, change));
        }
        return stats;

        int Calculate(int stat, int baseStat, int iv, int ev, int change)
        {
            int basic = (2 * baseStat + iv + ev / 4) * level / 100;
            if (stat == 0)
                return species == Shedinja ? 1 : basic + level + 10;
            return (basic + 5) * (100 + change * 10) / 100;
        }
    }

    private static List<MoveLine> ReadMoves(IGameMemory memory, GameLayout layout, ReadOnlySpan<byte> attacks, byte ppUps, bool knowsPp)
    {
        var moves = new List<MoveLine>(4);
        Span<byte> info = stackalloc byte[Tables.MoveSize];
        for (int slot = 0; slot < 4; slot++)
        {
            int move = BinaryPrimitives.ReadUInt16LittleEndian(attacks[(slot * 2)..]);
            if (move == 0 || move >= layout.Family.Sizes.Moves)
                continue;
            memory.Read(layout.Moves + (uint)(move * Tables.MoveSize), info);
            int power = info[1], type = info[2], pp = info[4], maxPp = pp + pp * 20 * ((ppUps >> (slot * 2)) & 3) / 100;
            moves.Add(new MoveLine(
                MoveName(memory, layout, move),
                TypeName(memory, layout, type),
                CategoryOf(layout.Family, info),
                power,
                Accuracy: info[3],
                Pp: knowsPp ? attacks[8 + slot] : maxPp, // Depositing a Pokemon in these games restores its PP anyway.
                maxPp,
                Description(memory, layout.MoveDescriptions + (uint)(move - 1) * 4)));
        }
        return moves;
    }

    private static MoveCategory CategoryOf(GameFamily family, ReadOnlySpan<byte> move)
    {
        if (family.MovesHaveCategories)
            return move[10] switch { 0 => MoveCategory.Physical, 1 => MoveCategory.Special, _ => MoveCategory.Status };
        return move[1] == 0 ? MoveCategory.Status : move[2] < NoType ? MoveCategory.Physical : MoveCategory.Special;
    }

    private static int AbilityFor(GameFamily family, ReadOnlySpan<byte> species, uint personality, bool secondOrHidden)
    {
        byte first = species[22], second = species[23], hidden = species[26];
        if (!family.HasHiddenAbilities)
            return secondOrHidden ? second : first;
        if (secondOrHidden && hidden != 0)
            return hidden;
        return (personality & 1) != 0 && second != 0 ? second : first;
    }

    private static (int, string)? FindNextMove(IGameMemory memory, GameLayout layout, int species, int level)
    {
        const int longestList = 64;
        uint list = memory.ReadU32(layout.LevelUpMoves + (uint)species * 4);
        if (!Tables.IsRom(list))
            return null;
        if (layout.Family.Sizes.WideLevelUpMoves)
        {
            for (uint i = 0; i < longestList; i++)
            {
                int move = memory.ReadU16(list + i * 3), learnedAt = memory.ReadU8(list + i * 3 + 2);
                if (learnedAt == 0xFF)
                    return null;
                if (learnedAt > level)
                    return (learnedAt, MoveName(memory, layout, move));
            }
            return null;
        }
        for (uint i = 0; i < longestList; i++)
        {
            int entry = memory.ReadU16(list + i * 2);
            if (entry == 0xFFFF)
                return null;
            if (entry >> 9 > level)
                return (entry >> 9, MoveName(memory, layout, entry & 0x1FF));
        }
        return null;
    }

    private static int LevelFor(IGameMemory memory, uint table, uint experience)
    {
        int level = 1;
        while (level < 100 && memory.ReadU32(table + (uint)(level + 1) * 4) <= experience)
            level++;
        return level;
    }

    private static Gender GenderFor(byte ratio, uint personality) => ratio switch
    {
        255 => Gender.None,
        254 => Gender.Female,
        0 => Gender.Male,
        _ => (personality & 0xFF) < ratio ? Gender.Female : Gender.Male,
    };

    private static string? StatusName(byte status) => status switch
    {
        0 => null,
        _ when (status & 0x07) != 0 => "Asleep",
        _ when (status & 0x08) != 0 => "Poisoned",
        _ when (status & 0x10) != 0 => "Burned",
        _ when (status & 0x20) != 0 => "Frozen",
        _ when (status & 0x40) != 0 => "Paralysed",
        _ when (status & 0x80) != 0 => "Badly poisoned",
        _ => null,
    };

    private static string MetText(GameData data, int place, int level) => place switch
    {
        0xFE => "Received in a trade",
        >= 0xFD => "Met in a fateful encounter",
        _ when !data.HasArea(place) => "Met in another game",
        _ when level == EggMetLevel => $"Hatched at {data.AreaName(place)}",
        _ => $"Met at {data.AreaName(place)}, level {level}",
    };

    private static string MoveName(IGameMemory memory, GameLayout layout, int move) =>
        Name(memory, layout.MoveNames, move, layout.Family.Sizes.Moves, Tables.MoveNameLength, Tables.MoveNameLength);

    private static string TypeName(IGameMemory memory, GameLayout layout, int type) =>
        Name(memory, layout.TypeNames, type, layout.Family.Sizes.Types, Tables.TypeNameLength, Tables.TypeNameLength) switch
        {
            // The game cuts these short to fit its boxes.
            "Fight" => "Fighting",
            "Electr" => "Electric",
            "Psychc" => "Psychic",
            var name => name,
        };

    private static string Name(IGameMemory memory, uint table, int index, int count, int stride, int length)
    {
        if (index >= count)
            return $"Unknown ({index})";
        Span<byte> text = stackalloc byte[length];
        memory.Read(table + (uint)(index * stride), text);
        return Gen3Text.ToTitleCase(Gen3Text.Decode(text));
    }

    /// <summary>Follows a pointer to a piece of text.</summary>
    private static string Description(IGameMemory memory, uint pointerAddress)
    {
        uint address = memory.ReadU32(pointerAddress);
        if (!Tables.IsRom(address))
            return "";
        Span<byte> text = stackalloc byte[128];
        memory.Read(address, text);
        return Gen3Text.Decode(text).Replace("- ", "-"); // Words split across the game's lines.
    }
}
