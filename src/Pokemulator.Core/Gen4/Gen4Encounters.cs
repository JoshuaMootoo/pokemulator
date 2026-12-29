using System.Buffers.Binary;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>
/// Lists what can be met in each area. Species and levels all come from the ROM, at the places the game itself reads
/// them, so randomised ROMs show their own Pokemon.
/// </summary>
internal static class Gen4Encounters
{
    private const int RecordSize = 424;
    private const string Daily = "Which ones are there changes every day";

    private static readonly int[] LandChances = [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1];
    private static readonly int[] CommonWaterChances = [60, 30, 5, 4, 1];
    private static readonly int[] BetterRodChances = [40, 40, 15, 4, 1];

    private static readonly (EncounterMethod Method, int Offset, int[] Chances)[] Water =
    [
        (EncounterMethod.Surfing, 0xCC, CommonWaterChances),
        (EncounterMethod.OldRod, 0x124, CommonWaterChances),
        (EncounterMethod.GoodRod, 0x150, BetterRodChances),
        (EncounterMethod.SuperRod, 0x17C, BetterRodChances),
    ];

    // Each of these swaps the species in a few of the usual places, and leaves the levels as they are.
    private static readonly (EncounterMethod Method, int Offset, int[] Slots)[] Changes =
    [
        (EncounterMethod.WalkingInMorning, 0, [2, 3]), // What the usual places hold.
        (EncounterMethod.WalkingAtNight, 0x74, [2, 3]),
        (EncounterMethod.WalkingInSwarm, 0x64, [0, 1]),
        (EncounterMethod.PokeRadar, 0x7C, [4, 5, 10, 11]),
    ];
    private const int DayOffset = 0x6C;

    public static IReadOnlyList<AreaEncounters> Load(NdsRom rom, Gen4Layout layout, byte[] program,
        Func<int, int?> areaOf, Func<int, int?> wildEncountersOf, Func<int, int?> scriptsOf, Func<int, bool> isOutdoors)
    {
        var areas = new EncounterBuilder(Gen4Pokemon.SpeciesCount);
        Archive wild = rom.ReadArchive(layout.WildEncounters);
        for (int map = 0; map < layout.MapCount; map++)
        {
            if (areaOf(map) is { } area && wildEncountersOf(map) is { } id && wild[id] is { Length: >= RecordSize } record)
                AddMap(areas, area, record, hasSwarms: layout.SwarmMaps.Contains(map), allowsRadar: isOutdoors(map));
        }
        AddSpecialPlaces(rom.ReadArchive(layout.SpecialEncounters), layout, wild, areas, areaOf, wildEncountersOf);
        AddStartersAndFossils(rom, layout, program, areas, areaOf);

        Archive scripts = rom.ReadArchive(layout.Scripts);
        foreach (ScriptedPokemon place in layout.Scripted)
        {
            if (areaOf(place.Map) is { } area && scriptsOf(place.Map) is { } script && FindInScript(scripts[script], place.Kind, place.Variable) is { } found)
                areas.Add(area, new SpecialPokemon(place.Kind, found.Species, found.Level, place.Note));
        }

        Archive trades = rom.ReadArchive(layout.Trades);
        for (int i = 0; i < layout.TradeMaps.Count; i++)
        {
            const int wantedOffset = 0x4C;
            if (areaOf(layout.TradeMaps[i]) is { } area && trades[i] is { Length: >= wantedOffset + 4 } trade)
                areas.Add(area, new SpecialPokemon(SpecialKind.Trade, Word(trade, 0), 0) { WantedSpecies = Word(trade, wantedOffset) });
        }

        AddRoaming(layout, program, areas);
        return areas.Build();
    }

