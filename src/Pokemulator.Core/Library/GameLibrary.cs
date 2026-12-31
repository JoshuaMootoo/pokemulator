using System.Security.Cryptography;
using Pokemulator.Core.Backups;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Library;

public sealed record Game(string Name, string Directory)
{
    /// <remarks>Whichever console it is for. Renaming it would lose the games people already have.</remarks>
    public string RomPath => Path.Combine(Directory, "game.gba");
    public string SavePath => Path.Combine(Directory, GameSession.SaveFileName);

    /// <summary>When it was last put down, or added if it has not been played. The app always leaves one of these behind.</summary>
    public DateTime LastPlayed =>
        new[] { RomPath, SavePath, Path.Combine(Directory, GameSession.SuspendFileName) }.Max(File.GetLastWriteTimeUtc);

    /// <summary>Whether it looks like a game with Nuzlocke tracking, and so has rules to choose.</summary>
    public bool IsTracked => GameTitle.Read(RomPath) is not null;

    /// <summary>Null if the file cannot be read.</summary>
    public GameConsole? Console
    {
        get
        {
            try
            {
                return RomHeader.Identify(RomPath);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>This game's records. Only for use while it is not being played.</summary>
    /// <param name="defaults">The rules for a run nobody has picked any for.</param>
    public RunStore OpenRuns(NuzlockeRules defaults) => Runs.OpenStore(defaults);

    /// <summary>All of its runs, with those that were put away. Only change them while it is not being played.</summary>
    public RunHistory Runs => new(Directory);
}

/// <summary>
/// The player's imported games, in the app's own folder. Each is filed under a hash of its contents, so two
/// randomised ROMs with the same file name still get separate saves and runs.
/// </summary>
/// <param name="root">Holds a folder for each game.</param>
/// <param name="temporary">For backups while they are being made or read.</param>
public sealed class GameLibrary(string root, string temporary)
{
    private const int LargestRom = 32 * 1024 * 1024;
    private const int LargestDsRom = 512 * 1024 * 1024;
    private const int LargestSave = 1024 * 1024;

    public IReadOnlyList<Game> Games => FindGames(NamePath);

    /// <summary>Restored games whose ROM has not been added on this device yet.</summary>
    public IReadOnlyList<Game> Waiting => FindGames(WaitingPath);

    /// <summary>Call when the app opens, before reading any game.</summary>
    public void FinishInterruptedRestore()
    {
        if (!Directory.Exists(root))
            return;
        foreach (string directory in Directory.GetDirectories(root))
            Backup.Recover(directory);
    }

    /// <summary>Copies a game in. Adding one that is already here only renames it.</summary>
    public Game Import(Stream rom, string name)
    {
        Directory.CreateDirectory(root);
        string importing = Path.Combine(root, "importing");
        try
        {
            string directory = DirectoryFor(CopyRom(rom, importing));
            var game = new Game(name, directory);
            Directory.CreateDirectory(directory);
            File.Move(importing, game.RomPath, overwrite: true);
            File.WriteAllText(NamePath(directory), game.Name); // Last, as it marks the import complete.
            File.Delete(WaitingPath(directory));
            return game;
        }
        finally
        {
            File.Delete(importing);
        }
    }

    /// <summary>Replaces the battery save, keeping the old one beside it.</summary>
    public void ImportSave(Game game, Stream input)
    {
        byte[] save = ReadAll(input, LargestSave, "That file is too big to be a save.");
        if (save.Length < 512)
            throw new InvalidDataException("That file is too small to be a save.");
        if (File.Exists(game.SavePath))
            File.Copy(game.SavePath, game.SavePath + ".backup", overwrite: true);
        File.WriteAllBytes(game.SavePath, save);
        File.Delete(Path.Combine(game.Directory, GameSession.SuspendFileName)); // It would bring the old save back.
    }

    /// <param name="openOutput">Only called once there is a save to write.</param>
    public void ExportSave(Game game, Func<Stream> openOutput)
    {
        using FileStream input = File.OpenRead(game.SavePath);
        using Stream output = openOutput();
        input.CopyTo(output);
    }

    /// <param name="openOutput">Only called once the whole backup is ready.</param>
    public void BackUp(IEnumerable<Game> games, Dictionary<string, string>? settings, Func<Stream> openOutput)
    {
        // Built privately first, so a failure cannot leave a file that looks like a backup but is not whole.
        using FileStream file = CreateTemporary();
        Backup.Write(file, games.Select(g => new GameFolder(Path.GetFileName(g.Directory), g.Name, g.Directory)), settings);
        file.Position = 0;
        using Stream output = openOutput();
        file.CopyTo(output);
    }

    /// <summary>Copies a backup into the app and reads what it holds. The caller closes the file.</summary>
    public (FileStream File, BackupContents Contents) OpenBackup(Stream input)
    {
        FileStream file = CreateTemporary();
        try
        {
            input.CopyTo(file);
            file.Position = 0;
            return (file, Backup.Read(file));
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public bool HasProgress(BackupGame game) => Backup.HasProgress(DirectoryFor(game.Id));

    public void Restore(FileStream file, BackupContents contents)
    {
        file.Position = 0;
        Backup.Restore(file, DirectoryFor);
        foreach (BackupGame game in contents.Games)
        {
            string directory = DirectoryFor(game.Id);
            if (!File.Exists(NamePath(directory)))
                File.WriteAllText(WaitingPath(directory), game.Name);
        }
    }

    /// <summary>Copies a game in pieces, as DS games can be too big to hold in memory. Returns its ID.</summary>
    private static string CopyRom(Stream input, string path)
    {
        using FileStream output = File.Create(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024];
        int read = input.ReadAtLeast(buffer, RomHeader.Length, throwOnEndOfStream: false);
        if (RomHeader.Identify(buffer.AsSpan(0, read)) is not { } console)
            throw new InvalidDataException("That is not a Game Boy, Game Boy Color, Game Boy Advance or DS game. If it is a .zip, extract the game from it first.");
        int limit = console == GameConsole.Ds ? LargestDsRom : LargestRom;
        for (; read > 0; read = input.Read(buffer))
        {
            hash.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
            if (output.Length > limit)
                throw new InvalidDataException("That file is too big to be a game.");
        }
        return Convert.ToHexString(hash.GetHashAndReset())[..16];
    }

    /// <param name="nameFile">Gives the file that marks a folder as one of these games, and holds its name.</param>
    private IReadOnlyList<Game> FindGames(Func<string, string> nameFile) => Directory.Exists(root)
        ? [.. Directory.GetDirectories(root)
            .Where(d => File.Exists(nameFile(d)))
            .Select(d => new Game(File.ReadAllText(nameFile(d)), d))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)]
        : [];

    private string DirectoryFor(string id) => Path.Combine(root, id);

    private static string NamePath(string directory) => Path.Combine(directory, "name.txt");

    private static string WaitingPath(string directory) => Path.Combine(directory, "waiting.txt");

    private FileStream CreateTemporary()
    {
        Directory.CreateDirectory(temporary);
        return new FileStream(Path.Combine(temporary, $"{Guid.NewGuid():N}.zip"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
    }

    private static byte[] ReadAll(Stream input, int limit, string tooBig)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = input.Read(buffer)) > 0)
        {
            bytes.Write(buffer, 0, read);
            if (bytes.Length > limit)
                throw new InvalidDataException(tooBig);
        }
        return bytes.ToArray();
    }
}
