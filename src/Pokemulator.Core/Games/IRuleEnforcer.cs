namespace Pokemulator.Core.Games;

/// <summary>What can be used from the bag in battle, other than Poke Balls.</summary>
public enum ItemKinds
{
    All,

    /// <summary>Everything but <see cref="Boosters"/>. That is mostly healing.</summary>
    Healing,

    /// <summary>X Attack and the like, Guard Spec. and Dire Hit.</summary>
    Boosters,
}

/// <summary>What the game should currently stop the player doing.</summary>
public sealed record Restrictions
{
    /// <summary>Pokemon at or above this level gain no experience and cannot eat Rare Candies.</summary>
    public int LevelCap { get; init; } = 100;
    public bool BlockPokeBalls { get; init; }
    public bool BlockBattleItems { get; init; }

    /// <summary>Which items <see cref="BlockBattleItems"/> is about.</summary>
    public ItemKinds BlockedItems { get; init; }
    public bool ForceSetMode { get; init; }

    /// <summary>Party members to keep at 0 HP. In a battle too, or a Revive would bring them back until it ends.</summary>
    public IReadOnlyCollection<string> KeepFainted { get; init; } = [];

    /// <summary>Whether nobody in the party may be revived, because everyone who fainted is dead.</summary>
    public bool RefuseRevival { get; init; }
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
