using System.Security.Cryptography;
using Android.Content;
using Android.Database;
using Android.Provider;
using Pokemulator.Core.Backups;
using Pokemulator.Core.Emulation;
using Uri = Android.Net.Uri;

namespace Pokemulator.Android;

internal sealed record Game(string Name, string Directory)
{
    /// <remarks>Whichever console it is for. Renaming it would lose the games people already have.</remarks>
    public string RomPath => Path.Combine(Directory, "game.gba");
    public string SavePath => Path.Combine(Directory, GameSession.SaveFileName);
}

/// <summary>
/// The player's imported games, in the app's private storage. Each is filed under a hash of its contents, so two
/// randomised ROMs with the same file name still get separate saves and runs.
/// </summary>
internal sealed class GameLibrary(Context context)
{
    private const int LargestRom = 32 * 1024 * 1024;
    private const int LargestDsRom = 512 * 1024 * 1024;
    private const int LargestSave = 1024 * 1024;

    private readonly string _root = Path.Combine(context.FilesDir!.AbsolutePath, "games");

    public IReadOnlyList<Game> Games => Directory.Exists(_root)
        ? [.. Directory.GetDirectories(_root)
            .Where(d => File.Exists(Path.Combine(d, "name.txt")))
            .Select(d => new Game(File.ReadAllText(Path.Combine(d, "name.txt")), d))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)]
        : [];

    /// <summary>Restored games whose ROM has not been added on this phone yet.</summary>
    public IReadOnlyList<Game> Waiting => Directory.Exists(_root)
        ? [.. Directory.GetDirectories(_root)
            .Where(d => File.Exists(WaitingPath(d)))
            .Select(d => new Game(File.ReadAllText(WaitingPath(d)), d))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)]
        : [];

    /// <summary>Call when the app opens, before reading any game.</summary>
    public void FinishInterruptedRestore()
    {
        if (!Directory.Exists(_root))
            return;
        foreach (string directory in Directory.GetDirectories(_root))
            Backup.Recover(directory);
    }

    public Game Import(Uri uri)
    {
        Directory.CreateDirectory(_root);
        string temporary = Path.Combine(_root, "importing");
        try
        {
            string id = CopyRom(uri, temporary);
            string directory = DirectoryFor(id);
            var game = new Game(Path.GetFileNameWithoutExtension(DisplayName(uri)), directory);
            Directory.CreateDirectory(directory);
            File.Move(temporary, game.RomPath, overwrite: true);
            File.WriteAllText(Path.Combine(directory, "name.txt"), game.Name); // Last, as it marks the import complete.
            File.Delete(WaitingPath(directory));
            return game;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Copies a game in pieces, as DS games can be too big to hold in memory. Returns its ID.</summary>
    private string CopyRom(Uri uri, string path)
    {
        using Stream input = context.ContentResolver!.OpenInputStream(uri) ?? throw new IOException("Could not open that file.");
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

    /// <summary>Replaces the battery save, keeping the old one beside it.</summary>
    public void ImportSave(Game game, Uri uri)
    {
        byte[] save = ReadAll(uri, LargestSave, "That file is too big to be a save.");
        if (save.Length < 512)
            throw new InvalidDataException("That file is too small to be a save.");
        if (File.Exists(game.SavePath))
            File.Copy(game.SavePath, game.SavePath + ".backup", overwrite: true);
        File.WriteAllBytes(game.SavePath, save);
        File.Delete(Path.Combine(game.Directory, GameSession.SuspendFileName)); // It would bring the old save back.
    }

    public void ExportSave(Game game, Uri uri)
    {
        using Stream output = context.ContentResolver!.OpenOutputStream(uri, "wt")
            ?? throw new IOException("Could not write to that location.");
        using FileStream input = File.OpenRead(game.SavePath);
        input.CopyTo(output);
    }

    public void BackUp(IEnumerable<Game> games, Dictionary<string, string>? settings, Uri uri)
    {
        // Built privately first, so a failure cannot leave a file that looks like a backup but is not whole.
        using FileStream file = CreateTemporary();
        Backup.Write(file, games.Select(g => new GameFolder(Path.GetFileName(g.Directory), g.Name, g.Directory)), settings);
        file.Position = 0;
        using Stream output = context.ContentResolver!.OpenOutputStream(uri, "wt")
            ?? throw new IOException("Could not write to that location.");
        file.CopyTo(output);
    }

    /// <summary>Copies a backup into the app and reads what it holds. The caller closes the file.</summary>
    public (FileStream File, BackupContents Contents) OpenBackup(Uri uri)
    {
        FileStream file = CreateTemporary();
        try
        {
            using (Stream input = context.ContentResolver!.OpenInputStream(uri) ?? throw new IOException("Could not open that file."))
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
            if (!File.Exists(Path.Combine(directory, "name.txt")))
                File.WriteAllText(WaitingPath(directory), game.Name);
        }
    }

    private string DirectoryFor(string id) => Path.Combine(_root, id);

    private static string WaitingPath(string directory) => Path.Combine(directory, "waiting.txt");

    private FileStream CreateTemporary() => new(Path.Combine(context.CacheDir!.AbsolutePath, $"{Guid.NewGuid():N}.zip"),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);

    private byte[] ReadAll(Uri uri, int limit, string tooBig)
    {
        using Stream input = context.ContentResolver!.OpenInputStream(uri) ?? throw new IOException("Could not open that file.");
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

    private string DisplayName(Uri uri)
    {
        using ICursor? cursor = context.ContentResolver!.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
        return cursor is not null && cursor.MoveToFirst() && cursor.GetString(0) is { } name ? name : "Game";
    }
}
