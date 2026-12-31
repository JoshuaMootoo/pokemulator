using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Backups;

/// <param name="Id">Identifies the exact ROM, so a backup finds the same game on another device.</param>
public sealed record GameFolder(string Id, string Name, string Directory);

/// <param name="Files">Each file's path within the game's folder, and its SHA-256.</param>
public sealed record BackupGame(string Id, string Name, SortedDictionary<string, string> Files);

/// <param name="Settings">The app's own settings, or null if the backup is only of games.</param>
public sealed record BackupContents(int Version, DateTimeOffset CreatedAt, Dictionary<string, string>? Settings, List<BackupGame> Games);

/// <summary>
/// A zip of games' progress: battery saves, save states and Nuzlocke records. ROMs are never included.
/// </summary>
public static partial class Backup
{
    private const int CurrentVersion = 2; // 2 has past runs, and records that older apps cannot read.
    private const string ContentsFile = "backup.json";
    private const long LargestFile = 64 * 1024 * 1024;

    // Everything the app keeps for a game, other than the ROM.
    private static readonly string[] CurrentItems =
        [GameSession.SaveFileName, GameSession.SaveFileName + ".backup", GameSession.SuspendFileName, "runs", "states"];
    private static readonly string[] ProgressItems = [.. CurrentItems, RunHistory.FolderName];

    private static readonly Lock Gate = new();

    public static bool HasProgress(string directory) => FindProgress(directory).Any();

