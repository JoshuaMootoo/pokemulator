using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

public enum EncounterMethod
{
    Walking,
    Surfing,
    RockSmash,
    OldRod,
    GoodRod,
    SuperRod,
    AnyRod,
}

public enum SpecialKind
{
    Starter,
    Gift,
    Egg,
    Trade,

    /// <summary>A single Pokemon waiting on the map to be battled, such as a legendary.</summary>
    OneOff,
}

/// <param name="Chance">Percent of encounters with this method, on the map in the area where it is most common.</param>
public sealed record WildPokemon(EncounterMethod Method, int Species, int MinLevel, int MaxLevel, int Chance, string? Note = null);

/// <param name="Level">Zero for eggs, and for trades, which match the level of what you give.</param>
public sealed record SpecialPokemon(SpecialKind Kind, int Species, int Level, string? Note = null)
{
    /// <summary>What a trade asks for in return, otherwise zero.</summary>
    public int WantedSpecies { get; init; }
}

public sealed record AreaEncounters(int Area, IReadOnlyList<WildPokemon> Wild, IReadOnlyList<SpecialPokemon> Special);

/// <summary>
/// Lists what can be met in each area. Species and levels all come from the loaded ROM, at the places the game
/// itself reads them, so randomised ROMs show their own Pokemon.
/// </summary>
public static class EncounterGuide
{
    /// <summary>Stands in for an area for the Pokemon that wander the whole region.</summary>
    public const int Roaming = -1;

    private const int MostMaps = 200;

    private static readonly (EncounterMethod Method, int[] Chances)[] LandSlots = [(EncounterMethod.Walking, [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1])];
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
        var areas = new SortedDictionary<int, (List<WildPokemon> Wild, List<SpecialPokemon> Special)>();
        LoadWild(memory, layout, area => At(area).Wild);
        LoadSpecial(memory, layout, area => At(area).Special);
        return [.. areas.Where(a => a.Value.Wild.Count + a.Value.Special.Count > 0)
            .Select(a => new AreaEncounters(a.Key, [.. a.Value.Wild.OrderBy(w => w.Method).ThenByDescending(w => w.Chance)], a.Value.Special))];

        (List<WildPokemon> Wild, List<SpecialPokemon> Special) At(int area) =>
            areas.TryGetValue(area, out var found) ? found : areas[area] = ([], []);
    }

    private static void LoadWild(IGameMemory memory, GameLayout layout, Func<int, List<WildPokemon>> listFor)
    {
        var seen = new HashSet<(int, int)>();
        for (uint i = 0; i < MostMaps; i++)
        {
            uint header = layout.WildEncounters + i * Tables.WildEncounterSize;
            int group = memory.ReadU8(header), number = memory.ReadU8(header + 1);
            if (group == 0xFF)
                break;
            // Altering Cave has nine tables, but without a distribution event only the first is ever used.
            if (!seen.Add((group, number)) || AreaOf(memory, layout, group, number) is not { } area)
                continue;

            List<WildPokemon> list = listFor(area);
            string? note = area == GameFamily.Route130 ? "Only while Mirage Island is there" : null;
            AddSlots(memory, header + 4, LandSlots, list, note);
            AddSlots(memory, header + 8, WaterSlots, list);
            AddSlots(memory, header + 12, RockSlots, list);
            AddSlots(memory, header + 16, FishingSlots, list);
        }

        if (layout.Feebas != 0 && memory.ReadU16(layout.Feebas + 2) is > 0 and < Tables.SpeciesCount and var feebas)
        {
            listFor(GameFamily.Route119).Add(new WildPokemon(EncounterMethod.AnyRod, feebas, memory.ReadU8(layout.Feebas), memory.ReadU8(layout.Feebas + 1),
                100, "Only on six hidden tiles"));
        }
    }

    private static void AddSlots(IGameMemory memory, uint pointerAddress, (EncounterMethod Method, int[] Chances)[] groups,
        List<WildPokemon> list, string? note = null)
    {
        uint table = memory.ReadU32(pointerAddress);
        if (!Tables.IsRom(table))
            return;
        uint slot = memory.ReadU32(table + 4);
        if (!Tables.IsRom(slot))
            return;

        foreach ((EncounterMethod method, int[] chances) in groups)
        {
            // Totals for this map, so a species in several slots is listed once.
            var here = new Dictionary<int, WildPokemon>();
            foreach (int chance in chances)
            {
                int low = memory.ReadU8(slot), high = memory.ReadU8(slot + 1), species = memory.ReadU16(slot + 2);
                slot += 4;
                if (species is 0 or >= Tables.SpeciesCount)
                    continue;
                here[species] = here.TryGetValue(species, out WildPokemon? same)
                    ? same with { MinLevel = Math.Min(same.MinLevel, low), MaxLevel = Math.Max(same.MaxLevel, high), Chance = same.Chance + chance }
                    : new WildPokemon(method, species, low, high, chance, note);
            }

            // An area can span several maps, such as the floors of a cave.
            foreach (WildPokemon found in here.Values)
            {
                int index = list.FindIndex(w => w.Method == method && w.Species == found.Species);
                if (index < 0)
                {
                    list.Add(found);
                    continue;
                }
                WildPokemon known = list[index];
                list[index] = known with
                {
                    MinLevel = Math.Min(known.MinLevel, found.MinLevel),
                    MaxLevel = Math.Max(known.MaxLevel, found.MaxLevel),
                    Chance = Math.Max(known.Chance, found.Chance),
                };
            }
        }
    }

    private static void LoadSpecial(IGameMemory memory, GameLayout layout, Func<int, List<SpecialPokemon>> listFor)
    {
        foreach ((GameFamily.Gift gift, ScriptedPokemon at) in layout.Family.Gifts.Zip(layout.Gifts))
            Add(gift.Area, gift.Kind, at.Species, at.Level != 0 ? memory.ReadU8(at.Level) : gift.Level, gift.Note);

        int[] tradeAreas = layout.Family.TradeAreas;
        for (int i = 0; i < tradeAreas.Length; i++)
        {
            uint trade = layout.InGameTrades + (uint)(i * Tables.InGameTradeSize);
            Add(tradeAreas[i], SpecialKind.Trade, trade + 12, 0, null, wanted: memory.ReadU16(trade + 56));
        }

        void Add(int area, SpecialKind kind, uint address, int level, string? note, int wanted = 0)
        {
            int species = memory.ReadU16(address);
            if (species is not (0 or >= Tables.SpeciesCount))
                listFor(area).Add(new SpecialPokemon(kind, species, level, note) { WantedSpecies = wanted });
        }
    }

    private static int? AreaOf(IGameMemory memory, GameLayout layout, int group, int number)
    {
        uint maps = memory.ReadU32(layout.MapGroups + (uint)group * 4);
        if (!Tables.IsRom(maps))
            return null;
        uint map = memory.ReadU32(maps + (uint)number * 4);
        return Tables.IsRom(map) && memory.ReadU8(map + Tables.MapSectionOffset) is var area && area < layout.Family.EndOfAreas ? area : null;
    }
}
