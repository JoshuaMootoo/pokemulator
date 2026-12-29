namespace Pokemulator.Core.Games;

/// <summary>One slot in a game's table of wild Pokemon.</summary>
internal readonly record struct WildSlot(int Species, int MinLevel, int MaxLevel, int Chance);

/// <summary>Gathers what can be met in each area, which can span several maps such as the floors of a cave.</summary>
internal sealed class EncounterBuilder(int speciesCount)
{
    private readonly SortedDictionary<int, (List<WildPokemon> Wild, List<SpecialPokemon> Special)> _areas = [];

    /// <summary>Adds everything one method finds on one map.</summary>
    public void AddMap(int area, EncounterMethod method, IEnumerable<WildSlot> slots, string? note = null)
    {
        // Totals for this map, so a species in several slots is listed once.
        var here = new Dictionary<int, WildPokemon>();
        foreach ((int species, int low, int high, int chance) in slots)
        {
            if (species <= 0 || species >= speciesCount)
                continue;
            here[species] = here.TryGetValue(species, out WildPokemon? same)
                ? same with { MinLevel = Math.Min(same.MinLevel, low), MaxLevel = Math.Max(same.MaxLevel, high), Chance = same.Chance + chance }
                : new WildPokemon(method, species, low, high, chance, note);
        }

        List<WildPokemon> list = At(area).Wild;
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
                Note = known.Note == found.Note ? known.Note : null, // Not needed if another map has it without.
            };
        }
    }

    /// <summary>The lowest and highest level that a method finds in an area, or null when it finds nothing.</summary>
    public (int Low, int High)? LevelsOf(int area, EncounterMethod method)
    {
        WildPokemon[] found = _areas.TryGetValue(area, out var at) ? [.. at.Wild.Where(w => w.Method == method)] : [];
        return found.Length == 0 ? null : (found.Min(w => w.MinLevel), found.Max(w => w.MaxLevel));
    }

    public void Add(int area, SpecialPokemon special)
    {
        if (special.Species > 0 && special.Species < speciesCount)
            At(area).Special.Add(special);
    }

    public IReadOnlyList<AreaEncounters> Build() =>
        [.. _areas.Where(a => a.Value.Wild.Count + a.Value.Special.Count > 0)
            .Select(a => new AreaEncounters(a.Key, [.. a.Value.Wild.OrderBy(w => w.Method).ThenByDescending(w => w.Chance)], a.Value.Special))];

    private (List<WildPokemon> Wild, List<SpecialPokemon> Special) At(int area) =>
        _areas.TryGetValue(area, out var found) ? found : _areas[area] = ([], []);
}
