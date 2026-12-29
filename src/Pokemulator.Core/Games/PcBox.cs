namespace Pokemulator.Core.Games;

/// <summary>One box in the PC, with null for each empty place.</summary>
/// <param name="CanMove">
/// Whether Pokemon can be moved in and out. The Game Boy games keep all but the current box in the save itself, where
/// a change would be there for good even if the player never saves, and then a Pokemon could be lost or doubled.
/// </param>
public sealed record PcBox(string Name, IReadOnlyList<Pokemon?> Slots, bool CanMove = true);

/// <summary>A move between the party and the PC. With both Pokemon set, they swap places.</summary>
/// <param name="PartyKey">The Pokemon to deposit, if any.</param>
/// <param name="BoxedKey">The Pokemon to withdraw, if any.</param>
/// <param name="Box">The box a deposit goes to. A swap uses the other Pokemon's place instead.</param>
/// <param name="Hp">
/// How much HP a withdrawn Pokemon has, or null for what the game would give it. Most games heal whoever leaves the PC,
/// which is fair next to a Pokemon Center, but not from anywhere.
/// </param>
public sealed record BoxMove(string? PartyKey, string? BoxedKey, int Box = 0, int? Hp = null);

public enum BoxMoveResult
{
    Done,

    /// <summary>The player is in a battle, a menu or a conversation, or the game is using its data.</summary>
    Busy,

    /// <summary>Nobody left in the party could fight.</summary>
    NobodyLeft,
    HoldsMail,
    PartyFull,
    BoxFull,

    /// <summary>The box is not one that can be changed. See <see cref="PcBox.CanMove"/>.</summary>
    OtherBox,

    /// <summary>A Pokemon is no longer where it was.</summary>
    Gone,
}
