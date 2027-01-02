using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>The names and numbers of a Gen 4 game, all read from the player's ROM.</summary>
internal sealed class Gen4Tables
{
    private const int MapHeaderSize = 24;

    private readonly byte[] _mapHeaders;
    private readonly MapHeaderFormat _format;

    public Gen4Tables(NdsRom rom, Gen4Layout layout, byte[] program)
    {
        _format = layout.MapHeader;
        _mapHeaders = program.AsSpan((int)(layout.MapHeaders - NdsRom.ProgramStart), layout.MapCount * MapHeaderSize).ToArray();
        ShinyValues = ReadShinyValues(layout, program);
        Species = rom.ReadArchive(layout.Species);
        Experience = rom.ReadArchive(layout.Experience);
        LevelUpMoves = rom.ReadArchive(layout.LevelUpMoves);
        Moves = rom.ReadArchive(layout.Moves);

        Archive text = rom.ReadArchive(layout.Text);
        RawSpeciesNames = Gen4Text.ReadLines(text[layout.Files.Species]);
        SpeciesNames = Names(layout.Files.Species);
        AreaNames = Names(layout.Files.Areas);
        SpecialPlaces = Names(layout.Files.SpecialPlaces);
        MoveNames = Names(layout.Files.Moves);
        MoveDescriptions = Gen4Text.ReadLines(text[layout.Files.MoveDescriptions]);
        ItemNames = Names(layout.Files.Items);
        AbilityNames = Names(layout.Files.Abilities);
        AbilityDescriptions = Gen4Text.ReadLines(text[layout.Files.AbilityDescriptions]);
        NatureNames = Names(layout.Files.Natures);
        TypeNames = Names(layout.Files.Types);

        Data = new GameData(SpeciesNames[..Math.Min(SpeciesNames.Length, Gen4Pokemon.SpeciesCount)], AreaNames,
            ReadEvolutions(rom.ReadArchive(layout.Evolutions)))
        {
            Title = layout.Title,
            RegionName = layout.RegionName,
            ReadFirstType = species => Gen4Sheet.FirstTypeOf(this, species),
            BadgeCount = layout.Gyms.Count + (layout.SecondRegion?.Gyms.Count ?? 0),
            Encounters = Gen4Encounters.Load(rom, layout, program, AreaOf, WildEncountersOf, ScriptsOf, IsOutdoors),
            BossesByDifficulty = [ReadBosses(rom, layout, Names(layout.Files.TrainerNames))],
        };

        string[] Names(int file) => [.. Gen4Text.ReadLines(text[file]).Select(GameText.ToTitleCase)];
    }

    public GameData Data { get; }

    /// <summary>How many of 65536 values this game takes as shiny.</summary>
    public int ShinyValues { get; }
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

    /// <summary>The area a map belongs to, or null if there is no such map.</summary>
    public int? AreaOf(int map) => HeaderOf(map) is { Length: > 0 } header ? header[_format.Area] : null;

    private int? WildEncountersOf(int map)
    {
        if (HeaderOf(map) is not { Length: > 0 } header)
            return null;
        int id = _format.WildIsByte ? header[_format.Wild] : BinaryPrimitives.ReadUInt16LittleEndian(header[_format.Wild..]);
        return id == (_format.WildIsByte ? 0xFF : 0xFFFF) ? null : id;
    }

    private int? ScriptsOf(int map) => HeaderOf(map) is { Length: > 0 } header ? BinaryPrimitives.ReadUInt16LittleEndian(header[_format.Scripts..]) : null;

    private bool IsOutdoors(int map)
    {
        const int town = 1, route = 2;
        return HeaderOf(map) is { Length: > 0 } header && (header[0x16] & 0x7F) is town or route;
    }

    private static int ReadShinyValues(Gen4Layout layout, byte[] program)
    {
        const byte compare = 0x28; // cmp r0, #number
        return layout.ShinyCheck is { } at && at + 2 <= program.Length && program[at + 1] == compare && program[at] > 0
            ? program[at] : Gen4Pokemon.UsualShinyValues;
    }

    private ReadOnlySpan<byte> HeaderOf(int map) =>
        map >= 0 && (map + 1) * MapHeaderSize <= _mapHeaders.Length ? _mapHeaders.AsSpan(map * MapHeaderSize, MapHeaderSize) : [];

    private static List<(int, int)> ReadEvolutions(Archive evolutions)
    {
        const int waysToEvolve = 7, entrySize = 6;
        var found = new List<(int, int)>();
        for (int species = 1; species < Math.Min(evolutions.Count, Gen4Pokemon.SpeciesCount); species++)
        {
            ReadOnlySpan<byte> entries = evolutions[species];
            for (int i = 0; i < waysToEvolve && (i + 1) * entrySize <= entries.Length; i++)
            {
                int method = BinaryPrimitives.ReadUInt16LittleEndian(entries[(i * entrySize)..]);
                int target = BinaryPrimitives.ReadUInt16LittleEndian(entries[(i * entrySize + 4)..]);
                if (method != 0 && target is > 0 and < Gen4Pokemon.SpeciesCount)
                    found.Add((species, target));
            }
        }
        return found;
    }

    /// <summary>
    /// The gym leaders in order, then the strongest of the Elite Four, then the Champion, then the second region's.
    /// With two regions the cap never goes back down, even where a later leader is weaker than an earlier one.
    /// </summary>
    private static IReadOnlyList<Boss> ReadBosses(NdsRom rom, Gen4Layout layout, string[] names)
    {
        Archive trainers = rom.ReadArchive(layout.Trainers), parties = rom.ReadArchive(layout.TrainerParties);
        List<Boss> bosses =
        [
            .. layout.Gyms.Select(g => ReadBoss(g.Trainer)),
            layout.EliteFour.Select(ReadBoss).MaxBy(b => b.TopLevel)!,
            ReadBoss(layout.Champion),
        ];
        if (layout.SecondRegion is not { } second)
            return bosses;
        bosses.AddRange([.. second.Gyms.Select(g => ReadBoss(g.Trainer)), ReadBoss(second.LastTrainer)]);
        for (int i = 1; i < bosses.Count; i++)
            bosses[i] = bosses[i] with { TopLevel = Math.Max(bosses[i].TopLevel, bosses[i - 1].TopLevel) };
        return bosses;

        Boss ReadBoss(int id)
        {
            ReadOnlySpan<byte> trainer = trainers[id], party = parties[id];
            int top = 0;
            if (trainer.Length > 3)
            {
                // Pokemon with their own moves or items take more space.
                int size = (trainer[0] & 3) switch { 0 => 6, 1 => 14, 2 => 8, _ => 16 } + layout.TrainerPokemonExtra;
                for (int i = 0; i < trainer[3] && (i + 1) * size <= party.Length; i++)
                    top = Math.Max(top, BinaryPrimitives.ReadUInt16LittleEndian(party[(i * size + 2)..]));
            }
            return new Boss((uint)id < names.Length ? names[id] : $"Trainer {id}", top is > 0 and <= 100 ? top : 100);
        }
    }
}
