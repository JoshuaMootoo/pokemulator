using Pokemulator.Core.Backups;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Tests;

public sealed class RunHistoryTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("pokemulator").FullName;
    private readonly RunHistory _history;

    public RunHistoryTests() => _history = new RunHistory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Starting_the_next_run_keeps_the_last_one_and_its_rules()
    {
        Play(1, "first save", r => (r.HasFailed, r.Whiteouts, r.Rules) = (true, 1, new NuzlockeRules { SetMode = true }));
        File.WriteAllText(In("game.gba"), "rom");

        Assert.Equal(1, _history.StartNext());

        Assert.False(File.Exists(In("battery.sav")));
        Assert.False(Directory.Exists(In("states")));
        Assert.Equal("rom", File.ReadAllText(In("game.gba")));
        Assert.True(_history.OpenStore(null).ChosenRules!.SetMode);
        Assert.Equal("first save", File.ReadAllText(In("past-runs/run-1/battery.sav")));
        Assert.Equal("state", File.ReadAllText(In("past-runs/run-1/states/slot-1/game.state")));
        Assert.Equal(2, _history.OpenStore(null).NextNumber);
        RunEntry only = Assert.Single(_history.Read());
        Assert.Equal((1, false, true), (only.Number, only.IsCurrent, only.HasSave));
    }

    [Fact]
    public void Going_back_to_a_run_puts_the_current_one_away()
    {
        Play(1, "first save");
        _history.StartNext();
        Play(2, "second save");

        _history.GoBackTo(1);
        Assert.Equal("first save", File.ReadAllText(In("battery.sav")));
        Assert.Equal(1, _history.OpenStore(null).Current!.Number);
        Assert.Equal([(2, false, true), (1, true, false)], _history.Read().Select(e => (e.Number, e.IsCurrent, e.HasSave)));

        File.WriteAllText(In("battery.sav"), "first save, played on");
        _history.GoBackTo(2);
        Assert.Equal("second save", File.ReadAllText(In("battery.sav")));
        Assert.Equal("first save, played on", File.ReadAllText(In("past-runs/run-1/battery.sav")));
        Assert.Equal(3, _history.OpenStore(null).NextNumber);
        Assert.Throws<InvalidDataException>(() => _history.GoBackTo(9));
    }

    [Fact]
    public void A_backup_that_cannot_be_made_leaves_the_run_alone()
    {
        Play(1, "first save");
        File.WriteAllText(In("past-runs"), "in the way");
        Assert.ThrowsAny<IOException>(() => _history.StartNext());
        Assert.Equal("first save", File.ReadAllText(In("battery.sav")));
        Assert.NotNull(_history.OpenStore(null).Current);
    }

    [Fact]
    public void Never_writes_over_a_different_run_with_the_same_number()
    {
        Play(1, "first save");
        _history.StartNext();
        Play(2, "from an old backup", r => r.Number = 1);
        Assert.Equal(2, _history.StartNext());
        Assert.Equal("first save", File.ReadAllText(In("past-runs/run-1/battery.sav")));
        Assert.Equal([2, 1], _history.Read().Select(e => e.Number));
    }

    [Fact]
    public void A_game_that_was_not_played_is_not_kept_but_a_save_without_a_pokemon_is()
    {
        Play(1, "first save");
        _history.StartNext();
        File.WriteAllBytes(In("battery.sav"), [255, 255, 255]);
        Assert.Null(_history.StartNext());
        File.WriteAllBytes(In("battery.sav"), [255, 1, 255]);
        _history.GoBackTo(1);
        Assert.Equal([(2, true), (1, false)], _history.Read().Select(e => (e.Number, e.Run is null)));
    }

    [Fact]
    public void Numbers_and_lists_records_from_before_there_were_numbers()
    {
        Play(1, "gone", r => r.Number = 0);
        Play(2, "second save", r => r.Number = 0);
        Assert.Equal(2, _history.StartNext());
        Assert.Equal([(2, true), (1, false)], _history.Read().Select(e => (e.Number, e.HasSave)));
        Assert.Contains("Its save was not kept", RunLog.Read(_history).Rows[1].Detail);
    }

    [Fact]
    public void Tells_which_run_was_the_best()
    {
        Play(1, "", r => r.Badges = 3);
        _history.StartNext();
        Play(2, "", r => (r.Badges, r.Whiteouts, r.HasFailed, r.VisitedAreas) = (3, 1, true, [1, 2]));
        _history.StartNext();
        Play(3, "", r => r.Badges = 1);

        RunLog log = RunLog.Read(_history);
        Assert.Equal("3 runs so far. Your best is run 2, with 3 badges  ·  0 dead  ·  1 whiteout.", log.Summary);
        Assert.Equal([3, 2, 1], log.Rows.Select(r => r.Number));
        Assert.Equal(2, Assert.Single(log.Rows, r => r.IsBest).Number);
        Assert.Equal([false, true, true], log.Rows.Select(r => r.CanReturn));

        _history.StartNext();
        Play(4, "", r => (r.Badges, r.IsCompleted, r.Whiteouts) = (8, true, 5));
        Assert.Equal(4, RunHistory.Best(_history.Read())!.Number);
    }

    [Fact]
    public void Past_runs_are_in_a_games_backup_and_survive_an_older_one()
    {
        const string id = "0123456789ABCDEF";
        Play(1, "first save");
        using MemoryStream early = Write();
        _history.StartNext();
        Play(2, "second save");
        using MemoryStream late = Write();

        Backup.Restore(early, _ => _directory);
        Assert.Equal("first save", File.ReadAllText(In("battery.sav")));
        Assert.True(File.Exists(In("past-runs/run-1/battery.sav")));

        string elsewhere = In("elsewhere");
        Backup.Restore(late, _ => elsewhere);
        Assert.Equal([2, 1], new RunHistory(elsewhere).Read().Select(e => e.Number));

        MemoryStream Write()
        {
            var stream = new MemoryStream();
            Backup.Write(stream, [new GameFolder(id, "Game", _directory)], null);
            stream.Position = 0;
            return stream;
        }
    }

    private string In(string path) => Path.Combine(_directory, path);

    private void Play(uint trainer, string save, Action<NuzlockeRun>? change = null)
    {
        RunStore store = _history.OpenStore(null);
        var run = new NuzlockeRun { Number = store.NextNumber, TrainerId = trainer, PlayerName = "JOSH", StartedAt = DateTimeOffset.UnixEpoch.AddDays(trainer) };
        change?.Invoke(run);
        store.Save(run);
        store.ChosenRules = null;
        File.WriteAllText(In("battery.sav"), save);
        Directory.CreateDirectory(In("states/slot-1"));
        File.WriteAllText(In("states/slot-1/game.state"), "state");
    }
}
