using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen5;

/// <summary>Works out a <see cref="PokemonSheet"/> from the game's own data and tables.</summary>
internal static class Gen5Sheet
{
    private const int Shedinja = 292;
    private const int StatusOffset = 0x88, MaxHpOffset = 0x90;

    // The game keeps Speed third from last. People expect it at the end.
    private static readonly int[] StatOrder = [0, 1, 2, 4, 5, 3];

    public static (int Reached, int Next)? ExperienceAround(Gen5Tables tables, int species, int level)
    {
        ReadOnlySpan<byte> info = tables.Species[species]; // No form gains levels at another rate.
        if (info.Length < 24 || level < 1)
            return null;
        ReadOnlySpan<byte> levels = tables.Experience[info[21]];
        return levels.Length < (level + 2) * 4 ? null
            : (BinaryPrimitives.ReadInt32LittleEndian(levels[(level * 4)..]), BinaryPrimitives.ReadInt32LittleEndian(levels[((level + 1) * 4)..]));
    }

    public static PokemonSheet? Read(Gen5Tables tables, ReadOnlySpan<byte> raw)
    {
        Span<byte> data = stackalloc byte[raw.Length >= Gen5Pokemon.PartySize ? Gen5Pokemon.PartySize : Gen5Pokemon.BoxSize];
        if (!Gen5Pokemon.TryDecode(raw, data, out Gen5Pokemon? pokemon))
            return null;

        bool inParty = data.Length >= Gen5Pokemon.PartySize;
        ReadOnlySpan<byte> growth = data[PokemonCipher.Growth..], moves = data[PokemonCipher.Moves..], origins = data[PokemonCipher.Origins..];
        int form = FormOf(tables, pokemon!.Species, moves[0x18] >> 3);
        ReadOnlySpan<byte> info = tables.Species[form];
        if (info.Length < 24)
            return null;

        int item = Short(growth, 2);
        int experience = BinaryPrimitives.ReadInt32LittleEndian(growth[8..]);
        ReadOnlySpan<byte> levels = tables.Experience[info[21]];
        int level = inParty ? pokemon.Level : LevelFor(levels, experience);
        int ability = growth[0x0D], nature = moves[0x19];
        return new PokemonSheet
        {
            Pokemon = pokemon,
            Species = tables.Data.SpeciesName(pokemon.Species),
            Level = level,
            InParty = inParty,
            Gender = (moves[0x18] & 4) != 0 ? Gender.None : (moves[0x18] & 2) != 0 ? Gender.Female : Gender.Male,
            Types = info[6] == info[7] ? [Name(tables.TypeNames, info[6])] : [Name(tables.TypeNames, info[6]), Name(tables.TypeNames, info[7])],
            Ability = Name(tables.AbilityNames, ability),
            AbilityDescription = ability < tables.AbilityDescriptions.Length ? tables.AbilityDescriptions[ability] : "",
            Nature = Name(tables.NatureNames, nature),
            HeldItem = item == 0 ? null : Name(tables.ItemNames, item),
            Status = inParty ? StatusName(data[StatusOffset]) : null,
            Met = MetText(tables, origins),
            Friendship = growth[0x0C],
            ExperienceToNextLevel = level >= 100 || levels.Length < (level + 2) * 4 ? null
                : Math.Max(0, BinaryPrimitives.ReadInt32LittleEndian(levels[((level + 1) * 4)..]) - experience),
            Stats = ReadStats(data, info, growth[0x10..], BinaryPrimitives.ReadUInt32LittleEndian(moves[0x10..]), level, nature, inParty, pokemon.Species),
            Moves = ReadMoves(tables, moves),
            NextMove = FindNextMove(tables, form, level),
        };
    }

    /// <summary>Where the numbers of a Pokemon in another form are, for those whose forms differ in battle.</summary>
    private static int FormOf(Gen5Tables tables, int species, int form)
    {
        ReadOnlySpan<byte> info = tables.Species[species];
        return form > 0 && info.Length > 32 && form < info[32] && Short(info, 28) is > 0 and var first ? first + form - 1 : species;
    }

    /// <summary>Makes a Pokemon from the PC one for the party, or returns null when its data does not add up.</summary>
    public static byte[]? ToParty(Gen5Tables tables, ReadOnlySpan<byte> boxed, int? hp, byte gameVersion)
    {
        if (!PokemonCipher.IsAtRest(boxed) || Read(tables, boxed) is not { } sheet)
            return null;
        var stats = new int[StatOrder.Length];
        for (int i = 0; i < stats.Length; i++)
            stats[StatOrder[i]] = sheet.Stats[i].Value;
        return PokemonCipher.ToParty(boxed, Gen5Pokemon.PartySize, sheet.Level, stats, hp, gameVersion);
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

    private static List<MoveLine> ReadMoves(Gen5Tables tables, ReadOnlySpan<byte> known)
    {
        var moves = new List<MoveLine>(4);
        for (int slot = 0; slot < 4; slot++)
        {
            int move = Short(known, slot * 2);
            ReadOnlySpan<byte> info = tables.Moves[move];
            if (move == 0 || info.Length < 7)
                continue;
            int pp = info[5], maxPp = pp + pp * 20 * Math.Min((int)known[0x0C + slot], 3) / 100;
            moves.Add(new MoveLine(
                Name(tables.MoveNames, move),
                Name(tables.TypeNames, info[0]),
                info[2] switch { 1 => MoveCategory.Physical, 2 => MoveCategory.Special, _ => MoveCategory.Status },
                Power: info[3],
                Accuracy: info[4] > 100 ? 0 : info[4], // 101 stands for never missing.
                Pp: known[8 + slot],
                maxPp,
                move < tables.MoveDescriptions.Length ? tables.MoveDescriptions[move] : ""));
        }
        return moves;
    }

    private static (int, string)? FindNextMove(Gen5Tables tables, int species, int level)
    {
        ReadOnlySpan<byte> list = tables.LevelUpMoves[species];
        for (int i = 0; i + 4 <= list.Length; i += 4)
        {
            int move = Short(list, i), learnedAt = Short(list, i + 2);
            if (move == 0xFFFF)
                return null;
            if (learnedAt > level)
                return (learnedAt, Name(tables.MoveNames, move));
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

    private static string? StatusName(byte status) => status switch
    {
        1 => "Paralysed",
        2 => "Asleep",
        3 => "Frozen",
        4 => "Burned",
        5 => "Poisoned",
        _ => null,
    };

    private static string MetText(Gen5Tables tables, ReadOnlySpan<byte> origins)
    {
        int egg = Short(origins, 0x16), place = Short(origins, 0x18);
        int level = origins[0x1C] & 0x7F;
        string? where = PlaceName(tables, place);
        return where is null ? "Met in another game" : egg != 0 ? $"Hatched at {where}" : $"Met at {where}, level {level}";
    }

    private static string? PlaceName(Gen5Tables tables, int place)
    {
        const int specialPlaces = 30000, farAwayPlaces = 40000;
        const char unused = '－'; // Fills the lines that stand for nowhere.
        if (place >= farAwayPlaces)
            return null;
        string[] names = place >= specialPlaces ? tables.SpecialPlaces : tables.AreaNames;
        int index = place >= specialPlaces ? place - specialPlaces - 1 : place;
        return place != 0 && index < names.Length && names[index].Trim(unused).Length > 0 ? names[index] : null;
    }

    private static int Short(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);

    private static string Name(string[] names, int index) => index < names.Length ? names[index] : $"Unknown ({index})";
}