    public static void Write(Stream output, IEnumerable<GameFolder> games, Dictionary<string, string>? settings)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var contents = new BackupContents(CurrentVersion, DateTimeOffset.UtcNow, settings, []);
        foreach (GameFolder game in games)
        {
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string path in FindProgress(game.Directory))
            {
                byte[] bytes = File.ReadAllBytes(Path.Combine(game.Directory, path));
                AddFile(zip, EntryName(game.Id, path), bytes);
                files[path] = Hash(bytes);
            }
            if (files.Count > 0)
                contents.Games.Add(new BackupGame(game.Id, game.Name, files));
        }
        AddFile(zip, ContentsFile, JsonSerializer.SerializeToUtf8Bytes(contents, BackupJson.Default.BackupContents));
    }

    /// <summary>Reads what a backup holds, without changing anything.</summary>
    /// <exception cref="InvalidDataException">It is not a backup this version can restore.</exception>
    public static BackupContents Read(Stream input)
    {
        using ZipArchive zip = Open(input);
        return ReadContents(zip);
    }

    /// <summary>
    /// Replaces the progress of every game in the backup. All of it is unpacked and checked before anything is replaced.
    /// </summary>
    /// <param name="directoryFor">Gives the folder of the game with an ID, which need not exist yet.</param>
    public static void Restore(Stream input, Func<string, string> directoryFor)
    {
        using ZipArchive zip = Open(input);
        BackupContents contents = ReadContents(zip);
        List<string> directories = [.. contents.Games.Select(g => directoryFor(g.Id))];
        lock (Gate)
        {
            directories.ForEach(Settle);
            try
            {
                foreach ((BackupGame game, string directory) in contents.Games.Zip(directories))
                    Unpack(zip, game, NewFolder(directory));
                foreach ((BackupGame game, string directory) in contents.Games.Zip(directories))
                {
                    // A backup from before there were past runs should not delete those made since.
                    bool hasPastRuns = game.Files.Keys.Any(f => f.StartsWith(RunHistory.FolderName + '/', StringComparison.Ordinal));
                    Swap(directory, hasPastRuns ? ProgressItems : CurrentItems);
                }
            }
            finally
            {
                directories.ForEach(Settle);
            }
        }
    }

    /// <summary>Tidies up a game's folder if the app was closed in the middle of a restore.</summary>
    public static void Recover(string directory)
    {
        lock (Gate)
            Settle(directory);
    }

    /// <summary>Replaces what a game is up to now, but not its past runs. If the app closes midway, all or none of it happens.</summary>
    /// <param name="fill">Puts the new progress in an empty folder.</param>
    internal static void Replace(string directory, Action<string> fill)
    {
        lock (Gate)
        {
            Settle(directory);
            try
            {
                Directory.CreateDirectory(NewFolder(directory));
                fill(NewFolder(directory));
                Swap(directory, CurrentItems);
            }
            finally
            {
                Settle(directory);
            }
        }
    }

    /// <summary>Copies what a game is up to now, without its past runs.</summary>
    internal static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string path in FindProgress(from).Where(p => !p.StartsWith(RunHistory.FolderName + '/', StringComparison.Ordinal)))
        {
            string target = Path.Combine(to, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(from, path), target, overwrite: true);
        }
    }

    private static void Unpack(ZipArchive zip, BackupGame game, string folder)
    {
        foreach ((string path, string hash) in game.Files)
        {
            byte[] bytes = ReadFile(zip, EntryName(game.Id, path));
            if (Hash(bytes) != hash)
                throw Damaged();
            string target = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
        }
    }

    /// <summary>
    /// Puts unpacked progress in place. The folder holding the old progress is renamed once that has all been moved
    /// out, which tells <see cref="Settle"/> how far this got.
    /// </summary>
    /// <param name="items">What is replaced.</param>
    private static void Swap(string directory, string[] items)
    {
        try
        {
            Directory.CreateDirectory(LeavingFolder(directory));
            MoveProgress(directory, LeavingFolder(directory), items);
            Directory.Move(LeavingFolder(directory), LeftFolder(directory));
        }
        finally
        {
            Settle(directory);
        }
    }

    /// <summary>Finishes a swap whose old progress had been moved out, and undoes one that had not got that far.</summary>
    private static void Settle(string directory)
    {
        if (Directory.Exists(LeftFolder(directory)))
            MoveProgress(NewFolder(directory), directory, ProgressItems);
        else
            MoveProgress(LeavingFolder(directory), directory, ProgressItems);
        DeleteFolder(LeftFolder(directory));
        DeleteFolder(LeavingFolder(directory));
        DeleteFolder(NewFolder(directory));
    }

    private static void MoveProgress(string from, string to, string[] items)
    {
        foreach (string item in items)
        {
            string source = Path.Combine(from, item), target = Path.Combine(to, item);
            if (!Path.Exists(source))
                continue;
            DeleteFolder(target);
            if (Directory.Exists(source))
                Directory.Move(source, target);
            else
                File.Move(source, target, overwrite: true);
        }
    }

    private static IEnumerable<string> FindProgress(string directory) => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
            .Where(f => ProgressPath().IsMatch(f))
        : [];

    private static ZipArchive Open(Stream input)
    {
        try
        {
            return new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            throw NotABackup();
        }
    }

    private static BackupContents ReadContents(ZipArchive zip)
    {
        if (zip.GetEntry(ContentsFile) is null)
            throw NotABackup();
        BackupContents? contents;
        try
        {
            contents = JsonSerializer.Deserialize(ReadFile(zip, ContentsFile), BackupJson.Default.BackupContents);
        }
        catch (JsonException)
        {
            throw Damaged();
        }
        if (contents?.Version > CurrentVersion)
            throw new InvalidDataException("That backup was made by a newer version of the app. Update the app, then restore it.");
        // The paths come from outside, so nothing may point anywhere but at a game's own progress.
        if (contents?.Games is null || contents.Games.Any(g => g?.Id is null || g.Name is null || g.Files is null
                || !GameId().IsMatch(g.Id) || g.Files.Any(f => f.Value is null || !ProgressPath().IsMatch(f.Key)))
            || contents.Games.DistinctBy(g => g.Id).Count() != contents.Games.Count)
            throw Damaged();
        return contents;
    }

    private static void AddFile(ZipArchive zip, string name, byte[] bytes)
    {
        using Stream stream = zip.CreateEntry(name).Open();
        stream.Write(bytes);
    }

    private static byte[] ReadFile(ZipArchive zip, string name)
    {
        if (zip.GetEntry(name) is not { Length: <= LargestFile } entry)
            throw Damaged();
        var bytes = new byte[entry.Length];
        using Stream stream = entry.Open();
        try
        {
            stream.ReadExactly(bytes);
        }
        catch (Exception error) when (error is EndOfStreamException or InvalidDataException)
        {
            throw Damaged();
        }
        return bytes;
    }

    private static string EntryName(string id, string path) => $"games/{id}/{path}";

    private static string NewFolder(string directory) => Path.Combine(directory, "restoring");

    private static string LeavingFolder(string directory) => Path.Combine(directory, "replacing");

    private static string LeftFolder(string directory) => Path.Combine(directory, "replaced");

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static InvalidDataException NotABackup() => new("That file is not a Pokemulator backup.");

    private static InvalidDataException Damaged() => new("That backup is damaged, so nothing was restored.");

    [GeneratedRegex(@"\A[0-9A-F]{16}\z")]
    private static partial Regex GameId();

    [GeneratedRegex(@"\A(past-runs/run-[1-9][0-9]{0,5}/)?(battery\.sav(\.backup)?|suspend\.state|runs/(run-[0-9A-F]{8}|next-rules)\.json|states/(undo|slot-[0-9])/(info\.json|picture\.rgba|game\.state))\z")]
    private static partial Regex ProgressPath();
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(BackupContents))]
internal sealed partial class BackupJson : JsonSerializerContext;
