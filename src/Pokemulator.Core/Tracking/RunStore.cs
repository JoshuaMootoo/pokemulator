using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Tracking;

/// <summary>Keeps each run as a JSON file, one per in-game trainer ID.</summary>
/// <param name="defaults">The rules for a run nobody has picked any for.</param>
/// <param name="highestPastRun">Gives the number of the last run that was put away, or zero.</param>
public sealed class RunStore(string directory, NuzlockeRules? defaults = null, Func<int>? highestPastRun = null)
{
    public NuzlockeRun? Load(uint trainerId)
    {
        string path = PathFor(trainerId);
        if (!File.Exists(path))
            return null;
        try
        {
            using FileStream stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, RunJson.Default.NuzlockeRun);
        }
        catch (JsonException)
        {
            // Keep the damaged file for recovery instead of overwriting it with a new run.
            File.Move(path, $"{path}.damaged", overwrite: true);
            return null;
        }
    }

    public void Save(NuzlockeRun run)
    {
        Directory.CreateDirectory(directory);
        string path = PathFor(run.TrainerId);
        string temporary = path + ".tmp";
        using (FileStream stream = File.Create(temporary))
            JsonSerializer.Serialize(stream, run, RunJson.Default.NuzlockeRun);
        File.Move(temporary, path, overwrite: true); // Swap in one step so a crash cannot leave half a file.
    }

    /// <summary>Whether any playthrough of this game has been recorded.</summary>
    public bool HasRuns => TrainerIds.Any();

    /// <summary>Every playthrough recorded here, oldest first and numbered.</summary>
    public IReadOnlyList<NuzlockeRun> All
    {
        get
        {
            List<NuzlockeRun> runs = [.. TrainerIds.ToList().Select(Load).OfType<NuzlockeRun>().OrderBy(r => r.StartedAt)];
            int last = runs.Exists(r => r.Number == 0) ? highestPastRun?.Invoke() ?? 0 : 0;
            foreach (NuzlockeRun run in runs)
                last = run.Number = run.Number > 0 ? run.Number : last + 1;
            return runs;
        }
    }

    /// <summary>The number for a run that starts now.</summary>
    public int NextNumber => Math.Max(All.Select(r => r.Number).DefaultIfEmpty().Max(), highestPastRun?.Invoke() ?? 0) + 1;

    /// <summary>The playthrough something last happened in, even if it has failed.</summary>
    public NuzlockeRun? Latest => All.MaxBy(r => r.LastPlayed);

    /// <summary>The playthrough something last happened in, unless it has failed. Null when the next one has yet to start.</summary>
    public NuzlockeRun? Current => Latest is { HasFailed: false } run ? run : null;

    /// <summary>What a run starts with if no rules are picked for it.</summary>
    public NuzlockeRules Defaults => defaults ?? new NuzlockeRules();

    /// <summary>Changes the rules of a run that is not being played, or picks them for the next if given none.</summary>
    public void SetRules(NuzlockeRun? run, NuzlockeRules rules)
    {
        if (run is null)
        {
            ChosenRules = rules;
            return;
        }
        if (run.Rules == rules)
            return;
        run.Rules = rules;
        run.Events.Add(new RunEvent(DateTimeOffset.UtcNow, RunEventKind.RulesChanged, NuzlockeTracker.RulesChangedText));
        Save(run);
    }

    /// <summary>The rules picked for a run that has not started, or null if none have been.</summary>
    public NuzlockeRules? ChosenRules
    {
        get
        {
            try
            {
                return File.Exists(RulesPath) ? JsonSerializer.Deserialize(File.ReadAllBytes(RulesPath), RunJson.Default.NuzlockeRules) : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
        set
        {
            Directory.CreateDirectory(directory);
            if (value is null)
                File.Delete(RulesPath);
            else
                File.WriteAllBytes(RulesPath, JsonSerializer.SerializeToUtf8Bytes(value, RunJson.Default.NuzlockeRules));
        }
    }

    private IEnumerable<uint> TrainerIds => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory, "run-*.json")
            .Select(f => uint.TryParse(Path.GetFileNameWithoutExtension(f)[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint id) ? id : (uint?)null)
            .OfType<uint>()
        : [];

    private string RulesPath => Path.Combine(directory, "next-rules.json");

    private string PathFor(uint trainerId) => Path.Combine(directory, $"run-{trainerId:X8}.json");
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(NuzlockeRun))]
[JsonSerializable(typeof(NuzlockeRules))]
[JsonSerializable(typeof(RulePreset[]))]
[JsonSerializable(typeof(SaveStateInfo))]
internal sealed partial class RunJson : JsonSerializerContext;
