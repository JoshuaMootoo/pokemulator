using Pokemulator.Core.Emulation;
using Pokemulator.Core.Library;

namespace Pokemulator.Tests;

public sealed class LibraryTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("pokemulator").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Files_games_by_content_and_not_by_name()
    {
        GameLibrary library = Open("a");
        Game first = library.Import(Rom(1), "Emerald");
        Game second = library.Import(Rom(2), "Emerald");
        Game renamed = library.Import(Rom(1), "My Emerald");

        Assert.NotEqual(first.Directory, second.Directory);
        Assert.Equal(first.Directory, renamed.Directory);
        Assert.Equal(["Emerald", "My Emerald"], library.Games.Select(g => g.Name));
    }

    [Fact]
    public void Refuses_what_is_not_a_game_and_leaves_nothing_behind()
    {
        GameLibrary library = Open("a");
        Assert.Throws<InvalidDataException>(() => library.Import(new MemoryStream(new byte[4096]), "Zeros"));
        Assert.Throws<InvalidDataException>(() => library.Import(new MemoryStream([1, 2, 3]), "Tiny"));
        Assert.Empty(library.Games);
        Assert.Empty(Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Importing_a_save_keeps_the_old_one_and_drops_the_suspended_game()
    {
        GameLibrary library = Open("a");
        Game game = library.Import(Rom(1), "Emerald");
        File.WriteAllBytes(game.SavePath, [1]);
        string suspended = Path.Combine(game.Directory, GameSession.SuspendFileName);
        File.WriteAllBytes(suspended, [1]);

        Assert.Throws<InvalidDataException>(() => library.ImportSave(game, new MemoryStream(new byte[10])));
        Assert.True(File.Exists(suspended));
        library.ImportSave(game, new MemoryStream(new byte[1024]));
        Assert.Equal(1024, new FileInfo(game.SavePath).Length);
        Assert.Equal([1], File.ReadAllBytes(game.SavePath + ".backup"));
        Assert.False(File.Exists(suspended));
    }

    [Fact]
    public void A_backup_waits_on_another_device_until_its_game_is_added()
    {
        GameLibrary phone = Open("phone"), pc = Open("pc");
        Game game = phone.Import(Rom(1), "Emerald");
        File.WriteAllBytes(game.SavePath, [7]);
        var backup = new MemoryStream();
        phone.BackUp([game], settings: null, () => backup);

        (FileStream file, var contents) = pc.OpenBackup(new MemoryStream(backup.ToArray()));
        using (file)
            pc.Restore(file, contents);
        Assert.Empty(pc.Games);
        Assert.Equal("Emerald", Assert.Single(pc.Waiting).Name);

        Game added = pc.Import(Rom(1), "Emerald");
        Assert.Empty(pc.Waiting);
        Assert.Equal([7], File.ReadAllBytes(added.SavePath));
    }

    private GameLibrary Open(string name) => new(Path.Combine(_directory, name, "games"), Path.Combine(_directory, name, "temporary"));

    private static MemoryStream Rom(byte content)
    {
        var rom = new byte[4096];
        rom[0xB2] = 0x96; // Marks a Game Boy Advance game.
        rom[^1] = content;
        return new MemoryStream(rom);
    }
}
