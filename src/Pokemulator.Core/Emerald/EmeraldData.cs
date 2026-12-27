using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using A = Pokemulator.Core.Emerald.EmeraldAddresses;

namespace Pokemulator.Core.Emerald;

/// <summary>Names and evolutions, read from the loaded ROM. That keeps them right for randomised ROMs, and means the app ships none of the game's text.</summary>
public sealed class EmeraldData
{
    private readonly string[] _species;
    private readonly string[] _areas;
    private readonly bool[][] _ancestors;

    private EmeraldData(string[] species, string[] areas, bool[][] ancestors, IReadOnlyList<AreaEncounters> encounters, IReadOnlyList<Boss> bosses)
    {
        Bosses = bosses;
        Encounters = encounters;
        _species = species;
        _areas = areas;
        _ancestors = ancestors;
    }

    /// <summary>Every area where a Pokemon can be found or received, in the game's own order.</summary>
    public IReadOnlyList<AreaEncounters> Encounters { get; }

    /// <summary>The trainers who set the level cap, in the order they are fought.</summary>
    public IReadOnlyList<Boss> Bosses { get; }

    public string SpeciesName(int species) =>
        (uint)species < _species.Length ? _species[species] : $"Unknown ({species})";

    public string AreaName(int area) =>
        area == EncounterGuide.Roaming ? "Roaming Hoenn"
        : (uint)area < _areas.Length && _areas[area].Length > 0 ? _areas[area] : $"Area {area}";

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

    internal static EmeraldData Load(IGameMemory memory) =>
        new(LoadSpecies(memory), LoadAreas(memory), LoadEvolutionLines(memory), EncounterGuide.Load(memory), LevelCaps.Load(memory));

    private static string[] LoadSpecies(IGameMemory memory)
    {
        var raw = new byte[A.SpeciesCount * A.SpeciesNameLength];
        memory.Read(A.SpeciesNames, raw);
        var names = new string[A.SpeciesCount];
        for (int i = 0; i < names.Length; i++)
            names[i] = Gen3Text.ToTitleCase(Gen3Text.Decode(raw.AsSpan(i * A.SpeciesNameLength, A.SpeciesNameLength)));
        return names;
    }

    private static string[] LoadAreas(IGameMemory memory)
    {
        var names = new string[A.AreaCount];
        Span<byte> text = stackalloc byte[24];
        for (int i = 0; i < names.Length; i++)
        {
            uint pointer = memory.ReadU32(A.RegionMapEntries + (uint)(i * A.AreaEntrySize) + 4);
            names[i] = "";
            if (pointer is < 0x08000000 or >= 0x0A000000)
                continue;
            memory.Read(pointer, text);
            names[i] = Gen3Text.ToTitleCase(Gen3Text.Decode(text));
            if (A.RouteAbove(i) is { } route)
                names[i] += $" (Route {route})";
        }
        return names;
    }

    private static bool[][] LoadEvolutionLines(IGameMemory memory)
    {
        const int rowSize = A.EvolutionsPerSpecies * A.EvolutionSize;
        var table = new byte[A.SpeciesCount * rowSize];
        memory.Read(A.EvolutionTable, table);

        // For each species, everything it can evolve from, directly or through several steps, plus itself.
        var ancestors = new bool[A.SpeciesCount][];
        for (int i = 0; i < ancestors.Length; i++)
        {
            ancestors[i] = new bool[A.SpeciesCount];
            ancestors[i][i] = true;
        }

        // Repeat until nothing changes. Randomised evolutions can form loops, so walking a tree is not safe.
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int species = 1; species < A.SpeciesCount; species++)
            {
                for (int evolution = 0; evolution < A.EvolutionsPerSpecies; evolution++)
                {
                    ReadOnlySpan<byte> entry = table.AsSpan(species * rowSize + evolution * A.EvolutionSize);
                    int method = BinaryPrimitives.ReadUInt16LittleEndian(entry);
                    int target = BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
                    if (method == 0 || target is <= 0 or >= A.SpeciesCount)
                        continue;
                    for (int i = 0; i < A.SpeciesCount; i++)
                    {
                        if (ancestors[species][i] && !ancestors[target][i])
                            ancestors[target][i] = changed = true;
                    }
                }
            }
        }
        return ancestors;
    }
}