    private static void AddMap(EncounterBuilder areas, int area, ReadOnlySpan<byte> record, bool hasSwarms, bool allowsRadar)
    {
        if (Word(record, 0) != 0)
        {
            // The table lists what the morning has. The day covers more hours, so it is the usual one here.
            var usual = new WildSlot[LandChances.Length];
            var morning = new WildSlot[LandChances.Length];
            for (int i = 0; i < usual.Length; i++)
            {
                ReadOnlySpan<byte> slot = record[(4 + i * 8)..];
                usual[i] = morning[i] = new WildSlot(Word(slot, 4), slot[0], slot[0], LandChances[i]);
            }
            usual[2] = usual[2] with { Species = Word(record, DayOffset) };
            usual[3] = usual[3] with { Species = Word(record, DayOffset + 4) };
            areas.AddMap(area, EncounterMethod.Walking, usual);

            // The rest list only what cannot be found in the usual way.
            foreach ((EncounterMethod method, int offset, int[] places) in Changes)
            {
                // Some caves have entries for these that the game never uses.
                if ((method == EncounterMethod.WalkingInSwarm && !hasSwarms) || (method == EncounterMethod.PokeRadar && !allowsRadar))
                    continue;
                var added = new List<WildSlot>();
                for (int i = 0; i < places.Length; i++)
                {
                    int species = offset == 0 ? morning[places[i]].Species : Word(record, offset + i * 4);
                    if (!usual.Any(s => s.Species == species))
                        added.Add(usual[places[i]] with { Species = species });
                }
                areas.AddMap(area, method, added);
            }
        }

        foreach ((EncounterMethod method, int offset, int[] chances) in Water)
        {
            if (Word(record, offset) == 0)
                continue;
            var slots = new List<WildSlot>();
            for (int i = 0; i < chances.Length; i++)
            {
                ReadOnlySpan<byte> slot = record[(offset + 4 + i * 8)..];
                slots.Add(new WildSlot(Word(slot, 4), slot[1], slot[0], chances[i]));
            }
            areas.AddMap(area, method, slots);
        }
    }

    private static void AddSpecialPlaces(Archive special, Gen4Layout layout, Archive wild, EncounterBuilder areas,
        Func<int, int?> areaOf, Func<int, int?> wildEncountersOf)
    {
        const int feebasFile = 0, trophyGardenFile = 8, marshNationalFile = 9, marshFile = 10;
        const int lowest = 10, highest = 20, honeyLowest = 5, honeyHighest = 15;

        if (areaOf(layout.FeebasMap) is { } lake && special[feebasFile] is { Length: >= 4 } feebas)
            areas.AddMap(lake, EncounterMethod.AnyRod, [new WildSlot(Word(feebas, 0), lowest, highest, 100)], "Only on four hidden tiles, which change every day");

        int[] placeChances = [40, 20, 20, 10, 5, 5];
        (int Chance, string? Note)[] groups = [(70, null), (20, null), (1, "Only in four trees, different for every player")];
        for (int group = 0; group < groups.Length; group++)
        {
            ReadOnlySpan<byte> tree = special[layout.HoneyTreeFile + group];
            var slots = new List<WildSlot>();
            for (int i = 0; i < placeChances.Length && (i + 1) * 4 <= tree.Length; i++)
                slots.Add(new WildSlot(Word(tree, i * 4), honeyLowest, honeyHighest, placeChances[i] * groups[group].Chance));
            // Percentages of percentages, so add them up before rounding.
            WildSlot[] totals = [.. slots.GroupBy(s => s.Species).Select(s => s.First() with { Chance = Math.Max(1, s.Sum(x => x.Chance) / 100) })];
            foreach (int area in layout.HoneyTreeMaps.Select(areaOf).OfType<int>().Distinct())
                areas.AddMap(area, EncounterMethod.HoneyTree, totals, groups[group].Note);
        }

        AddDaily(special[trophyGardenFile], [layout.TrophyGardenMap], "After the Champion. " + Daily, areas);
        AddDaily(special[marshFile], layout.GreatMarshMaps, Daily, areas);
        AddDaily(special[marshNationalFile], layout.GreatMarshMaps, "With the National Pokedex. " + Daily, areas);

        void AddDaily(ReadOnlySpan<byte> list, IReadOnlyList<int> maps, string note, EncounterBuilder builder)
        {
            int[] species = new int[list.Length / 4];
            for (int i = 0; i < species.Length; i++)
                species[i] = Word(list, i * 4);
            foreach (int map in maps)
            {
                if (areaOf(map) is not { } area || wildEncountersOf(map) is not { } id || wild[id] is not { Length: >= RecordSize } record)
                    continue;
                const int firstPlace = 6; // They take the seventh and eighth places, and those places' levels.
                int low = Math.Min(record[4 + firstPlace * 8], record[4 + (firstPlace + 1) * 8]);
                int high = Math.Max(record[4 + firstPlace * 8], record[4 + (firstPlace + 1) * 8]);
                builder.AddMap(area, EncounterMethod.WalkingOnSomeDays,
                    species.Distinct().Select(s => new WildSlot(s, low, high, LandChances[firstPlace])), note);
            }
        }
    }

