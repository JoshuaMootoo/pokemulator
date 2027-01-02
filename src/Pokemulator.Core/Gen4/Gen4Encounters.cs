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

    internal static readonly int[] LandChances = [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1];
    internal static readonly int[] CommonWaterChances = [60, 30, 5, 4, 1];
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
        if (layout.Sinnoh is { } sinnoh)
        {
            for (int map = 0; map < layout.MapCount; map++)
            {
                if (areaOf(map) is { } area && wildEncountersOf(map) is { } id && wild[id] is { Length: >= RecordSize } record)
                    AddMap(areas, area, record, hasSwarms: sinnoh.SwarmMaps.Contains(map), allowsRadar: isOutdoors(map) || sinnoh.OtherRadarMaps.Contains(map));
            }
            AddSpecialPlaces(rom.ReadArchive(sinnoh.Archive), sinnoh, wild, areas, areaOf, wildEncountersOf);
            if (sinnoh.HoneyTreesAreScripted)
                AddScriptedTrees(rom.ReadArchive(layout.Scripts), layout, sinnoh.HoneyTreeMaps, areas, areaOf, scriptsOf);
        }
        AddStartersAndFossils(rom, layout, program, areas, areaOf);

        Archive scripts = rom.ReadArchive(layout.Scripts);
        foreach (ScriptedPokemon place in layout.Scripted)
        {
            if (areaOf(place.Map) is not { } area || scriptsOf(place.Map) is not { } script)
                continue;
            foreach ((int species, int level) in FindInScript(scripts[script], layout.Commands, place))
                areas.Add(area, new SpecialPokemon(place.Kind, species, level, place.Note));
        }

        Archive trades = rom.ReadArchive(layout.Trades);
        if (layout.Johto is { } johto)
            JohtoEncounters.Add(rom, layout, johto, wild, trades, scripts, areas, areaOf, wildEncountersOf, scriptsOf);
        for (int i = 0; i < layout.TradeMaps.Count; i++)
        {
            const int wantedOffset = 0x4C;
            if (layout.TradeMaps[i] is { } map && areaOf(map) is { } area && trades[i] is { Length: >= wantedOffset + 4 } trade)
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

    private static void AddSpecialPlaces(Archive special, SinnohPlaces layout, Archive wild, EncounterBuilder areas,
        Func<int, int?> areaOf, Func<int, int?> wildEncountersOf)
    {
        const int feebasFile = 0, trophyGardenFile = 8, marshNationalFile = 9, marshFile = 10;
        const int lowest = 10, highest = 20, honeyLowest = 5, honeyHighest = 15;

        if (layout.FeebasMap is { } feebasMap && areaOf(feebasMap) is { } lake && special[feebasFile] is { Length: >= 4 } feebas)
            areas.AddMap(lake, EncounterMethod.AnyRod, [new WildSlot(Word(feebas, 0), lowest, highest, 100)], "Only on four hidden tiles, which change every day");

        int[] placeChances = [40, 20, 20, 10, 5, 5];
        (int Chance, string? Note)[] groups = [(70, null), (20, null), (1, "Only in four trees, different for every player")];
        for (int group = 0; group < groups.Length && !layout.HoneyTreesAreScripted; group++)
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

        if (layout.TrophyGardenMap is { } garden)
            AddDaily(special[trophyGardenFile], [garden], "After the Champion. " + Daily, areas);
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

    private static void AddScriptedTrees(Archive scripts, Gen4Layout layout, IReadOnlyList<int> maps, EncounterBuilder areas,
        Func<int, int?> areaOf, Func<int, int?> scriptsOf)
    {
        foreach (int map in maps)
        {
            if (areaOf(map) is { } area && scriptsOf(map) is { } script)
                areas.AddMap(area, EncounterMethod.HoneyTree, FindTree(scripts[script], layout.Commands));
        }
    }

    /// <summary>
    /// Finds the Pokemon in a tree whose script picks one itself. It draws a number, puts the species for that number in
    /// a variable, and battles whatever is in the variable. A tree with only one Pokemon does none of that.
    /// </summary>
    internal static List<WildSlot> FindTree(ReadOnlySpan<byte> script, ScriptCommands commands)
    {
        const int draw = 0x1B7, drawn = 0x800C, picked = 0x8004, mostNumbers = 100;
        for (int i = 0; i + 6 <= script.Length; i++)
        {
            int numbers = BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 4)..]);
            if (BinaryPrimitives.ReadUInt16LittleEndian(script[i..]) != draw || BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 2)..]) != drawn
                || numbers is 0 or > mostNumbers)
                continue;
            var species = new List<int>();
            for (int j = i + 6; j + 6 <= script.Length && species.Count < numbers; j++)
            {
                if (commands.SetVariable.Contains(BinaryPrimitives.ReadUInt16LittleEndian(script[j..]))
                    && BinaryPrimitives.ReadUInt16LittleEndian(script[(j + 2)..]) == picked)
                    species.Add(BinaryPrimitives.ReadUInt16LittleEndian(script[(j + 4)..]));
            }
            if (species.Count == numbers && FindLevel(script) is { } level)
                return [.. species.Select(s => new WildSlot(s, level, level, 100 / numbers))];
        }
        return [.. FindInScript(script, commands, new ScriptedPokemon(0, SpecialKind.OneOff)).Select(p => new WildSlot(p.Species, p.Level, p.Level, 100))];

        int? FindLevel(ReadOnlySpan<byte> battles)
        {
            for (int i = 0; i + 6 <= battles.Length; i++)
            {
                if (commands.Battles.Contains(BinaryPrimitives.ReadUInt16LittleEndian(battles[i..]))
                    && BinaryPrimitives.ReadUInt16LittleEndian(battles[(i + 2)..]) == picked
                    && BinaryPrimitives.ReadUInt16LittleEndian(battles[(i + 4)..]) is > 0 and <= 100 and var level)
                    return level;
            }
            return null;
        }
    }

    private static void AddStartersAndFossils(NdsRom rom, Gen4Layout layout, byte[] program, EncounterBuilder areas, Func<int, int?> areaOf)
    {
        if (areaOf(layout.Starters.Map) is { } start)
        {
            byte[] code = CodeOf(layout.Starters.Overlay);
            for (int i = 0; i < 3 && layout.Starters.Offset + (i + 1) * 4 <= code.Length; i++)
                areas.Add(start, new SpecialPokemon(SpecialKind.Starter, Word(code, layout.Starters.Offset + i * 4), layout.Starters.Level));
        }
        if (areaOf(layout.Fossils.Map) is { } museum)
        {
            const int fossils = 7;
            byte[] code = CodeOf(layout.Fossils.Overlay);
            for (int i = 0; i < fossils; i++)
                areas.Add(museum, new SpecialPokemon(SpecialKind.Gift, BinaryPrimitives.ReadUInt16LittleEndian(code.AsSpan(layout.Fossils.Offset + i * 4 + 2)), layout.Fossils.Level, "From a fossil"));
        }

        byte[] CodeOf(int? overlay) => overlay is { } number ? rom.ReadOverlay(number).Code : program;
    }

    /// <summary>
    /// Finds the commands that hand over or place a Pokemon. Scripts are not read from the start, because hacks move
    /// things around in them. A command is known by its number followed by a species and level that make sense.
    /// </summary>
    internal static List<(int Species, int Level)> FindInScript(ReadOnlySpan<byte> script, ScriptCommands commands, ScriptedPokemon wanted)
    {
        const int firstVariable = 0x4000, itemVariable = 0x8004, noLevel = 0, mostItems = 468;
        var found = new List<(int, int)>();
        int skip = wanted.Skip;
        var values = new Dictionary<int, List<int>>(); // What the script has put in each variable so far.
        for (int i = 0; i + 8 <= script.Length; i++)
        {
            int command = BinaryPrimitives.ReadUInt16LittleEndian(script[i..]);
            int species = BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 2)..]);
            int level = BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 4)..]);
            int item = BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 6)..]);
            if (commands.SetVariable.Contains(command) && species >= firstVariable && level is > 0 and < Gen4Pokemon.SpeciesCount)
            {
                // Handing over an item sets this and then how many. The number is an item, not a species.
                if (species == itemVariable && commands.SetVariable.Contains(item) && i + 10 <= script.Length
                    && BinaryPrimitives.ReadUInt16LittleEndian(script[(i + 8)..]) == itemVariable + 1)
                    continue;
                if (!values.TryGetValue(species, out List<int>? list))
                    values[species] = list = [];
                list.Add(level);
                continue;
            }

            bool fits = wanted.Kind switch
            {
                SpecialKind.Egg => command == commands.GiveEgg,
                SpecialKind.Gift => command == commands.GivePokemon && item < mostItems,
                _ => commands.Battles.Contains(command),
            };
            if (!fits || (wanted.Variable is { } variable ? species != variable && !IsOtherChoice(species, variable) : species is 0 or >= Gen4Pokemon.SpeciesCount))
                continue;

            int[] levels = wanted.Kind == SpecialKind.Egg ? [noLevel] : level >= firstVariable ? [.. values.GetValueOrDefault(level) ?? []] : [level];
            if (levels.Length == 0 || (wanted.Kind != SpecialKind.Egg && !levels.All(l => l is > 0 and <= 100)))
                continue;
            int[] choices = wanted.Variable is null ? [species] : [.. values.GetValueOrDefault(wanted.Variable.Value) ?? []];
            if (choices.Length == 0 || skip-- > 0)
                continue;
            if (wanted.Choice is { } choice)
                return [(Pick(choices, choice), Pick(levels, choice))];
            found.AddRange(choices.Select(c => (c, levels[0])));
        }
        return [.. found.Distinct()];

        static int Pick(int[] options, int choice) => options[Math.Clamp(choice < 0 ? options.Length + choice : choice, 0, options.Length - 1)];

        // The choices can be copied to another of the variables that scripts pass things in before the battle.
        static bool IsOtherChoice(int operand, int variable) => operand >= 0x8000 && variable >= 0x8000;
    }

    /// <summary>
    /// The game has these in its code. A randomiser that changes them writes its own in space it adds after the
    /// program, with the levels a little before the species.
    /// </summary>
    private static void AddRoaming(Gen4Layout layout, byte[] program, EncounterBuilder areas)
    {
        bool unchanged = layout.UnchangedRoaming is { } place && (ushort)Word(program, place.Offset) == place.Instruction;
        bool randomised = !unchanged && layout.Roaming.All(r => r.Added.Species + 4 <= program.Length
            && Word(program, r.Added.Species) is > 0 and < Gen4Pokemon.SpeciesCount && program[r.Added.Level] is > 0 and <= 100);
        foreach (RoamingPokemon roaming in layout.Roaming)
        {
            (int species, int level) = randomised ? (Word(program, roaming.Added.Species), program[roaming.Added.Level]) : (roaming.Species, roaming.Level);
            areas.Add(GameData.Roaming, new SpecialPokemon(SpecialKind.OneOff, species, level, roaming.Note));
        }
    }

    internal static int Word(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
}
