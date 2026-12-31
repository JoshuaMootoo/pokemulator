using Pokemulator.Core.Games;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Reports;

/// <summary>One thing to decide about the rules, for the apps to show as a tick box or a list.</summary>
/// <param name="Options">What there is to pick from. Empty for a tick box, where 0 is off and 1 is on.</param>
/// <param name="Read">Which option some rules have.</param>
/// <param name="With">The same rules with another option.</param>
/// <param name="IsShown">Whether it matters, given the other rules.</param>
public sealed record RuleChoice(string Label, IReadOnlyList<string> Options, Func<NuzlockeRules, int> Read,
    Func<NuzlockeRules, int, NuzlockeRules> With, Func<NuzlockeRules, bool> IsShown)
{
    /// <summary>The heading a level for each boss belongs under. Those depend on the game, so the apps add them.</summary>
    public const string Levels = "Levels";

    private static readonly string[] Strictness = ["Off", "Warn me", "Enforce"];

    /// <summary>Every choice, under the heading it belongs to.</summary>
    public static IReadOnlyList<(string Heading, IReadOnlyList<RuleChoice> Choices)> All { get; } =
    [
        ("Fainting",
        [
            Watched("Fainted Pokemon stay fainted", WatchedRules.DeadStayDead, r => r.DeadStayDead, (r, on) => r with { DeadStayDead = on }),
            new("When you white out", ["Start a new run", "Only count it", "Off"],
                r => (int)r.Whiteouts, (r, i) => r with { Whiteouts = (WhiteoutRule)i }, _ => true),
        ]),
        ("Catching",
        [
            Watched("Limit catches in each area", WatchedRules.Encounters, r => r.OneCatchPerArea, (r, on) => r with { OneCatchPerArea = on }),
            new("Wild Pokemon that count in each area", [.. Enumerable.Range(1, NuzlockeRules.MostEncounters).Select(n => n == 1 ? "Only the first" : $"The first {n}")],
                r => r.EncountersPerArea - 1, (r, i) => r with { EncountersPerArea = i + 1 }, r => r.OneCatchPerArea),
            new("Duplicates do not use up an area", ["Off", "The whole evolution line", "Only the same Pokemon"],
                r => !r.DupesClause ? 0 : r.DupesAreExact ? 2 : 1, (r, i) => r with { DupesClause = i > 0, DupesAreExact = i == 2 }, r => r.OneCatchPerArea),
            Tick("Shinies can always be caught", r => r.ShinyClause, (r, on) => r with { ShinyClause = on }, r => r.OneCatchPerArea),
        ]),
        (Levels,
        [
            Watched("Level cap at the next boss's strongest Pokemon", WatchedRules.LevelCap, r => r.LevelCap, (r, on) => r with { LevelCap = on }),
            new("Move the cap", [.. Enumerable.Range(-NuzlockeRules.MostCapOffset, NuzlockeRules.MostCapOffset * 2 + 1).Reverse().Select(DescribeOffset)],
                r => NuzlockeRules.MostCapOffset - r.CapOffset, (r, i) => r with { CapOffset = NuzlockeRules.MostCapOffset - i }, r => r.LevelCap),
        ]),
        ("Battles",
        [
            new("No items in battle, except Poke Balls", ["Off", "In trainer battles", "In every battle"],
                r => !r.NoBattleItems ? 0 : r.ItemsInWildBattles ? 1 : 2, (r, i) => r with { NoBattleItems = i > 0, ItemsInWildBattles = i == 1 }, _ => true),
            new("Items to refuse", ["All of them", "All but X items", "Only X items"],
                r => (int)r.RefusedItems, (r, i) => r with { RefusedItems = (ItemKinds)i }, r => r.NoBattleItems),
            Tick("Set mode. No free switch after beating a Pokemon", r => r.SetMode, (r, on) => r with { SetMode = on }),
        ]),
        ("Warnings only",
        [
            Tick("Nickname everything", r => r.Nicknames, (r, on) => r with { Nicknames = on }),
            Tick("No two party Pokemon with the same first type", r => r.UniqueTypes, (r, on) => r with { UniqueTypes = on }),
            Tick("No gifts, trades or eggs after your starter", r => r.NoGifts, (r, on) => r with { NoGifts = on }),
        ]),
        ("Save states",
        [
            Tick("Loading one also rewinds the tracker", r => r.RewindWithStates, (r, on) => r with { RewindWithStates = on }),
        ]),
    ];

    private static RuleChoice Tick(string label, Func<NuzlockeRules, bool> read, Func<NuzlockeRules, bool, NuzlockeRules> with, Func<NuzlockeRules, bool>? isShown = null) =>
        new(label, [], r => read(r) ? 1 : 0, (r, i) => with(r, i == 1), isShown ?? (_ => true));

    private static RuleChoice Watched(string label, WatchedRules rule, Func<NuzlockeRules, bool> read, Func<NuzlockeRules, bool, NuzlockeRules> with) =>
        new(label, Strictness, r => !read(r) ? 0 : r.Enforces(rule) ? 2 : 1,
            (r, i) => with(r, i > 0) with { OnlyWarn = i == 1 ? r.OnlyWarn | rule : r.OnlyWarn & ~rule }, _ => true);

    private static string DescribeOffset(int offset) => offset switch
    {
        0 => "Exactly their level",
        > 0 => $"{offset} above",
        _ => $"{-offset} below",
    };
}
