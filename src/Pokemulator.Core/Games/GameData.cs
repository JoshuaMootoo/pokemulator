namespace Pokemulator.Core.Games;

/// <summary>A trainer who sets the level cap until beaten.</summary>
public sealed record Boss(string Name, int TopLevel);

/// <summary>Names, encounters and evolutions, read from the loaded ROM. That keeps them right for randomised ROMs, and means the app ships none of the game's text.</summary>
public sealed class GameData
{
    /// <summary>Stands in for an area for the Pokemon that wander the whole region.</summary>
    public const int Roaming = -1;

    private readonly string[] _species;
    private readonly string[] _areas;
    private readonly bool[][] _ancestors;
    private readonly int[] _lines;

    /// <param name="evolutions">Pairs of species, where the first can evolve into the second.</param>
    internal GameData(string[] species, string[] areas, IReadOnlyCollection<(int From, int To)> evolutions)
    {
        _species = species;
        _areas = areas;
        _ancestors = FindEvolutionLines(species, evolutions);
        _lines = NumberLines(species.Length, evolutions);
    }

    /// <summary>Which game this is, such as "Pokemon Emerald".</summary>
    public required string Title { get; init; }

    /// <summary>Such as "Hoenn".</summary>
    public required string RegionName { get; init; }

    /// <summary>A Pokemon the game lends the player for a lesson in catching, if it does.</summary>
    public LoanedPokemon? LessonLoan { get; init; }

    /// <summary>Every area where a Pokemon can be found or received, in the game's own order.</summary>
    public required IReadOnlyList<AreaEncounters> Encounters { get; init; }

    /// <summary>The bosses on each of the game's difficulties.</summary>
    public required IReadOnlyList<IReadOnlyList<Boss>> BossesByDifficulty { get; init; }

    /// <summary>The trainers who set the level cap, in the order they are fought.</summary>
    public IReadOnlyList<Boss> Bosses => BossesByDifficulty[0];

    /// <summary>The same, on one of the game's difficulties.</summary>
    public IReadOnlyList<Boss> BossesOn(int difficulty) =>
        BossesByDifficulty[(uint)difficulty < BossesByDifficulty.Count ? difficulty : 0];

    /// <summary>How many badges there are to earn.</summary>
    public int BadgeCount { get; init; } = 8;

    public string SpeciesName(int species) =>
        (uint)species < _species.Length ? _species[species] : $"Unknown ({species})";

    /// <summary>Gives the name of a species' first type.</summary>
    public required Func<int, string> ReadFirstType { get; init; }

    /// <summary>The first of a species' types, or its only one. Read from the ROM, as randomisers can change it.</summary>
    public string FirstTypeOf(int species) => ReadFirstType(species);

    public string AreaName(int area) =>
        area == Roaming ? $"Roaming {RegionName}"
        : HasArea(area) ? _areas[area] : $"Area {area}";

    /// <summary>Whether an area is in this game, rather than one of the others it can trade with.</summary>
    public bool HasArea(int area) => (uint)area < _areas.Length && _areas[area].Length > 0;

    /// <summary>
    /// Whether two species belong to the same evolution line, meaning both come from some shared species.
    /// Follows the loaded ROM, so it stays right when a randomiser has changed the evolutions.
    /// </summary>
    public bool SameEvolutionLine(int a, int b)
    {
        if (a == b)
            return true;
        if ((uint)a >= _ancestors.Length || (uint)b >= _ancestors.Length)
            return false;
        for (int i = 0; i < _ancestors.Length; i++)
        {
            if (_ancestors[a][i] && _ancestors[b][i])
                return true;
        }
        return false;
    }

    /// <summary>A number shared by every species that evolution connects, so it stays the same as a Pokemon evolves.</summary>
    internal int LineOf(int species) => (uint)species < _lines.Length ? _lines[species] : species;

    private static int[] NumberLines(int count, IReadOnlyCollection<(int From, int To)> evolutions)
    {
        int[] lines = [.. Enumerable.Range(0, count)];
        foreach ((int from, int to) in evolutions)
        {
            int kept = Math.Min(lines[from], lines[to]), replaced = Math.Max(lines[from], lines[to]);
            for (int i = 0; i < count; i++)
            {
                if (lines[i] == replaced)
                    lines[i] = kept;
            }
        }
        return lines;
    }

    private static bool[][] FindEvolutionLines(string[] names, IReadOnlyCollection<(int From, int To)> evolutions)
    {
        // For each species, everything it can evolve from, directly or through several steps, plus itself.
        var ancestors = new bool[names.Length][];
        for (int i = 0; i < ancestors.Length; i++)
        {
            ancestors[i] = new bool[names.Length];
            ancestors[i][i] = true;
        }
        // Hacks list each form of a Pokemon as a species of its own, with the same name.
        foreach (IGrouping<string, int> forms in Enumerable.Range(1, names.Length - 1).GroupBy(i => names[i]).Where(g => char.IsLetter(g.Key.FirstOrDefault())))
        {
            foreach (int form in forms)
                ancestors[form][forms.First()] = true;
        }

        // Repeat until nothing changes. Randomised evolutions can form loops, so walking a tree is not safe.
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach ((int from, int to) in evolutions)
            {
                for (int i = 0; i < ancestors.Length; i++)
                {
                    if (ancestors[from][i] && !ancestors[to][i])
                        ancestors[to][i] = changed = true;
                }
            }
        }
        return ancestors;
    }
}

/// <summary>A Pokemon that is only the player's for a moment.</summary>
/// <param name="Area">Where the player is given it.</param>
public sealed record LoanedPokemon(int Area, int Level);
