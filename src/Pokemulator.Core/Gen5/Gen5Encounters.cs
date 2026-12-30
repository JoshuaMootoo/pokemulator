using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen5;

/// <summary>
/// Lists what can be met in each area. Species and levels all come from the ROM, at the places the game itself reads
/// them, so randomised ROMs show their own Pokemon.
/// </summary>
internal static class Gen5Encounters
{
    private const int SeasonSize = 232, SlotsStart = 8, GrottoSize = 78, StarterLevel = 5;

    private static readonly int[] LandChances = [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1];
    private static readonly int[] SurfChances = [60, 30, 5, 4, 1];
    private static readonly int[] FishChances = [40, 40, 15, 4, 1];

    // In the order each season's table has them.
    private static readonly (EncounterMethod Method, int[] Chances)[] Methods =
    [
        (EncounterMethod.Walking, LandChances),
        (EncounterMethod.DarkGrass, LandChances),
        (EncounterMethod.ShakingSpot, LandChances),
        (EncounterMethod.Surfing, SurfChances),
        (EncounterMethod.SurfingOnRipples, SurfChances),
        (EncounterMethod.SuperRod, FishChances),
        (EncounterMethod.FishingInRipples, FishChances),
    ];

    private static readonly string[] Seasons = ["spring", "summer", "autumn", "winter"];

    public static IReadOnlyList<AreaEncounters> Load(NdsRom rom, Gen5Layout layout, Gen5Tables tables)
    {
        var areas = new EncounterBuilder(Gen5Pokemon.SpeciesCount);
        Archive wild = rom.ReadArchive(layout.WildEncounters);
        var areaOfScript = new Dictionary<int, int>();
        var areaOfObjects = new Dictionary<int, int>();
        for (int map = 0; map < tables.MapCount; map++)
        {
            if (tables.AreaOf(map) is not { } area)
                continue;
            if (tables.WildEncountersOf(map) is { } id && wild[id] is { Length: >= SeasonSize } record)
                AddMap(areas, area, record);
            if (tables.ScriptsOf(map) is { } script)
                areaOfScript.TryAdd(script, area);
            if (tables.ObjectsOf(map) is { } standing)
                areaOfObjects.TryAdd(standing, area);
        }

        Archive scripts = rom.ReadArchive(layout.Scripts), objects = rom.ReadArchive(layout.Objects);
        var listed = new HashSet<(int, SpecialPokemon)>();
        foreach (ScriptedPokemon place in layout.Scripted)
        {
            int? where = place.Map is { } map ? tables.AreaOf(map)
                : (place.IsObject ? areaOfObjects : areaOfScript).TryGetValue((place.Level ?? place.Species).File, out int found) ? found : null;
            if (where is not { } area || Read(scripts, place.Species) is not { } species)
                continue;
            int level = place.Kind switch
            {
                SpecialKind.Egg => 0,
                SpecialKind.Starter => StarterLevel,
                _ => Read(place.IsObject ? objects : scripts, place.Level!.Value) ?? 0,
            };
            var special = new SpecialPokemon(place.Kind, species, level, place.Note);
            if ((level is > 0 and <= 100 || place.Kind == SpecialKind.Egg) && listed.Add((area, special)))
                areas.Add(area, special);
        }

        Archive trades = rom.ReadArchive(layout.Trades);
        foreach ((int trade, int script, int? map, bool takesAny, string? note) in layout.TradePlaces)
        {
            const int givenOffset = 4, wantedOffset = 0x5C;
            int? where = map is { } place ? tables.AreaOf(place) : areaOfScript.TryGetValue(script, out int found) ? found : null;
            if (where is { } area && trades[trade] is { Length: >= wantedOffset + 4 } offer)
                areas.Add(area, new SpecialPokemon(SpecialKind.Trade, Short(offer, givenOffset), 0, note) { WantedSpecies = takesAny ? 0 : Short(offer, wantedOffset) });
        }

        if (layout.Grottoes is { } grottoes)
        {
            Archive files = rom.ReadArchive(grottoes.File);
            for (int i = 0; i < grottoes.Maps.Count; i++)
            {
                if (tables.AreaOf(grottoes.Maps[i]) is { } area && files[i] is var grotto && grotto.Length >= grottoes.Start + GrottoSize)
                    AddGrotto(areas, area, grotto.Slice(grottoes.Start, GrottoSize));
            }
        }

        if (layout.Roaming is { } roaming)
        {
            byte[] code = rom.ReadOverlay(roaming.Overlay).Code;
            if (Math.Max(roaming.Species, roaming.Level) + 2 <= code.Length && code[roaming.Level] is > 0 and <= 100 and byte level)
                areas.Add(GameData.Roaming, new SpecialPokemon(SpecialKind.OneOff, Short(code, roaming.Species), level, roaming.Note));
        }
        return areas.Build();

        static int? Read(Archive files, ScriptPlace place) => files[place.File] is var file && place.Offset + 2 <= file.Length ? Short(file, place.Offset) : null;
    }

