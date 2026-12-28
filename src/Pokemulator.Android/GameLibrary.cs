using System.Security.Cryptography;
using Android.Content;
using Android.Database;
using Android.Provider;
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
    private const int LargestSave = 256 * 1024;

    private readonly string _root = Path.Combine(context.FilesDir!.AbsolutePath, "games");

    public IReadOnlyList<Game> Games => Directory.Exists(_root)
        ? [.. Directory.GetDirectories(_root)
            .Where(d => File.Exists(Path.Combine(d, "name.txt")))
            .Select(d => new Game(File.ReadAllText(Path.Combine(d, "name.txt")), d))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)]
        : [];

    public Game Import(Uri uri)
    {
        byte[] rom = ReadAll(uri, LargestRom, "That file is too big to be a Game Boy game.");
        if (!IsAdvanceGame(rom) && !IsGameBoyGame(rom))
            throw new InvalidDataException("That is not a Game Boy, Game Boy Color or Game Boy Advance game. If it is a .zip, extract the game from it first.");

        string directory = Path.Combine(_root, Convert.ToHexString(SHA256.HashData(rom))[..16]);
        var game = new Game(Path.GetFileNameWithoutExtension(DisplayName(uri)), directory);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(game.RomPath, rom);
        File.WriteAllText(Path.Combine(directory, "name.txt"), game.Name); // Last, as it marks the import complete.
        return game;
    }

    /// <summary>Replaces the battery save, keeping the old one beside it.</summary>
    public void ImportSave(Game game, Uri uri)
    {
        byte[] save = ReadAll(uri, LargestSave, "That file is too big to be a Game Boy save.");
        if (save.Length < 512)
            throw new InvalidDataException("That file is too small to be a Game Boy save.");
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

    private static bool IsAdvanceGame(byte[] rom) => rom.Length >= 0xC0 && rom[0xB2] == 0x96;

    /// <summary>Does the sum that the console itself does before it will start a game.</summary>
    private static bool IsGameBoyGame(byte[] rom)
    {
        const int smallest = 0x8000, title = 0x134, checksum = 0x14D;
        return rom.Length >= smallest && rom[title..checksum].Aggregate((byte)0, (sum, value) => (byte)(sum - value - 1)) == rom[checksum];
    }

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
