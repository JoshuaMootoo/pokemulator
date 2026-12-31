namespace Pokemulator.Core.Reports;

/// <summary>What one version of the app added.</summary>
public sealed record WhatsNew(string Version, IReadOnlyList<string> Changes)
{
    /// <summary>Every version, newest first. The first is this one.</summary>
    public static IReadOnlyList<WhatsNew> All { get; } = Load();

    public static string ThisVersion => All[0].Version;

    /// <summary>What to show when the app opens, or nothing if the player has seen it.</summary>
    /// <param name="seen">The version whose changes were last seen, or null if none have been.</param>
    /// <param name="isNewPlayer">Someone who has only just installed the app has nothing to catch up on.</param>
    public static IReadOnlyList<WhatsNew> Since(string? seen, bool isNewPlayer) =>
        seen is null ? isNewPlayer ? [] : [All[0]]
        : [.. All.TakeWhile(v => System.Version.Parse(v.Version) > (System.Version.TryParse(seen, out System.Version? last) ? last : new System.Version()))];

    public string Text => string.Join("\n\n", Changes.Select(c => $"•  {c}"));

    private static List<WhatsNew> Load()
    {
        const string heading = "## ", change = "- ";
        using var reader = new StreamReader(typeof(WhatsNew).Assembly.GetManifestResourceStream("changelog")!);
        var versions = new List<(string Version, List<string> Changes)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith(heading, StringComparison.Ordinal))
                versions.Add((line[heading.Length..].Trim(), []));
            else if (line.StartsWith(change, StringComparison.Ordinal))
                versions[^1].Changes.Add(line[change.Length..].Trim());
        }
        return [.. versions.Select(v => new WhatsNew(v.Version, v.Changes))];
    }
}
