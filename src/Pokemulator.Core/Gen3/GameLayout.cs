using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

/// <summary>
/// Where one version of a game keeps the data the tracker needs. Other languages and revisions move things
/// around and need their own entry in <see cref="GameLayouts"/>.
/// </summary>
internal sealed record GameLayout
{
    public required GameFamily Family { get; init; }
    public required string Title { get; init; }
    public required string Code { get; init; }
    public required byte[] Revisions { get; init; }

    // Fixed tables in the ROM
    public required uint SpeciesNames { get; init; }
    public required uint EvolutionTable { get; init; }
    public required uint AreaNames { get; init; }
    public required uint Trainers { get; init; }
    public required uint MoveNames { get; init; }
    public required uint TypeNames { get; init; }
    public required uint AbilityNames { get; init; }
    public required uint AbilityDescriptions { get; init; }
    public required uint Moves { get; init; }
    public required uint NatureStats { get; init; }
    public required uint NatureNames { get; init; }
    public required uint ExperienceTables { get; init; }
    public required uint SpeciesInfo { get; init; }
    public required uint LevelUpMoves { get; init; }
    public required uint MoveDescriptions { get; init; }
    public required uint Items { get; init; }
    public required uint InGameTrades { get; init; }
    public required uint MapGroups { get; init; }
    public required uint WildEncounters { get; init; }

    /// <summary>Zero where there is no Feebas to fish for.</summary>
    public required uint Feebas { get; init; }

    // Working RAM
    public required uint FieldControlsLocked { get; init; }
    public required uint BattleTypeFlags { get; init; }
    public required uint BattleOutcome { get; init; }
    public required uint PlayerParty { get; init; }
    public required uint EnemyParty { get; init; }
    public required uint MapHeader { get; init; }
    public required uint Main { get; init; }

    /// <summary>FireRed and LeafGreen replay recent events after loading a save, with made up data. Zero for the others.</summary>
    public uint QuestLogState { get; init; }

    // Where the save is, or if the family moves it around, where the pointers to it are.
    public required uint SaveBlock1 { get; init; }
    public required uint SaveBlock2 { get; init; }
    public required uint PokemonStorage { get; init; }

    // Functions
    public required uint Overworld { get; init; }
    public required CodeRange GainExperience { get; init; }

    /// <summary>What a Rare Candy goes through. FireRed and LeafGreen check first whether it would do anything.</summary>
    public required CodeRange[] UseItem { get; init; }
    public required CodeRange UsePokeBall { get; init; }
    public required uint IsStorageFull { get; init; }

    /// <summary>One for each kind of item that can be used in battle, other than Poke Balls.</summary>
    public required CodeRange[] UseBattleItem { get; init; }
    public required uint BoxFullMessage { get; init; }

    /// <summary>Matches <see cref="GameFamily.Gifts"/> one for one.</summary>
    public required ScriptedPokemon[] Gifts { get; init; }

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static GameLayout? For(IGameMemory memory)
    {
        Span<byte> code = stackalloc byte[4];
        memory.Read(Tables.GameCode, code);
        byte revision = memory.ReadU8(Tables.Revision);
        foreach (GameLayout layout in GameLayouts.All)
        {
            if (code.SequenceEqual(System.Text.Encoding.ASCII.GetBytes(layout.Code)) && layout.Revisions.Contains(revision))
                return layout.HasSpeciesNames(memory) ? layout : null;
        }
        return null;
    }

    /// <summary>
    /// ROM hacks often keep the original's game code but move everything. Checks a table is where we expect.
    /// A whole-file hash would be stricter, but would reject every randomised ROM. Ignores case because
    /// the Universal Pokemon Randomizer has an option that rewrites names as "Bulbasaur".
    /// </summary>
    private bool HasSpeciesNames(IGameMemory memory)
    {
        Span<byte> name = stackalloc byte[Tables.SpeciesNameLength];
        memory.Read(SpeciesNames + Tables.SpeciesNameLength, name);
        return Gen3Text.Decode(name).Equals("BULBASAUR", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>A function in the ROM.</summary>
internal readonly record struct CodeRange(uint Address, int Size);

/// <summary>Where a Pokemon that is not a random encounter is set.</summary>
/// <param name="Level">Zero for eggs and starters, which have fixed levels.</param>
internal readonly record struct ScriptedPokemon(uint Species, uint Level);
