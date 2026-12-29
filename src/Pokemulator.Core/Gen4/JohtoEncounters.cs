using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>Lists what can be met in each area of HeartGold and SoulSilver, which keep it in a form of their own.</summary>
internal static class JohtoEncounters
{
    private const int RecordSize = 0xC4;
    private const int RockSmashRate = 2, SurfingRate = 1;
    private const int LandLevels = 0x08, MorningSpecies = 0x14, DaySpecies = 0x2C, NightSpecies = 0x44;
    private const int SurfingSwarm = 0xBE, GrassSwarm = 0xBC, NightFish = 0xC0, FishingSwarm = 0xC2;
    private const string InSwarm = "During a swarm", AtNight = "At night";

    private static readonly int[] RodChances = [40, 30, 15, 10, 5];

    private static readonly (EncounterMethod Method, int Rate, int Offset, int[] Chances)[] Others =
    [
        (EncounterMethod.Surfing, SurfingRate, 0x64, Gen4Encounters.CommonWaterChances),
        (EncounterMethod.RockSmash, RockSmashRate, 0x78, [80, 20]),
        (EncounterMethod.OldRod, 3, 0x80, RodChances),
        (EncounterMethod.GoodRod, 4, 0x94, RodChances),
        (EncounterMethod.SuperRod, 5, 0xA8, RodChances),
    ];

    // Which places in the list each of these takes over.
    private static readonly (EncounterMethod Method, int[] Slots)[] FishingSwarmSlots =
        [(EncounterMethod.OldRod, [2]), (EncounterMethod.GoodRod, [0, 2, 3]), (EncounterMethod.SuperRod, [0, 1, 2, 3, 4])];
    private static readonly (EncounterMethod Method, int[] Slots)[] NightFishSlots =
        [(EncounterMethod.GoodRod, [3]), (EncounterMethod.SuperRod, [1])];

    private static readonly string[] SafariAreas =
        ["Plains", "Meadow", "Savannah", "Peak", "Rocky Beach", "Wetland", "Forest", "Swamp", "Marshland", "Wasteland", "Mountain", "Desert"];

    public static void Add(NdsRom rom, Gen4Layout layout, JohtoPlaces johto, Archive wild, Archive trades, Archive scripts, EncounterBuilder areas,
        Func<int, int?> areaOf, Func<int, int?> wildEncountersOf, Func<int, int?> scriptsOf)
    {
        Archive trees = rom.ReadArchive(johto.Headbutt);
        int? safariArea = areaOf(johto.SafariMap);
        for (int map = 0; map < layout.MapCount; map++)
        {
            if (areaOf(map) is not { } area)
                continue;
            // The Safari Zone and the contest have lists of their own. What is here for them is never used.
            if (area != safariArea && map != johto.BugContestMap && wildEncountersOf(map) is { } id && wild[id] is { Length: >= RecordSize } record)
                AddMap(areas, johto, map, area, record);
            AddTrees(areas, area, trees[map]);
        }
        if (safariArea is { } safari)
            AddSafari(areas, safari, rom.ReadArchive(johto.Safari));
        if (areaOf(johto.BugContestMap) is { } park)
            AddBugContest(areas, park, rom.ReadFile(johto.BugContest));

        if (areaOf(johto.MysteryEgg.Map) is { } shop && rom.ReadOverlay(johto.MysteryEgg.Overlay).Code is var code && johto.MysteryEgg.Offset < code.Length)
            areas.Add(shop, new SpecialPokemon(SpecialKind.Egg, code[johto.MysteryEgg.Offset], 0, "From Mr. Pokémon, by way of Professor Elm"));
        foreach ((int map, int trade, string note) in johto.Lent)
        {
            if (areaOf(map) is { } area && trades[trade] is { Length: >= 4 } lent && scriptsOf(map) is { } script
                && FindLevel(scripts[script], layout.Commands.LendPokemon, trade) is { } level)
                areas.Add(area, new SpecialPokemon(SpecialKind.Gift, Gen4Encounters.Word(lent, 0), level, note));
        }
    }

