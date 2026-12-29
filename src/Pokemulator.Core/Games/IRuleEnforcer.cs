namespace Pokemulator.Core.Games;

/// <summary>What the game should currently stop the player doing.</summary>
public sealed record Restrictions
{
    /// <summary>Pokemon at or above this level gain no experience and cannot eat Rare Candies.</summary>
    public int LevelCap { get; init; } = 100;
    public bool BlockPokeBalls { get; init; }
    public bool BlockBattleItems { get; init; }
    public bool ForceSetMode { get; init; }

    /// <summary>Party members to keep at 0 HP.</summary>
    public IReadOnlyCollection<string> KeepFainted { get; init; } = [];
}

/// <summary>Makes the running game refuse what the rules do not allow.</summary>
internal interface IRuleEnforcer
{
    /// <summary>What this copy of the game cannot be made to refuse, described for the player.</summary>
    IReadOnlyList<string> Unavailable { get; }

    void Apply(Restrictions wanted, GameSnapshot game);

    /// <summary>Called after every frame, for what the game would get past between two calls of <see cref="Apply"/>.</summary>
    void OnFrame() { }
}
