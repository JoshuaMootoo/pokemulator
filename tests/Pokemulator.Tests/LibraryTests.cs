using System.Text;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Library;
using Pokemulator.Core.Tracking;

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

    [Fact]
    public void Lists_games_in_the_order_the_player_wants()
    {
        GameLibrary library = Open("a");
        Game emerald = library.Import(Rom(1, "BPEE"), "C emerald"), other = library.Import(Rom(2), "A other"),
            ruby = library.Import(Rom(3, "AXVE"), "D ruby"), randomised = library.Import(Rom(4, "BPEE"), "B emerald");
        foreach ((Game game, int day) in new[] { (emerald, 1), (other, 4), (ruby, 3), (randomised, 2) })
            File.SetLastWriteTimeUtc(game.RomPath, new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc));
        File.WriteAllBytes(emerald.SavePath, [1]); // Played just now.

        Assert.True(emerald.IsTracked);
        Assert.False(other.IsTracked);
        Assert.Equal(["A other", "B emerald", "C emerald", "D ruby"], Names(GameOrder.Name));
        Assert.Equal(["C emerald", "A other", "D ruby", "B emerald"], Names(GameOrder.LastPlayed));
        Assert.Equal(["[Ruby]", "D ruby", "[Emerald]", "B emerald", "C emerald", "[Other games]", "A other"], Names(GameOrder.Title));
        Assert.Equal(["[Generation 3]", "D ruby", "B emerald", "C emerald", "[Other games]", "A other"], Names(GameOrder.Generation));

        IEnumerable<string> Names(GameOrder order) => library.Games.Arrange(order)
            .SelectMany(g => (g.Heading is null ? [] : new[] { $"[{g.Heading}]" }).Concat(g.Games.Select(x => x.Name)));
    }

    [Fact]
    public void Rules_can_be_set_without_opening_the_game()
    {
        Game game = Open("a").Import(Rom(1), "Emerald");
        var defaults = new NuzlockeRules { SetMode = true };
        RunStore runs = game.OpenRuns(defaults);
        Assert.Null(runs.Current);
        Assert.Equal(defaults, runs.Defaults);
        runs.SetRules(null, new NuzlockeRules { LevelCap = true });
        Assert.True(game.OpenRuns(defaults).ChosenRules!.LevelCap);

        runs.Save(new NuzlockeRun { TrainerId = 1, PlayerName = "OLD", StartedAt = DateTimeOffset.UnixEpoch });
        runs.Save(new NuzlockeRun { TrainerId = 0xABCD1234, PlayerName = "NEW", StartedAt = DateTimeOffset.UtcNow });
        NuzlockeRun current = runs.Current!;
        Assert.Equal("NEW", current.PlayerName);
        runs.SetRules(current, defaults);
        runs.SetRules(current, defaults); // Changes nothing, so it is not recorded again.
        current = game.OpenRuns(new NuzlockeRules()).Current!;
        Assert.Equal(defaults, current.Rules);
        Assert.Equal(RunEventKind.RulesChanged, Assert.Single(current.Events).Kind);

        current.HasFailed = true;
        runs.Save(current);
        Assert.Null(runs.Current); // What is picked now is for the next run.
    }

    [Fact]
    public void Default_rules_survive_as_text()
    {
        var rules = new NuzlockeRules { LevelCap = true, DupesClause = false };
        Assert.Equal(rules, NuzlockeRules.Parse(rules.ToText()));
        Assert.Equal(new NuzlockeRules(), NuzlockeRules.Parse(null));
        Assert.Equal(new NuzlockeRules(), NuzlockeRules.Parse("nonsense"));
    }

    private GameLibrary Open(string name) => new(Path.Combine(_directory, name, "games"), Path.Combine(_directory, name, "temporary"));

    private static MemoryStream Rom(byte content, string code = "")
    {
        var rom = new byte[4096];
        rom[0xB2] = 0x96; // Marks a Game Boy Advance game.
        rom[^1] = content;
        Encoding.ASCII.GetBytes(code).CopyTo(rom, 0xAC);
        return new MemoryStream(rom);
    }
}
