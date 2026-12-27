using System.Text.Json;
using System.Text.Json.Serialization;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Tracking;

/// <summary>Keeps each run as a JSON file, one per in-game trainer ID.</summary>
public sealed class RunStore(string directory)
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
    public bool HasRuns => Directory.Exists(directory) && Directory.EnumerateFiles(directory, "run-*.json").Any();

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

    private string RulesPath => Path.Combine(directory, "next-rules.json");

    private string PathFor(uint trainerId) => Path.Combine(directory, $"run-{trainerId:X8}.json");
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(NuzlockeRun))]
[JsonSerializable(typeof(NuzlockeRules))]
[JsonSerializable(typeof(SaveStateInfo))]
internal sealed partial class RunJson : JsonSerializerContext;
