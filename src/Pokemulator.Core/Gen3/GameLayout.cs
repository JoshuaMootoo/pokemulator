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

    /// <summary>Where different Pokemon come out at night, or zero.</summary>
    public uint NightEncounters { get; init; }

    /// <summary>Unbound combines each pointer in <see cref="MapGroups"/> with this number.</summary>
    public uint MapGroupKey { get; init; }

    // Working RAM
    public required uint FieldControlsLocked { get; init; }
    public required uint BattleTypeFlags { get; init; }

    /// <summary>The message on screen in battle, with the names filled in.</summary>
    public required uint BattleText { get; init; }
    public required uint BattleOutcome { get; init; }
    public required uint PlayerParty { get; init; }

    /// <summary>How many Pokemon the game thinks are in the party. Zero where Pokemon cannot be moved to and from the PC.</summary>
    public uint PartyCount { get; init; }
    public required uint EnemyParty { get; init; }
    public required uint MapHeader { get; init; }
    public required uint Main { get; init; }

    /// <summary>FireRed and LeafGreen replay recent events after loading a save, with made up data. Zero for the others.</summary>
    public uint QuestLogState { get; init; }

    /// <summary>Which difficulty the player has chosen, for games that let them.</summary>
    public uint Difficulty { get; init; }

    /// <summary>The Poke Balls, for games that keep the bag outside the save block.</summary>
    public uint PokeBalls { get; init; }

    /// <summary>Each PC box, for games that spread them around and pack them to 58 bytes a Pokemon.</summary>
    public uint[] PackedBoxes { get; init; } = [];

    /// <summary>The name of each of <see cref="PackedBoxes"/>.</summary>
    public uint[] PackedBoxNames { get; init; } = [];

    /// <summary>For games whose own engine can already enforce some rules.</summary>
    public OwnRules? OwnRules { get; init; }

    // Where the save is, or if the family moves it around, where the pointers to it are.
    public required uint SaveBlock1 { get; init; }
    public required uint SaveBlock2 { get; init; }
    public required uint PokemonStorage { get; init; }

    /// <summary>For tapping the game's menus, or null where that is not supported.</summary>
    public MenuLayout? Menus { get; init; }

    // Functions
    public required uint Overworld { get; init; }
    public CodeRange GainExperience { get; init; }

    /// <summary>What a Rare Candy goes through. FireRed and LeafGreen check first whether it would do anything.</summary>
    public CodeRange[] UseItem { get; init; } = [];
    public CodeRange UsePokeBall { get; init; }
    public uint IsStorageFull { get; init; }

    /// <summary>One for each kind of item that can be used in battle, other than Poke Balls. X Attack and the like come first.</summary>
    public CodeRange[] UseBattleItem { get; init; } = [];
    public uint BoxFullMessage { get; init; }

    /// <summary>Matches <see cref="GameFamily.Gifts"/> one for one.</summary>
    public required ScriptedPokemon[] Gifts { get; init; }

    /// <summary>Whether the tables in <see cref="UnboundSpecials"/> are there.</summary>
    public bool HasSwarmsAndRaids { get; init; }

    /// <summary>Returns null when the loaded game is not one the tracker understands.</summary>
    public static GameLayout? For(IGameMemory memory)
    {
        Span<byte> code = stackalloc byte[4];
        memory.Read(Tables.GameCode, code);
        byte revision = memory.ReadU8(Tables.Revision);
        foreach (GameLayout layout in GameLayouts.All)
        {
            if (code.SequenceEqual(System.Text.Encoding.ASCII.GetBytes(layout.Code)) && layout.Revisions.Contains(revision))
                return layout.HasSpeciesNames(memory) ? layout : UnboundLayout.TryCreate(memory);
        }
        return null;
    }

    /// <summary>
    /// ROM hacks often keep the original's game code but move everything. Checks a table is where we expect.
    /// A whole-file hash would be stricter, but would reject every randomised ROM. Ignores case because
    /// the Universal Pokemon Randomizer has an option that rewrites names as "Bulbasaur".
    /// </summary>
    internal bool HasSpeciesNames(IGameMemory memory)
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
/// <param name="FixedSpecies">Used when the species has no address.</param>
internal readonly record struct ScriptedPokemon(uint Species, uint Level, int FixedSpecies = 0);

/// <summary>The parts of a game's code that already enforce Nuzlocke rules, once switched on.</summary>
/// <param name="LevelCap">The function that returns the current level cap.</param>
/// <param name="CapIsOff">Branches taken when the player has not asked the game for a level cap.</param>
/// <param name="CatchingIsBlocked">The function that returns whether a battle forbids catching.</param>
internal sealed record OwnRules(KnownCode LevelCap, KnownCode[] CapIsOff, KnownCode CatchingIsBlocked);

/// <summary>Code at an address, and what should be there.</summary>
internal readonly record struct KnownCode(uint Address, ushort[] Expected);
