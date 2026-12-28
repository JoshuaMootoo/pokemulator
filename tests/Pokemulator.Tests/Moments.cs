using Pokemulator.Core.Games;

namespace Pokemulator.Tests;

/// <summary>Snapshots for when only what the player is doing matters.</summary>
internal static class Moments
{
    public static readonly GameSnapshot Free = new() { TrainerId = 1, PlayerName = "Red", Area = 0, PlayerIsFree = true };
    public static readonly GameSnapshot InBattle = Free with { PlayerIsFree = false, InBattle = true };
}