    private static void AddMap(EncounterBuilder areas, JohtoPlaces johto, int map, int area, ReadOnlySpan<byte> record)
    {
        if (record[0] != 0)
        {
            WildSlot[] day = Land(record, DaySpecies);
            areas.AddMap(area, EncounterMethod.Walking, day);
            // The rest list only what cannot be found in the usual way.
            areas.AddMap(area, EncounterMethod.WalkingInMorning, Land(record, MorningSpecies).Where(IsNew));
            areas.AddMap(area, EncounterMethod.WalkingAtNight, Land(record, NightSpecies).Where(IsNew));
            if (johto.GrassSwarmMaps.Contains(map))
                areas.AddMap(area, EncounterMethod.WalkingInSwarm, new[] { 0, 1 }.Select(ReplacedBy(day, Half(record, GrassSwarm))).Where(IsNew));

            (int Offset, string Note)[] stations = [(0x5C, "During Hoenn Sounds, on Wednesdays"), (0x60, "During Sinnoh Sounds, on Thursdays")];
            foreach ((int offset, string note) in stations)
            {
                int first = Half(record, offset), second = Half(record, offset + 2);
                areas.AddMap(area, EncounterMethod.WalkingWithRadio,
                    new[] { 2, 3 }.Select(ReplacedBy(day, first)).Concat(new[] { 4, 5 }.Select(ReplacedBy(day, second))).Where(IsNew), note);
            }

            bool IsNew(WildSlot slot) => !day.Any(d => d.Species == slot.Species);
        }

        foreach ((EncounterMethod method, int rate, int offset, int[] chances) in Others)
        {
            if (record[rate] == 0)
                continue;
            var slots = new WildSlot[chances.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                ReadOnlySpan<byte> slot = record[(offset + i * 4)..];
                slots[i] = new WildSlot(Half(slot, 2), slot[0], slot[1], chances[i]);
            }
            areas.AddMap(area, method, slots);

            if (method == EncounterMethod.Surfing && johto.SurfingSwarmMaps.Contains(map))
                AddChanged(Half(record, SurfingSwarm), [0], InSwarm);
            if (johto.FishingSwarmMaps.Contains(map))
                AddChanged(Half(record, FishingSwarm), FishingSwarmSlots.FirstOrDefault(s => s.Method == method).Slots ?? [], InSwarm);
            AddChanged(Half(record, NightFish), NightFishSlots.FirstOrDefault(s => s.Method == method).Slots ?? [], AtNight);

            void AddChanged(int species, int[] places, string note)
            {
                if (!slots.Any(s => s.Species == species))
                    areas.AddMap(area, method, places.Select(ReplacedBy(slots, species)), note);
            }
        }
    }

    private static Func<int, WildSlot> ReplacedBy(WildSlot[] slots, int species) => place => slots[place] with { Species = species };

    private static WildSlot[] Land(ReadOnlySpan<byte> record, int species)
    {
        var slots = new WildSlot[Gen4Encounters.LandChances.Length];
        for (int i = 0; i < slots.Length; i++)
            slots[i] = new WildSlot(Half(record, species + i * 2), record[LandLevels + i], record[LandLevels + i], Gen4Encounters.LandChances[i]);
        return slots;
    }

