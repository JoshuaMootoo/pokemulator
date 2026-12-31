using System.IO.Compression;
using Pokemulator.Core.Backups;

namespace Pokemulator.Tests;

public sealed class BackupTests : IDisposable
{
    private const string Emerald = "0123456789ABCDEF", Red = "FEDCBA9876543210";
    private readonly string _root = Directory.CreateTempSubdirectory("pokemulator").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Brings_everything_back_except_the_rom()
    {
        FillGame("old", Emerald, "first");
        FillGame("old", Red, "second");
        using MemoryStream backup = Write("old", new() { ["special"] = "True" }, Emerald, Red);

        BackupContents contents = Backup.Read(backup);
        Backup.Restore(backup, id => Folder("new", id));

        Assert.Equal(["Game 0123456789ABCDEF", "Game FEDCBA9876543210"], contents.Games.Select(g => g.Name));
        Assert.Equal("True", contents.Settings!["special"]);
        Assert.Equal(Files("old", Emerald).Where(f => f.Key != "game.gba" && f.Key != "name.txt"), Files("new", Emerald));
        Assert.Equal("second", File.ReadAllText(Path.Combine(Folder("new", Red), "battery.sav")));
    }

    [Fact]
    public void Replaces_all_of_a_games_progress_but_keeps_its_rom_and_other_games()
    {
        FillGame("a", Emerald, "backed up");
        using MemoryStream backup = Write("a", null, Emerald);
        Dictionary<string, string> before = Files("a", Emerald);

        File.WriteAllText(Path.Combine(Folder("a", Emerald), "battery.sav"), "newer");
        File.WriteAllText(Path.Combine(Folder("a", Emerald), "runs", "run-99999999.json"), "a later run");
        FillGame("a", Red, "untouched");
        Backup.Restore(backup, id => Folder("a", id));

        Assert.Equal(before, Files("a", Emerald));
        Assert.Equal("untouched", File.ReadAllText(Path.Combine(Folder("a", Red), "battery.sav")));
        Assert.Null(Backup.Read(backup).Settings);
    }

    [Fact]
    public void A_damaged_backup_changes_nothing()
    {
        FillGame("a", Emerald, "one");
        FillGame("a", Red, "two");
        using MemoryStream backup = Write("a", null, Emerald, Red);
        Edit(backup, $"games/{Red}/battery.sav", "tampered");
        File.WriteAllText(Path.Combine(Folder("a", Emerald), "battery.sav"), "newer");
        Dictionary<string, string> before = Files("a", Emerald);

        Assert.Throws<InvalidDataException>(() => Backup.Restore(backup, id => Folder("a", id)));

        Assert.Equal(before, Files("a", Emerald));
    }

    [Theory]
    [InlineData("replacing", "old")] // Closed while the old progress was still being moved out: goes back to it.
    [InlineData("replaced", "new")]  // Closed while the new progress was being moved in: finishes.
    public void An_interrupted_restore_is_settled_when_the_app_opens(string stage, string expected)
    {
        FillGame("a", Emerald, "current");
        string folder = Folder("a", Emerald);
        foreach ((string part, string text) in new[] { (stage, "old"), ("restoring", "new") })
        {
            Directory.CreateDirectory(Path.Combine(folder, part));
            File.WriteAllText(Path.Combine(folder, part, "battery.sav"), text);
        }

        Backup.Recover(folder);

        Assert.Equal(expected, File.ReadAllText(Path.Combine(folder, "battery.sav")));
        Assert.Equal(["runs", "states"], Directory.GetDirectories(folder).Select(Path.GetFileName).Order());
        Assert.True(File.Exists(Path.Combine(folder, "game.gba")));
    }

    [Theory]
    [InlineData("""{"Version":1,"CreatedAt":"2026-12-28T00:00:00Z","Games":[{"Id":"../../../etc/pass","Name":"x","Files":{}}]}""")]
    [InlineData("""{"Version":1,"CreatedAt":"2026-12-28T00:00:00Z","Games":[{"Id":"0123456789ABCDEF","Name":"x","Files":{"../game.gba":"00"}}]}""")]
    [InlineData("""{"Version":1,"CreatedAt":"2026-12-28T00:00:00Z","Games":[{"Id":"0123456789ABCDEF","Name":"x","Files":{"game.gba":"00"}}]}""")]
    [InlineData("""{"Version":99,"CreatedAt":"2026-12-28T00:00:00Z","Games":[]}""")]
    [InlineData("{}")]
    [InlineData("nonsense")]
    public void Refuses_contents_it_should_not_trust(string contents)
    {
        using MemoryStream backup = Write("a", null);
        Edit(backup, "backup.json", contents);
        Assert.Throws<InvalidDataException>(() => Backup.Read(backup));
    }

    [Fact]
    public void Refuses_files_that_are_not_backups()
    {
        Assert.Throws<InvalidDataException>(() => Backup.Read(new MemoryStream(new byte[131072])));
        using var otherZip = new MemoryStream();
        using (var zip = new ZipArchive(otherZip, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry("game.gba");
        Assert.Throws<InvalidDataException>(() => Backup.Read(otherZip));
    }

    private string Folder(string phone, string id) => Path.Combine(_root, phone, id);

    private void FillGame(string phone, string id, string save)
    {
        string folder = Folder(phone, id);
        foreach ((string path, string text) in new[]
        {
            ("game.gba", "rom"), ("name.txt", "Game"), ("battery.sav", save), ("battery.sav.backup", "older"), ("suspend.state", "now"),
            ("runs/run-1234ABCD.json", "run"), ("runs/next-rules.json", "rules"),
            ("states/undo/game.state", "u"), ("states/slot-1/game.state", "s"), ("states/slot-1/info.json", "i"), ("states/slot-1/picture.rgba", "p"),
        })
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }

    private MemoryStream Write(string phone, Dictionary<string, string>? settings, params string[] ids)
    {
        var stream = new MemoryStream();
        Backup.Write(stream, ids.Select(id => new GameFolder(id, $"Game {id}", Folder(phone, id))), settings);
        return stream;
    }

    private static void Edit(MemoryStream backup, string name, string text)
    {
        using var zip = new ZipArchive(backup, ZipArchiveMode.Update, leaveOpen: true);
        zip.GetEntry(name)!.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
    }

    private Dictionary<string, string> Files(string phone, string id) =>
        Directory.EnumerateFiles(Folder(phone, id), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .ToDictionary(f => Path.GetRelativePath(Folder(phone, id), f), File.ReadAllText);
}
