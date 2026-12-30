using Pokemulator.Core.Sprites;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Library;

/// <summary>What the first screen says about a game that is not open.</summary>
/// <param name="Player">Null when no run has started.</param>
/// <param name="Progress">In one short line.</param>
/// <param name="Team">The strongest that are alive. Which of them are in the party is only known while playing.</param>
public sealed record GameSummary(string? Player, string Progress, IReadOnlyList<SpriteKey> Team)
{
    private const int TeamSize = 6;

    /// <summary>Only for use while the game is not being played.</summary>
    public static GameSummary Read(Game game)
    {
        if (!game.IsTracked)
            return new GameSummary(null, "No Nuzlocke tracking", []);
        NuzlockeRun? run = null;
        try
        {
            run = game.OpenRuns(new NuzlockeRules()).Current;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        if (run is null)
            return new GameSummary(null, "No run yet", []);
        return new GameSummary(run.PlayerName, $"{run.Badges} {(run.Badges == 1 ? "badge" : "badges")}  ·  {run.DeathCount} dead",
            [.. run.Pokemon.Where(p => p is { IsDead: false, IsAway: false }).OrderByDescending(p => p.Level).Take(TeamSize)
                .Select(p => new SpriteKey(p.Species, IsShiny: p.IsShiny))]);
    }

    /// <summary>The day, in words where it is recent.</summary>
    public static string Ago(DateTime utc, DateTime now) => (now.Date - utc.ToLocalTime().Date).Days switch
    {
        <= 0 => "today",
        1 => "yesterday",
        < 7 and var days => $"{days} days ago",
        _ => $"{utc.ToLocalTime():d MMMM yyyy}",
    };
}
