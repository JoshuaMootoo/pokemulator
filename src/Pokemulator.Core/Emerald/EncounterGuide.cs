using Pokemulator.Core.Emulation;
using A = Pokemulator.Core.Emerald.EmeraldAddresses;

namespace Pokemulator.Core.Emerald;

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
    private const int Route119 = 34, Route130 = 45;

    private static readonly (EncounterMethod Method, int[] Chances)[] LandSlots = [(EncounterMethod.Walking, [20, 20, 10, 10, 10, 10, 5, 5, 4, 4, 1, 1])];
    private static readonly (EncounterMethod Method, int[] Chances)[] WaterSlots = [(EncounterMethod.Surfing, [60, 30, 5, 4, 1])];
    private static readonly (EncounterMethod Method, int[] Chances)[] RockSlots = [(EncounterMethod.RockSmash, [60, 30, 5, 4, 1])];
    private static readonly (EncounterMethod Method, int[] Chances)[] FishingSlots =
    [
        (EncounterMethod.OldRod, [70, 30]),
        (EncounterMethod.GoodRod, [60, 20, 20]),
        (EncounterMethod.SuperRod, [40, 40, 15, 4, 1]),
    ];

    // Where the game's scripts name a species. The level sits a fixed distance after it.
    private static readonly (int Area, SpecialKind Kind, uint Species, uint LevelOffset, string? Note)[] Scripted =
    [
        (0, SpecialKind.Gift, 0x081FA076, 2, "One of three, after completing the Hoenn Pokedex"),
        (0, SpecialKind.Gift, 0x081FA117, 2, "One of three, after completing the Hoenn Pokedex"),
        (0, SpecialKind.Gift, 0x081FA1B8, 2, "One of three, after completing the Hoenn Pokedex"),
        (3, SpecialKind.Egg, 0x081EA783, 0, "From the old lady by the hot springs"),
        (10, SpecialKind.Gift, 0x08211A44, 2, "Revived from the Root Fossil"),
        (10, SpecialKind.Gift, 0x08211AE7, 2, "Revived from the Claw Fossil"),
        (13, SpecialKind.Gift, 0x0822286B, 2, "In Steven's house, after the Champion"),
        (Route119, SpecialKind.Gift, 0x0827005B, 2, "At the Weather Institute"),
        (Route119, SpecialKind.OneOff, 0x0827238D, 2, "Unseen until you have the Devon Scope"),
        (35, SpecialKind.OneOff, 0x081F56DF, 2, "On the bridge, with Steven"),
        (35, SpecialKind.OneOff, 0x0827238D, 2, "Unseen until you have the Devon Scope"),
        (62, SpecialKind.OneOff, 0x082377B2, 2, "Looks like an item"),
        (62, SpecialKind.OneOff, 0x082377FF, 2, "Looks like an item"),
        (62, SpecialKind.OneOff, 0x0823784C, 2, "Looks like an item"),
        (197, SpecialKind.OneOff, 0x082339EE, 2, "Looks like an item"),
        (197, SpecialKind.OneOff, 0x08233A3B, 2, "Looks like an item"),
        (81, SpecialKind.OneOff, 0x08238F65, 2, null),
        (82, SpecialKind.OneOff, 0x0822DA0F, 2, null),
        (83, SpecialKind.OneOff, 0x08239067, 2, null),
        (85, SpecialKind.OneOff, 0x0823972E, 2, null),
        (203, SpecialKind.OneOff, 0x0823B040, 2, "After the Champion"),
        (205, SpecialKind.OneOff, 0x0823B111, 2, "After the Champion"),
        (58, SpecialKind.OneOff, 0x08242D29, 2, "The odd tree"),
        (73, SpecialKind.OneOff, 0x08242BA7, 5, "Needs an event ticket"),
        (73, SpecialKind.OneOff, 0x08242BBA, 5, "Needs an event ticket"),
        (200, SpecialKind.OneOff, 0x08267FF7, 5, "Needs an event ticket"),
        (201, SpecialKind.OneOff, 0x08267E47, 5, "Needs an event ticket"),
        (211, SpecialKind.OneOff, 0x082691CE, 5, "Needs an event ticket"),
        (211, SpecialKind.OneOff, 0x082692F2, 5, "Needs an event ticket"),
    ];

    private static readonly int[] TradeAreas = [10, 11, 6, 58];

    internal static IReadOnlyList<AreaEncounters> Load(IGameMemory memory)
    {
        var areas = new SortedDictionary<int, (List<WildPokemon> Wild, List<SpecialPokemon> Special)>();
        LoadWild(memory, area => At(area).Wild);
        LoadSpecial(memory, area => At(area).Special);
        return [.. areas.Where(a => a.Value.Wild.Count + a.Value.Special.Count > 0)
            .Select(a => new AreaEncounters(a.Key, [.. a.Value.Wild.OrderBy(w => w.Method).ThenByDescending(w => w.Chance)], a.Value.Special))];

        (List<WildPokemon> Wild, List<SpecialPokemon> Special) At(int area) =>
            areas.TryGetValue(area, out var found) ? found : areas[area] = ([], []);
    }

    private static void LoadWild(IGameMemory memory, Func<int, List<WildPokemon>> listFor)
    {
        var seen = new HashSet<(int, int)>();
        for (uint i = 0; i < MostMaps; i++)
        {
            uint header = A.WildEncounters + i * A.WildEncounterSize;
            int group = memory.ReadU8(header), number = memory.ReadU8(header + 1);
            if (group == 0xFF)
                break;
            // Altering Cave has nine tables, but without a distribution event only the first is ever used.
            if (!seen.Add((group, number)) || AreaOf(memory, group, number) is not { } area)
                continue;

            List<WildPokemon> list = listFor(area);
            string? note = area == Route130 ? "Only while Mirage Island is there" : null;
            AddSlots(memory, header + 4, LandSlots, list, note);
            AddSlots(memory, header + 8, WaterSlots, list);
            AddSlots(memory, header + 12, RockSlots, list);
            AddSlots(memory, header + 16, FishingSlots, list);
        }

        if (memory.ReadU16(A.Feebas + 2) is > 0 and < A.SpeciesCount and var feebas)
        {
            listFor(Route119).Add(new WildPokemon(EncounterMethod.AnyRod, feebas, memory.ReadU8(A.Feebas), memory.ReadU8(A.Feebas + 1),
                100, "Only on six hidden tiles"));
        }
    }

    private static void AddSlots(IGameMemory memory, uint pointerAddress, (EncounterMethod Method, int[] Chances)[] groups,
        List<WildPokemon> list, string? note = null)
    {
        uint table = memory.ReadU32(pointerAddress);
        if (!IsRom(table))
            return;
        uint slot = memory.ReadU32(table + 4);
        if (!IsRom(slot))
            return;

        foreach ((EncounterMethod method, int[] chances) in groups)
        {
            // Totals for this map, so a species in several slots is listed once.
            var here = new Dictionary<int, WildPokemon>();
            foreach (int chance in chances)
            {
                int low = memory.ReadU8(slot), high = memory.ReadU8(slot + 1), species = memory.ReadU16(slot + 2);
                slot += 4;
                if (species is 0 or >= A.SpeciesCount)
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

    private static void LoadSpecial(IGameMemory memory, Func<int, List<SpecialPokemon>> listFor)
    {
        for (uint i = 0; i < 3; i++)
            Add(16, SpecialKind.Starter, A.Starters + i * 2, 5, "One of three, from Professor Birch's bag");
        foreach ((int area, SpecialKind kind, uint species, uint levelOffset, string? note) in Scripted)
            Add(area, kind, species, levelOffset == 0 ? 0 : memory.ReadU8(species + levelOffset), note);

        for (int i = 0; i < TradeAreas.Length; i++)
        {
            uint trade = A.InGameTrades + (uint)(i * A.InGameTradeSize);
            Add(TradeAreas[i], SpecialKind.Trade, trade + 12, 0, null, wanted: memory.ReadU16(trade + 56));
        }

        // The roaming pair are set in code. They are the same species as the two on Southern Island, which randomisers keep in step.
        Add(Roaming, SpecialKind.OneOff, 0x08242BA7, 40, "After the Champion, one of these two");
        Add(Roaming, SpecialKind.OneOff, 0x08242BBA, 40, "After the Champion, one of these two");

        void Add(int area, SpecialKind kind, uint address, int level, string? note, int wanted = 0)
        {
            int species = memory.ReadU16(address);
            if (species is not (0 or >= A.SpeciesCount))
                listFor(area).Add(new SpecialPokemon(kind, species, level, note) { WantedSpecies = wanted });
        }
    }

    private static int? AreaOf(IGameMemory memory, int group, int number)
    {
        uint maps = memory.ReadU32(A.MapGroups + (uint)group * 4);
        if (!IsRom(maps))
            return null;
        uint map = memory.ReadU32(maps + (uint)number * 4);
        return IsRom(map) && memory.ReadU8(map + A.MapSectionOffset) is < A.AreaCount and var area ? area : null;
    }

    private static bool IsRom(uint address) => address is >= 0x08000000 and < 0x0A000000;
}
