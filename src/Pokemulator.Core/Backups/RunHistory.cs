using System.Globalization;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Backups;

/// <summary>One attempt at a game.</summary>
/// <param name="Run">Null if it was put away before its first Pokemon.</param>
/// <param name="IsCurrent">Whether it is the one the game opens with.</param>
/// <param name="HasSave">Whether it was put away with its save, and so can be played again.</param>
public sealed record RunEntry(int Number, NuzlockeRun? Run, bool IsCurrent, bool HasSave);

/// <summary>
/// Every run of one game. The current one is in the game's own folder. Each of the others has a folder with the same
/// things in it: the battery save, suspended game, save states and record.
/// </summary>
/// <param name="directory">The game's folder.</param>
/// <remarks>Only change anything while the game is not being played.</remarks>
public sealed class RunHistory(string directory)
{
    public const string FolderName = "past-runs";
    private const string RunPrefix = "run-";

    private string PastFolder => Path.Combine(directory, FolderName);

    /// <param name="defaults">The rules for a run nobody has picked any for.</param>
    public RunStore OpenStore(NuzlockeRules? defaults) =>
        new(Path.Combine(directory, GameSession.RunsFolderName), defaults, () => PastNumbers.DefaultIfEmpty().Max());

    /// <summary>All runs, newest first.</summary>
    public IReadOnlyList<RunEntry> Read()
    {
        RunStore store = OpenStore(null);
        IReadOnlyList<NuzlockeRun> here = store.All;
        NuzlockeRun? current = store.Latest;
        List<RunEntry> entries = [.. here.Select(r => new RunEntry(r.Number, r, IsCurrent: current!.IsSameAs(r), HasSave: false))];
        foreach (int number in PastNumbers)
        {
            IReadOnlyList<NuzlockeRun> runs = StoreIn(FolderFor(number)).All;
            NuzlockeRun? own = StoreIn(FolderFor(number)).Latest;
            if (own is null)
                entries.Add(new RunEntry(number, null, IsCurrent: false, HasSave: true));
            foreach (NuzlockeRun run in runs)
            {
                bool hasSave = run.IsSameAs(own!);
                int known = entries.FindIndex(e => e.Run?.IsSameAs(run) == true);
                if (known < 0)
                    entries.Add(new RunEntry(hasSave ? number : run.Number, run, IsCurrent: false, hasSave));
                else if (hasSave && !entries[known].IsCurrent)
                    entries[known] = new RunEntry(number, run, IsCurrent: false, HasSave: true);
            }
        }
        return [.. entries.OrderByDescending(e => e.Number)];
    }

    /// <summary>The run that got furthest, or null if there is nothing to compare.</summary>
    /// <remarks>
    /// Beating the Champion comes first, then badges. Finished runs are then judged by whiteouts and deaths, and the
    /// others by how many places they reached and then by deaths.
    /// </remarks>
    public static RunEntry? Best(IEnumerable<RunEntry> runs) => runs.Where(e => e.Run is not null)
        .OrderByDescending(e => e.Run!.IsCompleted)
        .ThenByDescending(e => e.Run!.Badges)
        .ThenBy(e => e.Run!.IsCompleted ? e.Run.Whiteouts : 0)
        .ThenBy(e => e.Run!.IsCompleted ? e.Run.DeathCount : 0)
        .ThenByDescending(e => e.Run!.VisitedAreas.Count)
        .ThenBy(e => e.Run!.DeathCount)
        .ThenBy(e => e.Number)
        .FirstOrDefault();

    /// <summary>Puts the current run away with its save, and leaves the game as if it had just been added.</summary>
    /// <returns>The number of the run that was put away, or null if there was nothing worth keeping.</returns>
    public int? StartNext()
    {
        NuzlockeRules? rules = OpenStore(null).Latest?.Rules ?? OpenStore(null).ChosenRules;
        int? kept = PutAway();
        Backup.Replace(directory, folder =>
        {
            if (rules is not null)
                StoreIn(folder).ChosenRules = rules;
        });
        return kept;
    }

    /// <summary>Puts the current run away and takes up another where it was left.</summary>
    public void GoBackTo(int number)
    {
        string folder = FolderFor(number);
        if (!Directory.Exists(folder))
            throw new InvalidDataException("That run's save is not here any more.");
        bool isRecorded = StoreIn(folder).HasRuns;
        PutAway();
        Backup.Replace(directory, target => Backup.Copy(folder, target));
        if (!isRecorded)
            Directory.Delete(folder, recursive: true); // Nothing would tell later that it is the same run.
    }

    /// <summary>Copies the current run to a folder of its own. The game's own folder is not touched, apart from the run's number.</summary>
    private int? PutAway()
    {
        RunStore store = OpenStore(null);
        NuzlockeRun? run = store.Latest;
        if (run is null && IsUnplayed())
            return null;
        int number = run?.Number ?? store.NextNumber;
        if (run is not null)
        {
            // Restoring an old backup can bring back a number that has since gone to another run.
            if (Directory.Exists(FolderFor(number)) && StoreIn(FolderFor(number)).Latest?.IsSameAs(run) != true)
                number = store.NextNumber;
            run.Number = number;
            store.Save(run);
        }

        // Complete before it takes the place of an older copy, so that a full disk or a crash loses nothing.
        string copy = Path.Combine(PastFolder, "new");
        if (Directory.Exists(copy))
            Directory.Delete(copy, recursive: true);
        try
        {
            Backup.Copy(directory, copy);
            if (Directory.Exists(FolderFor(number)))
                Directory.Delete(FolderFor(number), recursive: true);
            Directory.Move(copy, FolderFor(number));
        }
        catch
        {
            if (Directory.Exists(copy))
                Directory.Delete(copy, recursive: true);
            throw;
        }
        return number;
    }

    /// <summary>Whether the game has no save state and nothing in its battery save. An emulator can make an empty one by itself.</summary>
    private bool IsUnplayed()
    {
        string save = Path.Combine(directory, GameSession.SaveFileName);
        var states = new SaveStates(Path.Combine(directory, "states"));
        return !Enumerable.Range(1, SaveStates.Count).Any(slot => states.Read(slot) is not null)
            && (!File.Exists(save) || File.ReadAllBytes(save) is var bytes && (bytes.Length == 0 || !bytes.AsSpan().ContainsAnyExcept(bytes[0])));
    }

    private IEnumerable<int> PastNumbers => Directory.Exists(PastFolder)
        ? [.. Directory.GetDirectories(PastFolder, RunPrefix + "*")
            .Select(d => int.TryParse(Path.GetFileName(d)[RunPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0)
            .Where(n => n > 0)]
        : [];

    private string FolderFor(int number) => Path.Combine(PastFolder, $"{RunPrefix}{number}");

    private static RunStore StoreIn(string folder) => new(Path.Combine(folder, GameSession.RunsFolderName));
}
