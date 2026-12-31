using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen5;

/// <summary>The names and numbers of a Gen 5 game, all read from the player's ROM.</summary>
internal sealed class Gen5Tables
{
    private const int MapHeaderSize = 48;

    private readonly byte[] _mapHeaders;
    private readonly int _areaMask;

    public Gen5Tables(NdsRom rom, Gen5Layout layout)
    {
        _areaMask = layout.AreaMask;
        _mapHeaders = rom.ReadArchive("a/0/1/2")[0].ToArray();
        Species = rom.ReadArchive("a/0/1/6");
        Experience = rom.ReadArchive("a/0/1/7");
        LevelUpMoves = rom.ReadArchive("a/0/1/8");
        Moves = rom.ReadArchive("a/0/2/1");

        Archive text = rom.ReadArchive("a/0/0/2");
        RawSpeciesNames = Lines(layout.Files.Species);
        SpeciesNames = Names(layout.Files.Species);
        AreaNames = Names(layout.Files.Areas);
        SpecialPlaces = Names(layout.Files.SpecialPlaces);
        MoveNames = Names(layout.Files.Moves);
        MoveDescriptions = Lines(layout.Files.MoveDescriptions);
        ItemNames = Names(layout.Files.Items);
        AbilityNames = Names(layout.Files.Abilities);
        AbilityDescriptions = Lines(layout.Files.AbilityDescriptions);
        NatureNames = Names(layout.Files.Natures);
        TypeNames = Names(layout.Files.Types);

        string[] trainers = Names(layout.Files.TrainerNames);
        Data = new GameData(SpeciesNames[..Math.Min(SpeciesNames.Length, Gen5Pokemon.SpeciesCount)], AreaNames, ReadEvolutions(rom.ReadArchive("a/0/1/9")))
        {
            Title = layout.Title,
            RegionName = "Unova",
            ReadFirstType = species => Gen5Sheet.FirstTypeOf(this, species),
            BadgeCount = layout.Bosses[0].Gyms.Count,
            Encounters = Gen5Encounters.Load(rom, layout, this),
            BossesByDifficulty = [.. layout.Bosses.Select(b => ReadBosses(rom, layout, b, trainers))],
        };

        string[] Lines(int file) => Gen5Text.ReadLines(text[file]);
        string[] Names(int file) => [.. Lines(file).Select(GameText.ToTitleCase)];
    }

    public GameData Data { get; }
    public Archive Species { get; }
    public Archive Experience { get; }
    public Archive LevelUpMoves { get; }
    public Archive Moves { get; }

    /// <summary>The names just as the game writes them, for putting one back.</summary>
    public string[] RawSpeciesNames { get; }
    public string[] SpeciesNames { get; }
    public string[] AreaNames { get; }
    public string[] SpecialPlaces { get; }
    public string[] MoveNames { get; }
    public string[] MoveDescriptions { get; }
    public string[] ItemNames { get; }
    public string[] AbilityNames { get; }
    public string[] AbilityDescriptions { get; }
    public string[] NatureNames { get; }
    public string[] TypeNames { get; }

    public int MapCount => _mapHeaders.Length / MapHeaderSize;

    /// <summary>The area a map belongs to, or null if there is no such map.</summary>
    public int? AreaOf(int map) => Header(map, 0x1A) & _areaMask;

    public int? ScriptsOf(int map) => Header(map, 6);

    /// <summary>How many levels Black 2 and White 2 add to trainers on a map in Challenge Mode, and take away in Easy Mode.</summary>
    private int LevelChangeOf(int map) => (Header(map, 0x22) ?? 0) >> 13;

    public int? ObjectsOf(int map) => Header(map, 0x16);

    public int? WildEncountersOf(int map)
    {
        const int none = 0x1FFF;
        return Header(map, 0x14) is { } value && (value & none) != none ? value & none : null;
    }

    private int? Header(int map, int offset) =>
        map >= 0 && map < MapCount ? BinaryPrimitives.ReadUInt16LittleEndian(_mapHeaders.AsSpan(map * MapHeaderSize + offset)) : null;

    private static List<(int, int)> ReadEvolutions(Archive evolutions)
    {
        const int waysToEvolve = 7, entrySize = 6;
        var found = new List<(int, int)>();
        for (int species = 1; species < Math.Min(evolutions.Count, Gen5Pokemon.SpeciesCount); species++)
        {
            ReadOnlySpan<byte> entries = evolutions[species];
            for (int i = 0; i < waysToEvolve && (i + 1) * entrySize <= entries.Length; i++)
            {
                int method = BinaryPrimitives.ReadUInt16LittleEndian(entries[(i * entrySize)..]);
                int target = BinaryPrimitives.ReadUInt16LittleEndian(entries[(i * entrySize + 4)..]);
                if (method != 0 && target is > 0 and < Gen5Pokemon.SpeciesCount)
                    found.Add((species, target));
            }
        }
        return found;
    }

    /// <summary>The gym leaders in order, then everyone in the League as one, named after the last of them.</summary>
    private IReadOnlyList<Boss> ReadBosses(NdsRom rom, Gen5Layout layout, BossTrainers bosses, string[] names)
    {
        Archive trainers = rom.ReadArchive(layout.Trainers), parties = rom.ReadArchive(layout.TrainerParties);
        List<Boss> league = [.. bosses.League.Select(ReadBoss)];
        List<Boss> all =
        [
            .. bosses.Gyms.Select(g => g.Select(ReadBoss).MaxBy(b => b.TopLevel)!),
            league[^1] with { TopLevel = league.Max(b => b.TopLevel) },
        ];
        if (bosses.Maps is not { } maps)
            return all;
        return [.. all.Select((b, i) => b with { TopLevel = Math.Clamp(b.TopLevel + bosses.LevelChange * LevelChangeOf(maps[i]), 1, 100) })];

        Boss ReadBoss(int id)
        {
            ReadOnlySpan<byte> trainer = trainers[id], party = parties[id];
            int top = 0;
            if (trainer.Length > 3)
            {
                // Pokemon with their own moves or items take more space.
                int size = 8 + ((trainer[0] & 1) != 0 ? 8 : 0) + ((trainer[0] & 2) != 0 ? 2 : 0);
                for (int i = 0; i < trainer[3] && (i + 1) * size <= party.Length; i++)
                    top = Math.Max(top, BinaryPrimitives.ReadUInt16LittleEndian(party[(i * size + 2)..]));
            }
            return new Boss((uint)id < names.Length ? names[id] : $"Trainer {id}", top is > 0 and <= 100 ? top : 100);
        }
    }
}
