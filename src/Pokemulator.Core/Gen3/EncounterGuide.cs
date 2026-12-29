using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen3;

/// <summary>
/// Lists what can be met in each area. Species and levels all come from the loaded ROM, at the places the game
/// itself reads them, so randomised ROMs show their own Pokemon.
/// </summary>
internal static class EncounterGuide
{
    private const int MostMaps = 200;

    private static readonly (EncounterMethod Method, int[] Chances)[] LandSlots = [(EncounterMethod.Walking, [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1])];
    private static readonly (EncounterMethod Method, int[] Chances)[] NightSlots = [(EncounterMethod.WalkingAtNight, LandSlots[0].Chances)];
    private static readonly (EncounterMethod Method, int[] Chances)[] WaterSlots = [(EncounterMethod.Surfing, [60, 30, 5, 4, 1])];
    private static readonly (EncounterMethod Method, int[] Chances)[] RockSlots = [(EncounterMethod.RockSmash, [60, 30, 5, 4, 1])];
    private static readonly (EncounterMethod Method, int[] Chances)[] FishingSlots =
    [
        (EncounterMethod.OldRod, [70, 30]),
        (EncounterMethod.GoodRod, [60, 20, 20]),
        (EncounterMethod.SuperRod, [40, 40, 15, 4, 1]),
    ];

    internal static IReadOnlyList<AreaEncounters> Load(IGameMemory memory, GameLayout layout)
    {
        var areas = new EncounterBuilder(layout.Family.Sizes.Species);
        LoadWild(memory, layout, areas);
        if (layout.HasSwarmsAndRaids)
        {
            LoadSwarms(memory, areas);
            LoadRaids(memory, layout, areas);
        }
        LoadSpecial(memory, layout, areas);
        return areas.Build();
    }

    private static void LoadWild(IGameMemory memory, GameLayout layout, EncounterBuilder areas)
    {
        LoadWild(memory, layout, layout.WildEncounters, LandSlots, areas);
        if (layout.NightEncounters != 0)
            LoadWild(memory, layout, layout.NightEncounters, NightSlots, areas);

        if (layout.Feebas != 0 && memory.ReadU16(layout.Feebas + 2) is > 0 and var feebas && feebas < layout.Family.Sizes.Species)
        {
            areas.AddMap(GameFamily.Route119, EncounterMethod.AnyRod,
                [new WildSlot(feebas, memory.ReadU8(layout.Feebas), memory.ReadU8(layout.Feebas + 1), 100)], "Only on six hidden tiles");
        }
    }

    private static void LoadWild(IGameMemory memory, GameLayout layout, uint table,
        (EncounterMethod Method, int[] Chances)[] landSlots, EncounterBuilder areas)
    {
        var seen = new HashSet<(int, int)>();
        for (uint i = 0; i < MostMaps; i++)
        {
            uint header = table + i * Tables.WildEncounterSize;
            int group = memory.ReadU8(header), number = memory.ReadU8(header + 1);
            if (group == 0xFF)
                break;
            // Altering Cave has nine tables, but without a distribution event only the first is ever used.
            if (!seen.Add((group, number)) || AreaOf(memory, layout, group, number) is not { } area)
                continue;

            string? note = area == GameFamily.Route130 ? "Only while Mirage Island is there" : null;
            AddSlots(memory, header + 4, landSlots, areas, area, note);
            AddSlots(memory, header + 8, WaterSlots, areas, area);
            AddSlots(memory, header + 12, RockSlots, areas, area);
            AddSlots(memory, header + 16, FishingSlots, areas, area);
        }
    }

