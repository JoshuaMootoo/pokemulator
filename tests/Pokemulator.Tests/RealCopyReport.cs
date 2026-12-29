using Pokemulator.Core.Games;

namespace Pokemulator.Tests;

/// <summary>Lists what was read from a real game, to compare with the game itself.</summary>
internal static class RealCopyReport
{
    /// <summary>Writes to the file POKEMULATOR_REPORT names, if it is set.</summary>
    public static void Write(GameData data)
    {
        if (Environment.GetEnvironmentVariable("POKEMULATOR_REPORT") is not { } report)
            return;
        var lines = new List<string>();
        foreach (IReadOnlyList<Boss> bosses in data.BossesByDifficulty)
            lines.Add(string.Join(", ", bosses.Select(b => $"{b.Name} {b.TopLevel}")));
        foreach (AreaEncounters area in data.Encounters)
        {
            lines.Add($"== {data.AreaName(area.Area)}");
            lines.AddRange(area.Wild.Select(w => $"  {w.Method} {data.SpeciesName(w.Species)} {w.MinLevel}-{w.MaxLevel} {w.Chance}% {w.Note}"));
            lines.AddRange(area.Special.Select(s => $"  {s.Kind} {data.SpeciesName(s.Species)} {s.Level} {s.Note} {(s.WantedSpecies != 0 ? "for " + data.SpeciesName(s.WantedSpecies) : "")}"));
        }
        File.WriteAllLines(report, lines);
    }
}
