using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Reports;

/// <summary>Where the player is and how the run is going, in three short lines.</summary>
public sealed record RunStatus(string Area, ReportLine Encounter, string Run)
{
    public static RunStatus Read(GameSession session)
    {
        var status = new RunStatus("Not started yet", new ReportLine("", Tone.Muted), "");
        session.Synchronized(() =>
        {
            if (session.Tracker is { Run: { } run } tracker && session.Data is { } data && session.Latest is { } game)
                status = Describe(run, tracker.CurrentCap(game), game, data);
        });
        return status;
    }

    private static RunStatus Describe(NuzlockeRun run, Boss? cap, GameSnapshot game, GameData data) => new(
        data.AreaName(game.Area),
        (run.EncountersLeftIn(game.Area) > 0 && run.EncounterIn(game.Area) is { Status: not EncounterStatus.InProgress } ? null : run.EncounterIn(game.Area)) switch
        {
            { Status: EncounterStatus.Caught } used => new ReportLine($"Caught {data.SpeciesName(used.Species)}", Tone.Good),
            { Status: EncounterStatus.Missed } used => new ReportLine($"Missed {data.SpeciesName(used.Species)}", Tone.Warning),
            { } used => new ReportLine($"In battle: {data.SpeciesName(used.Species)}"),
            null => new ReportLine(run.EncounterIn(game.Area) is null ? "No encounter yet" : $"{run.EncountersLeftIn(game.Area)} more to meet here", Tone.Muted),
        },
        $"{run.Badges} {(run.Badges == 1 ? "badge" : "badges")}  ·  {run.DeathCount} dead{(cap is null ? "" : $"  ·  cap {cap.TopLevel}")}");
}
