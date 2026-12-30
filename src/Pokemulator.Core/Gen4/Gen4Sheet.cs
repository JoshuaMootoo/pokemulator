using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>Works out a <see cref="PokemonSheet"/> from the game's own data and tables.</summary>
internal static class Gen4Sheet
{
    private const int Shedinja = 292;
    private const int StatusOffset = 0x88, MaxHpOffset = 0x90;

    // The game keeps Speed third from last. People expect it at the end.
    private static readonly int[] StatOrder = [0, 1, 2, 4, 5, 3];

    public static (int Reached, int Next)? ExperienceAround(Gen4Tables tables, int species, int level)
    {
        ReadOnlySpan<byte> info = tables.Species[species]; // No form gains levels at another rate.
        if (info.Length < 24 || level < 1)
            return null;
        ReadOnlySpan<byte> levels = tables.Experience[info[19]];
        return levels.Length < (level + 2) * 4 ? null
            : (BinaryPrimitives.ReadInt32LittleEndian(levels[(level * 4)..]), BinaryPrimitives.ReadInt32LittleEndian(levels[((level + 1) * 4)..]));
    }

    public static PokemonSheet? Read(Gen4Tables tables, ReadOnlySpan<byte> raw)
    {
        Span<byte> data = stackalloc byte[raw.Length >= Gen4Pokemon.PartySize ? Gen4Pokemon.PartySize : Gen4Pokemon.BoxSize];
        if (!Gen4Pokemon.TryDecode(raw, data, out Gen4Pokemon? pokemon))
            return null;

        bool inParty = data.Length >= Gen4Pokemon.PartySize;
        ReadOnlySpan<byte> growth = data[Gen4Pokemon.Growth..], moves = data[Gen4Pokemon.Moves..], origins = data[Gen4Pokemon.Origins..];
        ReadOnlySpan<byte> info = tables.Species[FormOf(pokemon!.Species, moves[0x18] >> 3)];
        if (info.Length < 24)
            return null;

        int item = Short(growth, 2);
        int experience = BinaryPrimitives.ReadInt32LittleEndian(growth[8..]);
        ReadOnlySpan<byte> levels = tables.Experience[info[19]];
        int level = inParty ? pokemon.Level : LevelFor(levels, experience);
        int ability = growth[0x0D], nature = (int)(pokemon.Personality % 25);
        return new PokemonSheet
        {
            Pokemon = pokemon,
            Species = tables.Data.SpeciesName(pokemon.Species),
            Level = level,
            InParty = inParty,
            Gender = GenderFor(info[16], pokemon.Personality),
            Types = info[6] == info[7] ? [Name(tables.TypeNames, info[6])] : [Name(tables.TypeNames, info[6]), Name(tables.TypeNames, info[7])],
            Ability = Name(tables.AbilityNames, ability),
            AbilityDescription = ability < tables.AbilityDescriptions.Length ? tables.AbilityDescriptions[ability] : "",
            Nature = Name(tables.NatureNames, nature),
            HeldItem = item == 0 ? null : Name(tables.ItemNames, item),
            Status = inParty ? StatusName(data[StatusOffset]) : null,
            Met = MetText(tables, moves, origins),
            Friendship = growth[0x0C],
            ExperienceToNextLevel = level >= 100 || levels.Length < (level + 2) * 4 ? null
                : Math.Max(0, BinaryPrimitives.ReadInt32LittleEndian(levels[((level + 1) * 4)..]) - experience),
            Stats = ReadStats(data, info, growth[0x10..], BinaryPrimitives.ReadUInt32LittleEndian(moves[0x10..]), level, nature, inParty, pokemon.Species),
            Moves = ReadMoves(tables, moves),
            NextMove = FindNextMove(tables, FormOf(pokemon.Species, moves[0x18] >> 3), level),
        };
    }

    /// <summary>Where the numbers of a Pokemon in another form are, for the few whose forms differ in battle.</summary>
    private static int FormOf(int species, int form) => (species, form) switch
    {
        (386, > 0 and <= 3) => 495 + form, // Deoxys
        (413, > 0 and <= 2) => 498 + form, // Wormadam
        (487, 1) => 501, // Giratina
        (492, 1) => 502, // Shaymin
        (479, > 0 and <= 5) => 502 + form, // Rotom
        _ => species,
    };

