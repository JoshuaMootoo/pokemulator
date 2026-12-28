namespace Pokemulator.Core.Games;

public enum Gender
{
    None,
    Male,
    Female,
}

public enum MoveCategory
{
    Status,
    Physical,
    Special,
}

/// <param name="Nature">1 when the nature raises this stat, -1 when it lowers it, otherwise 0.</param>
public sealed record StatLine(string Name, int Value, int Iv, int Ev, int Nature);

/// <param name="Power">Zero for status moves, and 1 for moves whose power varies.</param>
/// <param name="Accuracy">Zero for moves that skip the accuracy check.</param>
public sealed record MoveLine(string Name, string Type, MoveCategory Category, int Power, int Accuracy, int Pp, int MaxPp, string Description);

/// <summary>Everything the game's own summary screens show about one Pokemon, plus its hidden values.</summary>
public sealed record PokemonSheet
{
    public required Pokemon Pokemon { get; init; }
    public required string Species { get; init; }
    public required int Level { get; init; }
    public required bool InParty { get; init; }
    public required Gender Gender { get; init; }
    public required IReadOnlyList<string> Types { get; init; }
    // Null where the game has no such thing.
    public required string? Ability { get; init; }
    public required string? AbilityDescription { get; init; }
    public required string? Nature { get; init; }
    public required string? HeldItem { get; init; }
    public bool CanHoldItems { get; init; } = true;
    public required string? Status { get; init; }
    public required string? Met { get; init; }
    public required int? Friendship { get; init; }

    /// <summary>Null at level 100.</summary>
    public required int? ExperienceToNextLevel { get; init; }

    /// <summary>HP first and Speed last.</summary>
    public required IReadOnlyList<StatLine> Stats { get; init; }

    /// <summary>The Game Boy games have DVs and stat experience in place of IVs and EVs.</summary>
    public bool UsesOldStats { get; init; }
    public required IReadOnlyList<MoveLine> Moves { get; init; }

    /// <summary>The next move it learns by levelling up, if any.</summary>
    public required (int Level, string Name)? NextMove { get; init; }
}
