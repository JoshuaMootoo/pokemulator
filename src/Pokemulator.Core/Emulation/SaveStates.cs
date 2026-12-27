using System.Text.Json;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Emulation;

/// <param name="Run">The Nuzlocke record as it was, or null if tracking had not begun.</param>
public sealed record SaveStateInfo(DateTimeOffset SavedAt, string Summary, NuzlockeRun? Run);

/// <summary>A game's save state slots on disk. Each is a folder, so replacing one is a single rename.</summary>
public sealed class SaveStates(string directory)
{
    public const int Count = 6;

    /// <summary>Holds the game as it was just before the last load.</summary>
    public const int UndoSlot = 0;

    /// <summary>Returns null for an empty slot.</summary>
    public SaveStateInfo? Read(int slot)
    {
        try
        {
            string path = Path.Combine(FolderFor(slot), "info.json");
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllBytes(path), RunJson.Default.SaveStateInfo) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The 240x160 RGBA picture of a used slot.</summary>
    public byte[] ReadPicture(int slot) => File.ReadAllBytes(Path.Combine(FolderFor(slot), "picture.rgba"));

    internal string StatePath(int slot) => Path.Combine(FolderFor(slot), "game.state");

    /// <summary>Writes a slot beside the real one. Call <see cref="Commit"/> to put it in place.</summary>
    internal void Prepare(int slot, SaveStateInfo info, ReadOnlySpan<byte> picture, Func<string, bool> writeState)
    {
        string folder = FolderFor(slot) + ".new";
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        if (!writeState(Path.Combine(folder, "game.state")))
            throw new IOException("The save state could not be written. The phone may be out of space.");
        File.WriteAllBytes(Path.Combine(folder, "picture.rgba"), picture);
        File.WriteAllBytes(Path.Combine(folder, "info.json"), JsonSerializer.SerializeToUtf8Bytes(info, RunJson.Default.SaveStateInfo));
    }

    internal void Commit(int slot)
    {
        string folder = FolderFor(slot);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        Directory.Move(folder + ".new", folder);
    }

    private string FolderFor(int slot) => Path.Combine(directory, slot == UndoSlot ? "undo" : $"slot-{slot}");
}
