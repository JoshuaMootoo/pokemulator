using System.Runtime.InteropServices;
using Pokemulator.Core.Backups;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;
using static Pokemulator.Tests.FakeRom;

namespace Pokemulator.Tests;

/// <summary>Runs the fake Emerald on the real mGBA core, so memory addresses are exercised end to end.</summary>
public sealed class GameSessionTests : IDisposable
{
    private const uint Player = 0x1234ABCD;
    private readonly string _directory = Directory.CreateTempSubdirectory("pokemulator").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tracks_a_playthrough_on_the_real_core(bool randomised)
    {
        RequireCore();
        FakeRom rom = DemoGame.Create(randomised);

        using var session = new GameSession(rom.Save(_directory), _directory, new NoAudio());
        RunFrames(session, 1100);

        NuzlockeRun run = session.Tracker!.Run!;
        Assert.Equal("JOSH", run.PlayerName);
        Assert.Equal(1, run.Badges);
        Assert.Equal(
            [(Route101, EncounterStatus.Caught), (Route102, EncounterStatus.Missed)],
            run.Encounters.Select(e => (e.Area, e.Status)));
        Assert.Equal(["Biter", "Boxed", "Muddy"], run.Pokemon.Select(p => p.Nickname).Order(StringComparer.Ordinal));
        TrackedPokemon dead = Assert.Single(run.Pokemon, p => p.IsDead);
        Assert.Equal(("Biter", Route102, Zigzagoon), (dead.Nickname, dead.DeathArea, dead.KilledBySpecies));
        Assert.True(File.Exists(Path.Combine(_directory, "runs", "run-1234ABCD.json")));
    }

    [SkippableTheory]
    [InlineData("BPEE")]
    [InlineData("AXVE")]
    public void The_catching_lesson_leaves_the_party_and_record_alone(string code)
    {
        RequireCore();
        byte[] own = PokemonBytes.Make(1000, Player, Mudkip, "Muddy"), lent = PokemonBytes.Make(1001, Player, Zigzagoon, "ZIGZAGOON", level: 7);
        string rom = new FakeRom(layout: GameLayouts.All.First(l => l.Code == code))
            .SetParty(10, 0, own)
            .LoadSave(10, Player, "JOSH")
            .Walk(10, Petalburg)
            .GivePokeBalls(10)
            .StartLesson(200, own, lent)
            .StartBattle(400, BattleTypes.WallyTutorial, PokemonBytes.Make(2001, 5, Poochyena, "POOCHYENA"))
            .EndBattle(500, BattleOutcome.Caught)
            .EndLesson(600, own)
            .Save(_directory);

        using var session = new GameSession(rom, _directory, new NoAudio());
        foreach (int frames in new[] { 190, 160, 100, 100, 400 }) // Before it, on the way, in the battle, after that, and once it is over.
        {
            RunFrames(session, frames);
            Assert.Equal("Muddy", Assert.Single(session.Latest!.Party).Nickname);
        }
        Assert.Equal("Muddy", Assert.Single(session.Tracker!.Run!.Pokemon).Nickname);
        Assert.Empty(session.Tracker.Run.Encounters);
        Assert.Single(session.Tracker.Run.Events, e => e.Kind is RunEventKind.Received or RunEventKind.Encounter); // The starter.
    }

    [SkippableFact]
    public void After_a_whiteout_the_game_starts_again_and_the_run_can_be_gone_back_to()
    {
        RequireCore();
        string rom = DemoGame.CreateWhiteout().Save(_directory);
        var history = new RunHistory(_directory);
        using (var session = new GameSession(rom, _directory, new NoAudio()))
        {
            RunFrames(session, 1300);
            Assert.Equal((1, 1, true), (session.Tracker!.Run!.Number, session.Tracker.Run.Whiteouts, session.Tracker.Run.HasFailed));
            session.SaveState(1);
        }
        Assert.Equal(1, history.StartNext());

        using (var session = new GameSession(rom, _directory, new NoAudio()))
        {
            RunFrames(session, 40);
            Assert.Null(session.Tracker!.Run); // Back at the very start.
            Assert.False(session.Tracker.NeedsRules);
            Assert.Null(session.States.Read(1));
            RunFrames(session, 600);
            Assert.Equal((2, 0), (session.Tracker.Run!.Number, session.Tracker.Run.Whiteouts));
        }

        history.GoBackTo(1);
        using (var session = new GameSession(rom, _directory, new NoAudio()))
        {
            RunFrames(session, 10);
            Assert.Equal((1, 1), (session.Tracker!.Run!.Number, session.Tracker.Run.Badges));
            Assert.NotNull(session.States.Read(1));
        }
        Assert.Equal([2, 1], history.Read().Select(r => r.Number));
    }

