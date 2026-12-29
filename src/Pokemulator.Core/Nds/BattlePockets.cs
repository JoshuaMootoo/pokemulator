using Pokemulator.Core.Games;

namespace Pokemulator.Core.Nds;

/// <summary>The kinds of item the bag has in a DS battle. The game keeps for each item which of them it is, and some are two.</summary>
[Flags]
internal enum BattlePockets : byte
{
    PokeBalls = 1,

    /// <summary>X Attack and the like, Guard Spec., Dire Hit, and what lets the player run from wild Pokemon.</summary>
    Boosters = 2,

    /// <summary>Everything that heals. How the games divide these up differs.</summary>
    Healing = 0xFC,

    All = PokeBalls | Boosters | Healing,
}

internal static class BattlePocketRules
{
    /// <summary>Which kinds of item can still be used.</summary>
    public static BattlePockets AllowedPockets(this Restrictions wanted) => wanted switch
    {
        { BlockBattleItems: false } => BattlePockets.All,
        { BlockedItems: ItemKinds.Healing } => BattlePockets.PokeBalls | BattlePockets.Boosters,
        { BlockedItems: ItemKinds.Boosters } => BattlePockets.PokeBalls | BattlePockets.Healing,
        _ => BattlePockets.PokeBalls,
    };
}
