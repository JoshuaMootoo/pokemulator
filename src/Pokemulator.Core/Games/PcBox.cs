namespace Pokemulator.Core.Games;

/// <summary>One box in the PC, with null for each empty place.</summary>
public sealed record PcBox(string Name, IReadOnlyList<Pokemon?> Slots);

/// <summary>A move between the party and the PC. With both Pokemon set, they swap places.</summary>
/// <param name="PartyKey">The Pokemon to deposit, if any.</param>
/// <param name="BoxedKey">The Pokemon to withdraw, if any.</param>
/// <param name="Box">The box a deposit goes to. A swap uses the other Pokemon's place instead.</param>
public sealed record BoxMove(string? PartyKey, string? BoxedKey, int Box = 0);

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

    /// <summary>A Pokemon is no longer where it was.</summary>
    Gone,
}
