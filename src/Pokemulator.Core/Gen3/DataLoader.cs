using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen3;

/// <summary>Reads a game's <see cref="GameData"/> out of its ROM.</summary>
internal static class DataLoader
{
    public static GameData Load(IGameMemory memory, GameLayout layout) =>
        new(LoadSpecies(memory, layout), LoadAreas(memory, layout), LoadEvolutions(memory, layout))
        {
            Title = layout.Title,
            RegionName = layout.Family.RegionName,
            LessonLoan = layout.Family.LessonLoan,
            ReadFirstType = species => SheetReader.FirstTypeOf(memory, layout, species),
            BossesByDifficulty = LevelCaps.Load(memory, layout),
            Encounters = EncounterGuide.Load(memory, layout),
        };

    private static string[] LoadSpecies(IGameMemory memory, GameLayout layout)
    {
        int count = layout.Family.Sizes.Species;
        var raw = new byte[count * Tables.SpeciesNameLength];
        memory.Read(layout.SpeciesNames, raw);
        var names = new string[count];
        for (int i = 0; i < names.Length; i++)
            names[i] = GameText.ToTitleCase(Gen3Text.Decode(raw.AsSpan(i * Tables.SpeciesNameLength, Tables.SpeciesNameLength)));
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
            names[i] = GameText.ToTitleCase(Gen3Text.Decode(text));
            if (family.RoutesAbove.TryGetValue(i, out int route))
                names[i] += $" (Route {route})";
        }
        return names;
    }

    private static List<(int From, int To)> LoadEvolutions(IGameMemory memory, GameLayout layout)
    {
        int count = layout.Family.Sizes.Species, perSpecies = layout.Family.Sizes.EvolutionsPerSpecies;
        int rowSize = perSpecies * Tables.EvolutionSize;
        var table = new byte[count * rowSize];
        memory.Read(layout.EvolutionTable, table);

        var evolutions = new List<(int, int)>();
        for (int species = 1; species < count; species++)
        {
            for (int evolution = 0; evolution < perSpecies; evolution++)
            {
                ReadOnlySpan<byte> entry = table.AsSpan(species * rowSize + evolution * Tables.EvolutionSize);
                int method = BinaryPrimitives.ReadUInt16LittleEndian(entry);
                int target = BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
                if (method != 0 && target > 0 && target < count)
                    evolutions.Add((species, target));
            }
        }
        return evolutions;
    }
}