    /// <summary>Makes a Pokemon from the PC one for the party, or returns null when its data does not add up.</summary>
    public static byte[]? ToParty(Gen4Tables tables, ReadOnlySpan<byte> boxed, int? hp, byte gameVersion)
    {
        if (!PokemonCipher.IsAtRest(boxed) || Read(tables, boxed) is not { } sheet)
            return null;
        var stats = new int[StatOrder.Length];
        for (int i = 0; i < stats.Length; i++)
            stats[StatOrder[i]] = sheet.Stats[i].Value;
        return PokemonCipher.ToParty(boxed, Gen4Pokemon.PartySize, sheet.Level, stats, hp, gameVersion);
    }

    private static List<StatLine> ReadStats(ReadOnlySpan<byte> data, ReadOnlySpan<byte> info, ReadOnlySpan<byte> effort, uint ivs,
        int level, int nature, bool inParty, int species)
    {
        ReadOnlySpan<string> names = ["HP", "Attack", "Defense", "Speed", "Sp. Atk", "Sp. Def"];
        var stats = new List<StatLine>(StatOrder.Length);
        foreach (int stat in StatOrder)
        {
            int iv = (int)(ivs >> (stat * 5)) & 31, ev = effort[stat];
            // Natures go through every pair of the five stats: one raised, one lowered.
            int raised = nature / 5 + 1, lowered = nature % 5 + 1;
            int change = raised == lowered ? 0 : stat == raised ? 1 : stat == lowered ? -1 : 0;
            int value = inParty ? Short(data, MaxHpOffset + stat * 2) : Calculate(stat, info[stat], iv, ev, change);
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

    private static List<MoveLine> ReadMoves(Gen4Tables tables, ReadOnlySpan<byte> known)
    {
        var moves = new List<MoveLine>(4);
        for (int slot = 0; slot < 4; slot++)
        {
            int move = Short(known, slot * 2);
            ReadOnlySpan<byte> info = tables.Moves[move];
            if (move == 0 || info.Length < 7)
                continue;
            int pp = info[6], maxPp = pp + pp * 20 * Math.Min((int)known[0x0C + slot], 3) / 100;
            moves.Add(new MoveLine(
                Name(tables.MoveNames, move),
                Name(tables.TypeNames, info[4]),
                info[2] switch { 0 => MoveCategory.Physical, 1 => MoveCategory.Special, _ => MoveCategory.Status },
                Power: info[3],
                Accuracy: info[5],
                Pp: known[8 + slot],
                maxPp,
                move < tables.MoveDescriptions.Length ? tables.MoveDescriptions[move] : ""));
        }
        return moves;
    }

    private static (int, string)? FindNextMove(Gen4Tables tables, int species, int level)
    {
        ReadOnlySpan<byte> list = tables.LevelUpMoves[species];
        for (int i = 0; i + 2 <= list.Length; i += 2)
        {
            int entry = Short(list, i);
            if (entry == 0xFFFF)
                return null;
            if (entry >> 9 > level)
                return (entry >> 9, Name(tables.MoveNames, entry & 0x1FF));
        }
        return null;
    }

    private static int LevelFor(ReadOnlySpan<byte> levels, int experience)
    {
        int level = 1;
        while (level < 100 && (level + 2) * 4 <= levels.Length && BinaryPrimitives.ReadInt32LittleEndian(levels[((level + 1) * 4)..]) <= experience)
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
        _ when (status & 0x80) != 0 => "Badly poisoned",
        _ when (status & 0x08) != 0 => "Poisoned",
        _ when (status & 0x10) != 0 => "Burned",
        _ when (status & 0x20) != 0 => "Frozen",
        _ when (status & 0x40) != 0 => "Paralysed",
        _ => null,
    };

    private static string MetText(Gen4Tables tables, ReadOnlySpan<byte> moves, ReadOnlySpan<byte> origins)
    {
        // Places added since Diamond and Pearl are kept apart from the older ones.
        int egg = First(Short(moves, 0x1C), Short(origins, 0x16)), place = First(Short(moves, 0x1E), Short(origins, 0x18));
        int level = origins[0x1C] & 0x7F;
        string? where = PlaceName(tables, place);
        return where is null ? "Met in another game" : egg != 0 ? $"Hatched at {where}" : $"Met at {where}, level {level}";

        static int First(int a, int b) => a != 0 ? a : b;
    }

    private static string? PlaceName(Gen4Tables tables, int place)
    {
        const int specialPlaces = 2000, farAwayPlaces = 3000;
        if (place >= farAwayPlaces)
            return null;
        string[] names = place >= specialPlaces ? tables.SpecialPlaces : tables.AreaNames;
        int index = place % specialPlaces;
        return place != 0 && index < names.Length && names[index].Length > 0 ? names[index] : null;
    }

    private static int Short(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);

    private static string Name(string[] names, int index) => index < names.Length ? names[index] : $"Unknown ({index})";
}