    private static void AddStartersAndFossils(NdsRom rom, Gen4Layout layout, byte[] program, EncounterBuilder areas, Func<int, int?> areaOf)
    {
        if (areaOf(layout.Starters.Map) is { } start)
        {
            byte[] code = rom.ReadOverlay(layout.Starters.Overlay).Code;
            for (int i = 0; i < 3 && layout.Starters.Offset + (i + 1) * 4 <= code.Length; i++)
                areas.Add(start, new SpecialPokemon(SpecialKind.Starter, Word(code, layout.Starters.Offset + i * 4), layout.Starters.Level));
        }
        if (areaOf(layout.Fossils.Map) is { } museum)
        {
            int table = (int)(layout.Fossils.Table - NdsRom.ProgramStart);
            for (int i = 0; i < layout.Fossils.Count; i++)
                areas.Add(museum, new SpecialPokemon(SpecialKind.Gift, BinaryPrimitives.ReadUInt16LittleEndian(program.AsSpan(table + i * 4 + 2)), layout.Fossils.Level, "From a fossil"));
        }
    }

    /// <summary>
    /// Finds the command that hands over or places a Pokemon. Scripts are not read from the start, because hacks move
    /// things around in them. A command is known by its number followed by a species and level that make sense.
    /// </summary>
    internal static (int Species, int Level)? FindInScript(ReadOnlySpan<byte> script, SpecialKind kind, int? variable = null)
    {
        const ushort givePokemon = 0x96, giveEgg = 0x97;
        const ushort wildBattle = 0x124, legendaryBattle = 0x2BD, fatefulBattle = 0x318, giratinaBattle = 0x319;
        const ushort setVariable = 0x28, firstVariable = 0x4000;
        const ushort noItem = 0, mostItems = 468;
        int? chosen = null;
        for (int i = 0; i + 8 <= script.Length; i++)
        {
            ushort command = BinaryPrimitives.ReadUInt16LittleEndian(script[i..]);
            int species = BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 2)..]);
            int level = BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 4)..]);
            int item = BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 6)..]);
            bool levelFits = level is > 0 and <= 100;
            if (variable is not null)
            {
                // The script puts each choice in a variable first, then starts the battle with whichever fits.
                if (command == setVariable && species == variable && level is > 0 and < Gen4Pokemon.SpeciesCount)
                    chosen ??= level;
                else if (chosen is { } choice && command is wildBattle or legendaryBattle && species >= firstVariable && levelFits)
                    return (choice, level);
                continue;
            }
            if (species is 0 or >= Gen4Pokemon.SpeciesCount)
                continue;
            switch (kind)
            {
                case SpecialKind.Egg when command == giveEgg:
                    return (species, 0);
                case SpecialKind.Gift when command == givePokemon && levelFits && item is >= noItem and < mostItems:
                case SpecialKind.OneOff when command is wildBattle or legendaryBattle or fatefulBattle or giratinaBattle && levelFits:
                    return (species, level);
            }
        }
        return null;
    }

    /// <summary>
    /// The game has these in its code. A randomiser that changes them writes its own in space it adds after the
    /// program, with the levels a little before the species.
    /// </summary>
    private static void AddRoaming(Gen4Layout layout, byte[] program, EncounterBuilder areas)
    {
        bool randomised = layout.Roaming.All(r => r.Added.Species + 4 <= program.Length
            && Word(program, r.Added.Species) is > 0 and < Gen4Pokemon.SpeciesCount && program[r.Added.Level] is > 0 and <= 100);
        foreach (RoamingPokemon roaming in layout.Roaming)
        {
            (int species, int level) = randomised ? (Word(program, roaming.Added.Species), program[roaming.Added.Level]) : (roaming.Species, roaming.Level);
            areas.Add(GameData.Roaming, new SpecialPokemon(SpecialKind.OneOff, species, level, roaming.Note));
        }
    }

    private static int Word(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
}
