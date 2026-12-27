using System.Buffers.Binary;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

/// <summary>Names and evolutions, read from the loaded ROM. That keeps them right for randomised ROMs, and means the app ships none of the game's text.</summary>
public sealed class GameData
{
    private readonly string[] _species;
    private readonly string[] _areas;
    private readonly bool[][] _ancestors;

    private readonly GameFamily _family;

    private GameData(IGameMemory memory, GameLayout layout)
    {
        _family = layout.Family;
        Title = layout.Title;
        Bosses = LevelCaps.Load(memory, layout);
        Encounters = EncounterGuide.Load(memory, layout);
        _species = LoadSpecies(memory, layout);
        _areas = LoadAreas(memory, layout);
        _ancestors = LoadEvolutionLines(memory, layout);
    }

    /// <summary>Which game this is, such as "Pokemon Emerald".</summary>
    public string Title { get; }

    /// <summary>Every area where a Pokemon can be found or received, in the game's own order.</summary>
    public IReadOnlyList<AreaEncounters> Encounters { get; }

    /// <summary>The trainers who set the level cap, in the order they are fought.</summary>
    public IReadOnlyList<Boss> Bosses { get; }

    public string SpeciesName(int species) =>
        (uint)species < _species.Length ? _species[species] : $"Unknown ({species})";

    public string AreaName(int area) =>
        area == EncounterGuide.Roaming ? $"Roaming {_family.RegionName}"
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

    internal static GameData Load(IGameMemory memory, GameLayout layout) => new(memory, layout);

    private static string[] LoadSpecies(IGameMemory memory, GameLayout layout)
    {
        var raw = new byte[Tables.SpeciesCount * Tables.SpeciesNameLength];
        memory.Read(layout.SpeciesNames, raw);
        var names = new string[Tables.SpeciesCount];
        for (int i = 0; i < names.Length; i++)
            names[i] = Gen3Text.ToTitleCase(Gen3Text.Decode(raw.AsSpan(i * Tables.SpeciesNameLength, Tables.SpeciesNameLength)));
        return names;
    }

    private static string[] LoadAreas(IGameMemory memory, GameLayout layout)
    {
        GameFamily family = layout.Family;
        var names = new string[family.EndOfAreas];
        Array.Fill(names, "");
        Span<byte> text = stackalloc byte[24];
        for (int i = family.FirstArea; i < names.Length; i++)
        {
            uint pointer = memory.ReadU32(layout.AreaNames + (uint)((i - family.FirstArea) * family.AreaEntrySize) + family.AreaNamePointer);
            if (!Tables.IsRom(pointer))
                continue;
            memory.Read(pointer, text);
            names[i] = Gen3Text.ToTitleCase(Gen3Text.Decode(text));
            if (family.RoutesAbove.TryGetValue(i, out int route))
                names[i] += $" (Route {route})";
        }
        return names;
    }

    private static bool[][] LoadEvolutionLines(IGameMemory memory, GameLayout layout)
    {
        const int rowSize = Tables.EvolutionsPerSpecies * Tables.EvolutionSize;
        var table = new byte[Tables.SpeciesCount * rowSize];
        memory.Read(layout.EvolutionTable, table);

        // For each species, everything it can evolve from, directly or through several steps, plus itself.
        var ancestors = new bool[Tables.SpeciesCount][];
        for (int i = 0; i < ancestors.Length; i++)
        {
            ancestors[i] = new bool[Tables.SpeciesCount];
            ancestors[i][i] = true;
        }

        // Repeat until nothing changes. Randomised evolutions can form loops, so walking a tree is not safe.
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int species = 1; species < Tables.SpeciesCount; species++)
            {
                for (int evolution = 0; evolution < Tables.EvolutionsPerSpecies; evolution++)
                {
                    ReadOnlySpan<byte> entry = table.AsSpan(species * rowSize + evolution * Tables.EvolutionSize);
                    int method = BinaryPrimitives.ReadUInt16LittleEndian(entry);
                    int target = BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
                    if (method == 0 || target is <= 0 or >= Tables.SpeciesCount)
                        continue;
                    for (int i = 0; i < Tables.SpeciesCount; i++)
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