    /// <summary>Each map's trees come in three kinds, and the last kind only grows in a few places.</summary>
    private static void AddTrees(EncounterBuilder areas, int area, ReadOnlySpan<byte> record)
    {
        const int start = 4, entrySize = 4;
        int[] chances = [50, 15, 15, 10, 5, 5];
        string?[] notes = [null, "Only from some trees", "Only from special trees"];
        if (record.Length < start + notes.Length * chances.Length * entrySize)
            return;
        int trees = Half(record, 0), specialTrees = Half(record, 2);
        for (int kind = 0; kind < notes.Length; kind++)
        {
            if ((kind < 2 ? trees : specialTrees) == 0)
                continue;
            var slots = new WildSlot[chances.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                ReadOnlySpan<byte> slot = record[(start + (kind * chances.Length + i) * entrySize)..];
                slots[i] = new WildSlot(Half(slot, 0), slot[2], slot[3], chances[i]);
            }
            areas.AddMap(area, EncounterMethod.Headbutt, slots, notes[kind]);
        }
    }

    /// <summary>
    /// The player chooses which areas the Safari Zone has. Each lists ten for every time of day, then some that only
    /// come once enough objects have been placed there, in the same way for grass, water and each rod.
    /// </summary>
    private static void AddSafari(EncounterBuilder areas, int safari, Archive lists)
    {
        const int start = 8, slots = 10, times = 3, entrySize = 4, bonusConditionsSize = 4;
        EncounterMethod[] methods = [EncounterMethod.Walking, EncounterMethod.Surfing, EncounterMethod.OldRod, EncounterMethod.GoodRod, EncounterMethod.SuperRod];
        for (int i = 0; i < SafariAreas.Length; i++)
        {
            ReadOnlySpan<byte> list = lists[i];
            int at = start;
            for (int m = 0; m < methods.Length && list.Length >= start; m++)
            {
                int bonus = list[m], usual = slots * times, size = (usual + bonus * times) * entrySize;
                if (at + size > list.Length)
                    break;
                var always = new List<WildSlot>();
                var withObjects = new List<WildSlot>();
                for (int entry = 0; entry < usual + bonus * times; entry++)
                {
                    ReadOnlySpan<byte> slot = list[(at + entry * entrySize)..];
                    (entry < usual ? always : withObjects).Add(new WildSlot(Half(slot, 0), slot[2], slot[2], 100 / slots));
                }
                AddList(methods[m], always, $"In the {SafariAreas[i]} area");
                AddList(methods[m], withObjects, $"In the {SafariAreas[i]} area, with enough objects placed");
                at += size + bonus * bonusConditionsSize;
            }
        }

        // Counted once for each time of day, so take the best of them.
        void AddList(EncounterMethod method, List<WildSlot> found, string note) =>
            areas.AddMap(safari, method, found.GroupBy(s => s.Species).Select(s => new WildSlot(s.Key, s.Min(x => x.MinLevel), s.Max(x => x.MaxLevel),
                Math.Max(100 / slots, s.Sum(x => x.Chance) / times))), note);
    }

    private static void AddBugContest(EncounterBuilder areas, int park, ReadOnlySpan<byte> file)
    {
        const int entrySize = 8, entries = 10;
        string?[] notes = [null, "On Tuesdays, with the National Pokédex", "On Thursdays, with the National Pokédex", "On Saturdays, with the National Pokédex"];
        for (int set = 0; set < notes.Length && (set + 1) * entries * entrySize <= file.Length; set++)
        {
            var slots = new WildSlot[entries];
            int above = 100; // Each entry has the lowest roll that finds it.
            for (int i = 0; i < entries; i++)
            {
                ReadOnlySpan<byte> entry = file[((set * entries + i) * entrySize)..];
                slots[i] = new WildSlot(Half(entry, 0), entry[2], entry[3], Math.Max(1, above - entry[4]));
                above = entry[4];
            }
            areas.AddMap(park, EncounterMethod.BugContest, slots, notes[set]);
        }
    }

    private static int? FindLevel(ReadOnlySpan<byte> script, int command, int trade)
    {
        for (int i = 0; i + 4 <= script.Length; i++)
        {
            if (Half(script, i) == command && script[i + 2] == trade && script[i + 3] is > 0 and <= 100)
                return script[i + 3];
        }
        return null;
    }

    private static int Half(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
}