    [SkippableTheory]
    [InlineData(0)]
    [InlineData(1)]
    public void Keeps_tracking_a_game_that_uses_the_party_on_every_second_frame(int busyFrame)
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(randomised: false).Save(_directory), _directory, new NoAudio(), (emulator, path) =>
        {
            (IGameReader reader, IRuleEnforcer enforcer) = GameSession.Recognise(emulator, path)!.Value;
            var busy = new BusyGame(reader, enforcer, busyFrame);
            return (busy, busy);
        });
        RunFrames(session, 1100);

        NuzlockeRun run = session.Tracker!.Run!;
        Assert.Equal(1, run.Badges);
        Assert.Equal(["Biter", "Boxed", "Muddy"], run.Pokemon.Select(p => p.Nickname).Order(StringComparer.Ordinal));
        string[] keys = [.. session.Latest!.Party.Select(p => p.Key)];
        Assert.NotNull(session.ReadSheet(keys[0])); // The game is paused, so these need it to have stopped at a good moment.
        Assert.True(session.TryRename(keys[0], "Al"));
        Assert.True(session.TrySwapParty(keys[0], keys[1]));
    }

    [SkippableTheory]
    [InlineData(1, true)]
    [InlineData(99, false)]
    public void Goes_back_if_a_change_turns_out_to_ruin_a_pokemon(int times, bool succeeds)
    {
        RequireCore();
        BusyGame game = null!;
        using var session = new GameSession(DemoGame.Create(randomised: false).Save(_directory), _directory, new NoAudio(), (emulator, path) =>
        {
            (IGameReader reader, IRuleEnforcer enforcer) = GameSession.Recognise(emulator, path)!.Value;
            return (game = new BusyGame(reader, enforcer, busyFrame: -1), game);
        });
        RunFrames(session, 1100);
        string[] keys = [.. session.Latest!.Party.Select(p => p.Key)];

        game.SwapsToRuin = times;
        Assert.Equal(succeeds, session.TrySwapParty(keys[0], keys[1]));
        string[] expected = succeeds ? [keys[1], keys[0], .. keys[2..]] : keys;
        Assert.Equal(expected, session.Latest!.Party.Select(p => p.Key));
        Assert.Equal(expected, game.Read()!.Party.Select(p => p.Key));
    }

    [SkippableFact]
    public void Describes_a_playthrough()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(randomised: false).Save(_directory), _directory, new NoAudio());
        Assert.Equal("Waiting for your first Pokemon", Read(TrackerTab.Pokemon).Summary.Text);
        RunFrames(session, 1100);

        Assert.Equal("Run 1  ·  JOSH  ·  1 badge  ·  1 dead", Read(TrackerTab.Pokemon).Summary.Text);
        ReportRow dead = Read(TrackerTab.Pokemon).Rows[^1];
        Assert.Equal((new ReportLine("Biter (Poochyena), level 3", Tone.Bad), "Died at Route 102 against Zigzagoon"), (dead.Title, dead.Detail));
        ReportRow here = Read(TrackerTab.Encounters).Rows[0];
        Assert.Equal(("Route 102", Tone.Warning, "Missed: Wurmple, level 5", true, true),
            (here.Title.Text, here.Title.Tone, here.Detail, here.HasEncounter, here.IsHere));
        Assert.Equal("Earned badge 1 of 8.", Read(TrackerTab.History).Rows[0].Title.Text);
        Assert.Equal(["Muddy", "Biter"], PartyMember.ReadAll(session).Select(p => p.Name));
        Assert.Equal(new ReportLine("Missed Wurmple", Tone.Warning), RunStatus.Read(session).Encounter);

        TrackerReport Read(TrackerTab tab) => TrackerReport.Read(session, tab, EncounterList.All, showSpecial: true, hideGifts: false);
    }

    [SkippableFact]
    public void Draws_plays_sound_and_reads_the_buttons()
    {
        RequireCore();
        using var emulator = new Emulator(new FakeRom().Save(_directory), Path.Combine(_directory, "a.sav"));
        var samples = new short[8192];
        int total = 0;
        bool heard = false;
        for (int i = 0; i < 320; i++)
        {
            emulator.RunFrame(GameKeys.Start);
            int count = emulator.ReadAudio(samples);
            total += count / 2;
            heard |= samples.AsSpan(0, count).ContainsAnyExcept((short)0);
        }

        var pixels = new int[emulator.Width * emulator.Height];
        Marshal.Copy(emulator.VideoBuffer, pixels, 0, pixels.Length);
        Assert.All(pixels, p => Assert.Equal(0xFF, (byte)(p >> 24)));
        int Pixel(int button) => pixels[80 * emulator.Width + button * 24 + 12] & 0xFFFFFF;
        Assert.True(Pixel(3) >= 0xF8F8F8); // Start is held and lights up,
        Assert.True(Pixel(0) < 0xF8F8F8); // A is not.

        Assert.True(heard);
        Assert.InRange(total / (320 / 59.7275), 32000, 33500);
    }

    [SkippableFact]
    public void Battery_saves_persist_and_a_suspend_state_is_used_once()
    {
        RequireCore();
        string rom = DemoGame.Create(false).Save(_directory);
        string save = Path.Combine(_directory, GameSession.SaveFileName);
        string suspend = Path.Combine(_directory, "suspend.state");

        using (var session = new GameSession(rom, _directory, new NoAudio()) { Keys = GameKeys.A })
        {
            RunFrames(session, 300);
            session.Pause();
            Assert.True(File.Exists(suspend));
        }
        Assert.Equal(128 * 1024, new FileInfo(save).Length / 1024 * 1024);
        Assert.Equal(0x42, File.ReadAllBytes(save)[0]);

        // The game continues from where it was: the save is already loaded, long before the script would load it.
        using (var session = new GameSession(rom, _directory, new NoAudio()))
        {
            Assert.False(File.Exists(suspend));
            RunFrames(session, 8);
            Assert.Equal(Player, session.Latest!.TrainerId);
        }
        Assert.Equal(0x42, File.ReadAllBytes(save)[0]);
    }

    [SkippableFact]
    public void A_backup_carries_on_from_the_same_moment_on_another_phone()
    {
        RequireCore();
        FakeRom game = DemoGame.Create(false);
        string oldPhone = Path.Combine(_directory, "old"), newPhone = Path.Combine(_directory, "new");
        Directory.CreateDirectory(newPhone);
        using (var session = new GameSession(game.Save(Directory.CreateDirectory(oldPhone).FullName), oldPhone, new NoAudio()))
        {
            RunFrames(session, 420); // Biter has been caught.
            session.SaveState(3);
            RunFrames(session, 540); // Biter has died and the badge is won.
            session.Pause();
        }

        using var backup = new MemoryStream();
        Backup.Write(backup, [new GameFolder("0123456789ABCDEF", "Emerald", oldPhone)], settings: null);
        Backup.Restore(backup, _ => newPhone);

        using var restored = new GameSession(game.Save(newPhone), newPhone, new NoAudio());
        RunFrames(restored, 8);
        NuzlockeRun run = restored.Tracker!.Run!;
        Assert.Equal((Player, 1, 1), (restored.Latest!.TrainerId, run.DeathCount, run.Badges));
        Assert.True(restored.LoadState(3));
        Assert.Equal(0, restored.Tracker.Run!.DeathCount);
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Save_states_go_back_and_can_be_undone(bool rewind)
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 420); // Biter has been caught.
        session.SaveState(3);
        RunFrames(session, 540); // Biter has died and the badge is won.
        NuzlockeTracker tracker = session.Tracker!;
        tracker.SetRules(new NuzlockeRules { RewindWithStates = rewind });
        Assert.Equal((1, 1), (tracker.Run!.DeathCount, tracker.Run.Badges));

        Assert.True(session.LoadState(3));
        Assert.Equal(["Muddy", "Biter"], session.Latest!.Party.Select(p => p.Nickname));
        Assert.All(session.Latest.Party, p => Assert.True(p.Hp > 0));
        Assert.Equal(rewind ? 0 : 1, tracker.Run.DeathCount);
        Assert.Equal(rewind, tracker.Run.Rules.RewindWithStates);
        Assert.Contains(Route102, tracker.Run.VisitedAreas);
        Assert.StartsWith("Route 102", session.States.Read(3)!.Summary);
        Assert.Equal(session.Width * session.Height * 4, session.States.ReadPicture(3).Length);

        Assert.True(session.LoadState(SaveStates.UndoSlot));
        Assert.Equal(0, session.Latest.Party[1].Hp);
        Assert.Equal((1, 1), (tracker.Run.DeathCount, tracker.Run.Badges));
        Assert.False(session.LoadState(5)); // Empty
    }

    [SkippableFact]
    public void Closing_the_app_after_loading_a_state_does_not_bring_the_old_moment_back()
    {
        RequireCore();
        string rom = DemoGame.Create(false).Save(_directory);
        using (var session = new GameSession(rom, _directory, new NoAudio()))
        {
            RunFrames(session, 420);
            session.SaveState(1);
            RunFrames(session, 540);
            session.LoadState(1);
        }
        using (var session = new GameSession(rom, _directory, new NoAudio()))
        {
            RunFrames(session, 8);
            Assert.True(session.Latest!.Party[1].Hp > 0);
            Assert.Equal(0, session.Tracker!.Run!.DeathCount);
        }
    }

    [SkippableFact]
    public void Swaps_the_party_only_while_walking()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 420);
        string[] keys = [.. session.Latest!.Party.Select(p => p.Key)];
        Assert.True(session.TrySwapParty(keys[0], keys[1]));
        Assert.Equal(["Biter", "Muddy"], session.Latest!.Party.Select(p => p.Nickname));

        RunFrames(session, 60); // Now in a battle.
        Assert.True(session.Latest!.InBattle);
        Assert.False(session.TrySwapParty(keys[0], keys[1]));
    }

    [SkippableFact]
    public void Moves_pokemon_to_and_from_the_pc_only_while_walking()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 420);
        string muddy = session.Latest!.Party[0].Key, biter = session.Latest.Party[1].Key, boxed = session.ReadStorage()[0].Slots[0]!.Key;

        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(muddy, null, Box: 3)));
        Assert.Equal(["Biter"], Party());
        Assert.Equal("Muddy", session.ReadStorage()[3].Slots[0]!.Nickname);
        Assert.Equal(BoxMoveResult.NobodyLeft, session.TryMove(new BoxMove(biter, null)));
        Assert.Equal(BoxMoveResult.Gone, session.TryMove(new BoxMove(null, biter)));

        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(biter, boxed)));
        Assert.Equal(["Boxed"], Party());
        Assert.Equal("Biter", session.ReadStorage()[0].Slots[0]!.Nickname);

        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(null, biter)));
        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(null, muddy)));
        Assert.Equal(["Boxed", "Biter", "Muddy"], Party());
        Assert.All(session.ReadStorage(), box => Assert.All(box.Slots, Assert.Null));
        Assert.Equal(3, session.Tracker!.Run!.Pokemon.Count);

        RunFrames(session, 60); // Now in a battle.
        Assert.True(session.Latest!.InBattle);
        Assert.Equal(BoxMoveResult.Busy, session.TryMove(new BoxMove(muddy, null)));

        IEnumerable<string> Party() => session.Latest!.Party.Select(p => p.Nickname);
    }

    [SkippableFact]
    public void Moves_pokemon_straight_from_the_party_to_a_box_and_back()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 420);
        string muddy = session.Latest!.Party[0].Key, biter = session.Latest.Party[1].Key;
        var screen = new BoxScreen(session);
        string boxed = screen.Boxed.Single().Key;
        Assert.Null(screen.ChoiceToBox(boxed)); // It is there already.

        Assert.Null(screen.Do(screen.ChoiceToBox(muddy)!));
        Assert.Equal(["Biter"], screen.Party.Select(p => p.Name));
        Assert.Equal(["Boxed", "Muddy"], screen.Boxed.Select(p => p.Name));
        Assert.NotNull(screen.Do(screen.ChoiceToBox(biter)!)); // Nobody would be left.
        Assert.Equal(["Biter"], screen.Party.Select(p => p.Name));

        screen.Turn(1);
        Assert.Empty(screen.Boxed);
        screen.ShowFirstWithPokemon();
        Assert.Null(screen.Do(BoxScreen.ChoiceToParty(screen.Boxed.Single(p => p.Key == muddy))));
        Assert.Equal(["Biter", "Muddy"], screen.Party.Select(p => p.Name));
    }

    [SkippableFact]
    public void Does_not_heal_through_the_pc()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).SetHp(1000, 0, 7).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 420);
        string muddy = session.Latest!.Party[0].Key, biter = session.Latest.Party[1].Key;
        RunFrames(session, 680);
        Assert.Equal(7, session.Latest!.Party[0].Hp);
        session.Tracker!.SetDead(biter, false);
        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(biter, null)));
        Assert.Equal(BoxMoveResult.NobodyLeft, session.TryMove(new BoxMove(muddy, biter)));
        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(muddy, session.ReadStorage()[0].Slots[0]!.Key)));
        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(null, muddy)));
        Assert.Equal(7, session.Latest!.Party.Single(p => p.Key == muddy).Hp);
    }

    [SkippableFact]
    public void Does_not_leave_only_dead_pokemon_in_the_party()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 1100);
        string muddy = session.Latest!.Party[0].Key, dead = session.Latest.Party[1].Key;
        Assert.Equal(BoxMoveResult.NobodyLeft, session.TryMove(new BoxMove(muddy, null)));
        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(dead, null)));
        Assert.Equal(BoxMoveResult.NobodyLeft, session.TryMove(new BoxMove(muddy, dead)));

        Assert.Equal(BoxMoveResult.Done, session.TryMove(new BoxMove(null, dead)));
        RunFrames(session, 10);
        Assert.Equal(0, session.Latest!.Party[1].Hp); // Leaving the PC heals, but not the dead.
    }

    [SkippableFact]
    public void Renames_in_the_party_and_the_pc_only_while_walking()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 420);
        NuzlockeRun run = session.Tracker!.Run!;
        string party = run.Pokemon.Single(p => p.Nickname == "Muddy").Key, boxed = run.Pokemon.Single(p => p.Nickname == "Boxed").Key;

        Assert.True(session.TryRename(party, "Mr. O'Dig2"));
        Assert.True(session.TryRename(boxed, "Al"));
        Assert.Equal("Mr. O’Dig2", session.Latest!.Party[0].Nickname);
        Assert.Equal("Al", session.ReadSheet(boxed)!.Pokemon.Nickname);
        Assert.Equal(["Mr. O’Dig2", "Al"], new[] { party, boxed }.Select(k => run.Find(k)!.Nickname));

        Assert.True(session.TryRename(party, ""));
        Assert.Equal(session.ReadSheet(party)!.Species, session.Latest!.Party[0].Nickname, ignoreCase: true);

        Assert.False(session.TryRename(party, "Eleven chars"));
        Assert.False(session.TryRename(party, "日本"));
        Assert.False(session.TryRename("missing", "Bob"));

        RunFrames(session, 60); // Now in a battle.
        Assert.False(session.TryRename(party, "Bob"));
    }

    [SkippableFact]
    public void Finds_details_in_the_party_and_the_pc()
    {
        RequireCore();
        using var session = new GameSession(DemoGame.Create(false).Save(_directory), _directory, new NoAudio());
        RunFrames(session, 420);
        NuzlockeRun run = session.Tracker!.Run!;
        Assert.True(session.ReadSheet(run.Pokemon.Single(p => p.Nickname == "Muddy").Key)!.InParty);
        Assert.False(session.ReadSheet(run.Pokemon.Single(p => p.Nickname == "Boxed").Key)!.InParty);
        Assert.Null(session.ReadSheet("missing"));
    }

    [SkippableFact]
    public void Lists_encounters_from_the_rom()
    {
        RequireCore();
        var rom = new FakeRom();
        // Two maps in one area, as with the floors of a cave.
        rom.SetWalkingEncounters(0, 0, Route102, [(Wurmple, 3, 4), (Poochyena, 2, 2), (Wurmple, 5, 5)]);
        rom.SetWalkingEncounters(1, 1, Route102, [(Poochyena, 6, 7)]);
        rom.SetStarter(1, Pikachu);
        using var session = new GameSession(rom.Save(_directory), _directory, new NoAudio());

        IReadOnlyList<AreaEncounters> areas = session.Data!.Encounters;
        Assert.Equal([Route101, Route102], areas.Select(a => a.Area));
        Assert.Equal((SpecialKind.Starter, Pikachu, 5), (areas[0].Special[0].Kind, areas[0].Special[0].Species, areas[0].Special[0].Level));
        Assert.Equal(
            [new WildPokemon(EncounterMethod.Walking, Wurmple, 3, 5, 30), new WildPokemon(EncounterMethod.Walking, Poochyena, 2, 7, 20)],
            areas[1].Wild);
    }

    [SkippableFact]
    public void Level_cap_follows_the_badges_and_changes_the_running_game()
    {
        RequireCore();
        FakeRom rom = DemoGame.Create(false);
        rom.SetBoss(265, "ROXANNE", 12, 15);
        rom.SetBoss(266, "BRAWLY", 19, 16);
        rom.SetCode(0x0804A5BE, 0x64, 0x28, 0x12, 0xD1);
        rom.SetCode(0x0804A88E, 0x64, 0x28, 0x4B, 0xD0);
        rom.SetCode(0x0806C17C, 0x64, 0x28, 0x24, 0xD0);
        using var emulator = new Emulator(rom.Save(_directory), Path.Combine(_directory, "a.sav"));
        GameReader reader = GameReader.TryCreate(emulator)!;
        var tracker = new NuzlockeTracker(reader.Data, new RunStore(Path.Combine(_directory, "runs")));
        tracker.SetRules(new NuzlockeRules { LevelCap = true });
        var enforcer = new RuleEnforcer(emulator, reader);

        Boss? early = null, late = null;
        for (int frame = 0; frame < 950; frame++)
        {
            emulator.RunFrame(GameKeys.None);
            if (reader.Read() is not { } game)
                continue;
            tracker.Update(game, reader.ReadBoxes);
            enforcer.Apply(tracker.RestrictionsFor(game), game);
            if (frame == 800)
            {
                early = tracker.CurrentCap(game);
                Assert.Equal(0xDB12280Fu, emulator.ReadU32(0x0804A5BE));
                Assert.Equal(0xDA4B280Fu, emulator.ReadU32(0x0804A88E));
                Assert.Equal(0xDA24280Fu, emulator.ReadU32(0x0806C17C));
            }
            late = tracker.CurrentCap(game);
        }
        Assert.Equal(new Boss("Roxanne", 15), early);
        Assert.Equal(new Boss("Brawly", 19), late);
        enforcer.Apply(new Restrictions(), Moments.InBattle);
        Assert.Equal(0xD1122864u, emulator.ReadU32(0x0804A5BE));
    }

    [SkippableFact]
    public void Rejects_files_that_are_not_gba_games()
    {
        RequireCore();
        string path = Path.Combine(_directory, "notes.gba");
        File.WriteAllText(path, new string('x', 1000));
        Assert.Throws<InvalidDataException>(() => new GameSession(path, _directory, new NoAudio()));
    }

    [SkippableTheory]
    [InlineData(GameSpeed.Half, 2)]
    [InlineData(GameSpeed.Normal, 1)]
    [InlineData(GameSpeed.Double, 0.5)]
    [InlineData(GameSpeed.Triple, 1 / 3.0)]
    [InlineData(GameSpeed.Quadruple, 0.25)]
    public void Sound_lasts_as_long_as_the_speed_needs(GameSpeed speed, double secondsPerSecond)
    {
        RequireCore();
        // Sound is what paces the game, so how much there is of it for each frame is how fast the game runs.
        const int pictures = 120;
        const double samplesPerFrame = 2 * Emulator.SampleRate / 59.7275;
        var sound = new CountedAudio();
        using var session = new GameSession(new FakeRom().Save(_directory), _directory, sound) { Speed = speed };
        RunFrames(session, pictures);
        session.Pause();
        int framesPerPicture = speed is GameSpeed.Half or GameSpeed.Normal ? 1 : (int)Math.Round(1 / secondsPerSecond);

        Assert.InRange(sound.Samples / (samplesPerFrame * sound.Writes * framesPerPicture), secondsPerSecond * 0.97, secondsPerSecond * 1.03);
    }

    [SkippableFact]
    public void Speed_button_goes_back_to_the_speed_picked_last()
    {
        RequireCore();
        using var session = new GameSession(new FakeRom().Save(_directory), _directory, new NoAudio());

        session.ToggleSpeed();
        Assert.Equal(GameSpeed.Quadruple, session.Speed);
        session.Speed = GameSpeed.Double;
        session.ToggleSpeed();
        Assert.Equal(GameSpeed.Normal, session.Speed);
        session.ToggleSpeed();
        Assert.Equal(GameSpeed.Double, session.Speed);
    }

    private sealed class CountedAudio : IAudioSink
    {
        public int Writes { get; private set; }
        public long Samples { get; private set; }

        public void Write(ReadOnlySpan<short> stereoSamples)
        {
            Writes++;
            Samples += stereoSamples.Length;
        }
    }

    internal static void RunFrames(GameSession session, int count)
    {
        using var done = new ManualResetEventSlim();
        Exception? error = null;
        int frames = 0;
        void OnFrame(nint _)
        {
            if (Interlocked.Increment(ref frames) >= count)
                done.Set();
        }
        session.FrameReady += OnFrame;
        session.Crashed += e => { error = e; done.Set(); };
        if (session.Latest is null)
            session.Start();
        else
            session.Resume();
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "The game stopped producing frames.");
        session.Pause();
        session.FrameReady -= OnFrame;
        Assert.Null(error);
    }

    private static void RequireCore() => Skip.IfNot(
        NativeLibrary.TryLoad("nuzcore", typeof(Emulator).Assembly, null, out _),
        "libnuzcore has not been built for this computer. See the README.");

    /// <summary>Cannot be read on every second frame, like HeartGold with an egg in the party.</summary>
    private sealed class BusyGame(IGameReader reader, IRuleEnforcer enforcer, int busyFrame) : IGameReader, IRuleEnforcer
    {
        private int _frames;
        private bool _ruined;

        /// <summary>How many of the next swaps the game comes across at the worst moment.</summary>
        public int SwapsToRuin { get; set; }

        private bool IsBusy => _frames % 2 == busyFrame;

        public GameData Data => reader.Data;
        public IReadOnlyList<string> Unavailable => enforcer.Unavailable;
        public GameSnapshot? Read() => IsBusy ? null : reader.Read();
        public IReadOnlyList<Pokemon> ReadBoxes() => reader.ReadBoxes();
        public PokemonSheet? ReadSheet(string key) => IsBusy ? null : reader.ReadSheet(key);
        public bool CanEncode(string name) => reader.CanEncode(name);
        public bool TryRename(string key, string name) => !IsBusy && reader.TryRename(key, name);
        public byte[]? ReadAtRest(string key) => IsBusy || _ruined ? null : reader.ReadAtRest(key);

        public bool TrySwapParty(string firstKey, string secondKey)
        {
            if (IsBusy || !reader.TrySwapParty(firstKey, secondKey))
                return false;
            _ruined = SwapsToRuin-- > 0;
            return true;
        }

        public void Apply(Restrictions wanted, GameSnapshot game) => enforcer.Apply(wanted, game);

        public void OnFrame()
        {
            _frames++;
            enforcer.OnFrame();
        }
    }

    internal sealed class NoAudio : IAudioSink
    {
        public void Write(ReadOnlySpan<short> stereoSamples) { }
    }
}