    private static void AddSlots(IGameMemory memory, uint pointerAddress, (EncounterMethod Method, int[] Chances)[] groups,
        EncounterBuilder areas, int area, string? note = null)
    {
        uint table = memory.ReadU32(pointerAddress);
        if (!Tables.IsRom(table))
            return;
        uint slot = memory.ReadU32(table + 4);
        if (!Tables.IsRom(slot))
            return;

        foreach ((EncounterMethod method, int[] chances) in groups)
        {
            var slots = new List<WildSlot>();
            foreach (int chance in chances)
            {
                slots.Add(new WildSlot(memory.ReadU16(slot + 2), memory.ReadU8(slot), memory.ReadU8(slot + 1), chance));
                slot += 4;
            }
            areas.AddMap(area, method, slots, note);
        }
    }

    /// <summary>Half of what is met in the grass on a day with a swarm, at the levels the grass has anyway.</summary>
    private static void LoadSwarms(IGameMemory memory, EncounterBuilder areas)
    {
        const int entrySize = 4, chance = 50;
        for (uint i = 0; i < UnboundSpecials.SwarmCount; i++)
        {
            uint entry = UnboundSpecials.Swarms + i * entrySize;
            int area = memory.ReadU8(entry);
            if (areas.LevelsOf(area, EncounterMethod.Walking) is var (low, high))
                areas.AddMap(area, EncounterMethod.WalkingInSwarm, [new WildSlot(memory.ReadU16(entry + 2), low, high, chance)]);
        }
    }

    private static void LoadRaids(IGameMemory memory, GameLayout layout, EncounterBuilder areas)
    {
        const int raidSize = 30, listSize = 8;
        for (int area = UnboundSpecials.FirstRaidArea; area < layout.Family.EndOfAreas; area++)
        {
            for (int stars = 1; stars < UnboundSpecials.RaidStars; stars++)
            {
                uint list = UnboundSpecials.Raids + (uint)(((area - UnboundSpecials.FirstRaidArea) * UnboundSpecials.RaidStars + stars) * listSize);
                uint raids = memory.ReadU32(list), levels = UnboundSpecials.RaidLevels + (uint)stars * 2;
                int count = memory.ReadU16(list + 4);
                if (!Tables.IsRom(raids) || count == 0)
                    continue;
                areas.AddMap(area, EncounterMethod.Raid, Enumerable.Range(0, count).Select(i => new WildSlot(
                    memory.ReadU16(raids + (uint)(i * raidSize)), memory.ReadU8(levels), memory.ReadU8(levels + 1), Math.Max(1, 100 / count))));
            }
        }
    }

    private static void LoadSpecial(IGameMemory memory, GameLayout layout, EncounterBuilder areas)
    {
        foreach ((GameFamily.Gift gift, ScriptedPokemon at) in layout.Family.Gifts.Zip(layout.Gifts))
            Add(gift.Area, gift.Kind, at.Species != 0 ? memory.ReadU16(at.Species) : at.FixedSpecies, at.Level != 0 ? memory.ReadU8(at.Level) : gift.Level, gift.Note);

        int[] tradeAreas = layout.Family.TradeAreas;
        for (int i = 0; i < tradeAreas.Length; i++)
        {
            uint trade = layout.InGameTrades + (uint)(i * Tables.InGameTradeSize);
            Add(tradeAreas[i], SpecialKind.Trade, memory.ReadU16(trade + 12), 0, null, wanted: memory.ReadU16(trade + 56));
        }

        void Add(int area, SpecialKind kind, int species, int level, string? note, int wanted = 0) =>
            areas.Add(area, new SpecialPokemon(kind, species, level, note) { WantedSpecies = wanted });
    }

    private static int? AreaOf(IGameMemory memory, GameLayout layout, int group, int number)
    {
        uint maps = memory.ReadU32(layout.MapGroups + (uint)group * 4) ^ layout.MapGroupKey;
        if (!Tables.IsRom(maps))
            return null;
        uint map = memory.ReadU32(maps + (uint)number * 4);
        return Tables.IsRom(map) && memory.ReadU8(map + Tables.MapSectionOffset) is var area && area < layout.Family.EndOfAreas ? area : null;
    }
}
