using System.Globalization;
using Pokemulator.Core.Backups;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Reports;

/// <summary>One run in the log.</summary>
/// <param name="CanReturn">Whether the player can go back to it.</param>
public sealed record RunLogRow(int Number, string Title, string Detail, bool IsBest, bool CanReturn);

/// <summary>Every run of a game in words, newest first.</summary>
public sealed record RunLog(string Summary, IReadOnlyList<RunLogRow> Rows)
{
    public static RunLog Read(RunHistory history)
    {
        IReadOnlyList<RunEntry> runs = history.Read();
        RunEntry? best = RunHistory.Best(runs);
        string summary = best is null ? "No runs yet. The first one starts by itself once you are walking around with a Pokemon."
            : $"{runs.Count} {(runs.Count == 1 ? "run" : "runs")} so far. Your best is run {best.Number}, with {best.Run!.DescribeProgress()}.";
        return new RunLog(summary, [.. runs.Select(r => Describe(r, isBest: r == best && runs.Count > 1))]);
    }

    public const string AboutStarting = "This run is put away with its save, save states and record, and the game starts from the beginning with the same rules. You can come back to it from the run log.";
    public const string AboutReturning = "The game goes back to where you left that run. The one you are playing now is put away in the run log first.";

    /// <summary>What to tell the player when a whiteout has ended the current run.</summary>
    public static string DescribeEnd(RunHistory history)
    {
        IReadOnlyList<RunEntry> runs = history.Read();
        if (runs.FirstOrDefault(r => r.IsCurrent) is not { Run: { } run } current)
            return AboutStarting;
        string best = runs.Count > 1 && RunHistory.Best(runs) == current ? " It is your best so far!" : "";
        return $"Run {current.Number} is over, with {run.DescribeProgress()}.{best}\n\n"
            + "A new run starts the game from the beginning with the same rules. This one is backed up first with its save, save states and record, and you can go back to it from Menu > Run log.";
    }

    private static RunLogRow Describe(RunEntry entry, bool isBest)
    {
        string title = $"Run {entry.Number}{(isBest ? "  ★ Best" : "")}{(entry.IsCurrent ? "  ·  Playing now" : "")}";
        if (entry.Run is not { } run)
            return new RunLogRow(entry.Number, title, "Put away before its first Pokemon", isBest, entry.HasSave);
        string how = run.IsCompleted ? "Beat the Champion"
            : run.HasFailed ? run.Events.FindLast(e => e.Kind == RunEventKind.RunFailed)?.Text.Split(". ")[0] ?? "Whited out"
            : entry.IsCurrent ? "" : "Not finished";
        string from = Day(run.StartedAt), to = entry.IsCurrent ? "now" : Day(run.LastPlayed);
        string when = from == to ? from : $"{from} to {to}";
        string detail = $"{run.PlayerName}  ·  {run.DescribeProgress()}\n{(how.Length > 0 ? how + "\n" : "")}{when}";
        if (entry is { IsCurrent: false, HasSave: false })
            detail += "\nIts save was not kept";
        return new RunLogRow(entry.Number, title, detail, isBest, entry.HasSave);
    }

    private static string Day(DateTimeOffset time) => time.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture);
}