    /// <summary>A grotto has three groups of four, from rare to common.</summary>
    internal static void AddGrotto(EncounterBuilder areas, int area, ReadOnlySpan<byte> grotto)
    {
        const int groupSize = 26, inGroup = 4, highest = 8, lowest = 12;
        ReadOnlySpan<int> chances = [5, 20, 75]; // Of the times it has a Pokemon and not an item.
        var slots = new List<WildSlot>();
        for (int i = 0; i < chances.Length * inGroup; i++)
        {
            ReadOnlySpan<byte> group = grotto[(i / inGroup * groupSize)..];
            int place = i % inGroup;
            slots.Add(new WildSlot(Short(group, place * 2), group[lowest + place], group[highest + place], chances[i / inGroup]));
        }
        // Each is a quarter of its group, so add them up before rounding.
        areas.AddMap(area, EncounterMethod.HiddenGrotto, slots.GroupBy(s => s.Species).Select(s => new WildSlot(
            s.Key, s.Min(x => x.MinLevel), s.Max(x => x.MaxLevel), Math.Max(1, s.Sum(x => x.Chance) / inGroup))));
    }

    internal static void AddMap(EncounterBuilder areas, int area, ReadOnlySpan<byte> record)
    {
        const int slotSize = 4, speciesMask = 0x7FF; // The bits above it are the form.
        int seasons = record.Length >= SeasonSize * Seasons.Length ? Seasons.Length : 1;
        int offset = SlotsStart;
        for (int i = 0; i < Methods.Length; i++)
        {
            (EncounterMethod method, int[] chances) = Methods[i];
            var bySeason = new List<WildSlot>[seasons];
            for (int season = 0; season < seasons; season++)
            {
                ReadOnlySpan<byte> table = record.Slice(season * SeasonSize, SeasonSize);
                List<WildSlot> slots = bySeason[season] = [];
                if (table[i] == 0) // Nothing appears this way.
                    continue;
                for (int slot = 0; slot < chances.Length; slot++)
                {
                    ReadOnlySpan<byte> entry = table[(offset + slot * slotSize)..];
                    slots.Add(new WildSlot(Short(entry, 0) & speciesMask, entry[2], entry[3], chances[slot]));
                }
            }
            offset += chances.Length * slotSize;

            // Those that are there all year come first, then those that depend on the season, which get a note.
            var when = bySeason.SelectMany(s => s).Select(s => s.Species).Distinct()
                .GroupBy(species => string.Join(" and ", Enumerable.Range(0, seasons).Where(s => bySeason[s].Exists(x => x.Species == species)).Select(s => Seasons[s])));
            string allYear = string.Join(" and ", Seasons.Take(seasons));
            foreach (IGrouping<string, int> group in when.OrderByDescending(g => g.Key == allYear))
            {
                foreach (List<WildSlot> slots in bySeason)
                    areas.AddMap(area, method, slots.Where(s => group.Contains(s.Species)), group.Key == allYear ? null : $"Only in {group.Key}");
            }
        }
    }

    private static int Short(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
}
