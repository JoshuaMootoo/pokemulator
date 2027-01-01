using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;
using static Pokemulator.Tests.FakeRom;

namespace Pokemulator.Tests;

/// <summary>Drives the tracker with hand-made snapshots, without an emulator.</summary>
public sealed class NuzlockeTrackerTests : IDisposable
{
    private const uint Player = 0x1234ABCD;

    private readonly string _directory = Directory.CreateTempSubdirectory("pokemulator").FullName;
    private readonly GameData _data;
    private readonly Gen3Pokemon _starter = Pokemon(100, Mudkip, "Muddy");
    private NuzlockeTracker _tracker;

    public NuzlockeTrackerTests()
    {
        var rom = new FakeRom();
        foreach ((int type, string name) in new[] { (0, "NORMAL"), (2, "FLYING"), (11, "WATER"), (13, "ELECTR") })
            rom.SetTypeName(type, name);
        rom.SetTypes(Mudkip, 11, 11);
        rom.SetTypes(Marshtomp, 11, 2);
        rom.SetTypes(Pikachu, 13, 11); // As a randomiser might.
        _data = GameReader.TryCreate(new RomMemory(File.ReadAllBytes(rom.Save(_directory))))!.Data;
        _tracker = NewTracker();
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private NuzlockeRun Run => _tracker.Run!;

    [Fact]
    public void Starts_a_run_once_the_player_has_a_pokemon()
    {
        Send(Walking(Littleroot) with { Party = [] }, 40);
        Assert.Null(_tracker.Run);

        Send(Walking(Littleroot, _starter), 40);
        Assert.Equal(PokemonOrigin.Received, Assert.Single(Run.Pokemon).Origin);
        Assert.Empty(Run.Encounters);
    }

    [Fact]
    public void Joining_an_existing_save_also_records_the_boxes()
    {
        Gen3Pokemon boxed = Pokemon(7, Pikachu, "Sparky");
        for (int i = 0; i < 40; i++)
            _tracker.Update(Walking(Route103, _starter) with { Badges = 3 }, () => [boxed]);

        Assert.Equal(2, Run.Pokemon.Count);
        Assert.All(Run.Pokemon, p => Assert.Equal(PokemonOrigin.BeforeTracking, p.Origin));
        Assert.DoesNotContain(Run.Events, e => e.Kind == RunEventKind.BadgeEarned);
    }

    [Fact]
    public void Records_a_catch_as_the_areas_encounter()
    {
        Begin();
        Gen3Pokemon wild = Pokemon(200, Poochyena, "POOCHYENA", level: 3);
        Fight(wild, Route101, BattleOutcome.Caught);

        Encounter encounter = Assert.Single(Run.Encounters);
        Assert.Equal((Route101, EncounterStatus.Caught), (encounter.Area, encounter.Status));
        Assert.Equal(PokemonOrigin.Caught, Run.Find(wild.Key)!.Origin);

        Send(Walking(Route101, _starter, wild), 40); // Joining the party must not add it twice.
        Assert.Equal(2, Run.Pokemon.Count);
    }

    [Theory]
    [InlineData(BattleOutcome.Won)]
    [InlineData(BattleOutcome.Ran)]
    [InlineData(BattleOutcome.PokemonFled)]
    public void Anything_but_a_catch_misses_the_encounter(BattleOutcome outcome)
    {
        Begin();
        Fight(Pokemon(200, Poochyena, "X"), Route101, outcome);
        Assert.Equal(EncounterStatus.Missed, Assert.Single(Run.Encounters).Status);
    }

    [Fact]
    public void Flags_a_second_catch_in_the_same_area()
    {
        Begin();
        Fight(Pokemon(200, Poochyena, "X"), Route101, BattleOutcome.Won);
        Gen3Pokemon second = Pokemon(201, Wurmple, "Y");
        Fight(second, Route101, BattleOutcome.Caught);

        Assert.Equal(Poochyena, Assert.Single(Run.Encounters).Species);
        Assert.Equal(PokemonOrigin.RuleBreak, Run.Find(second.Key)!.Origin);
        Assert.Contains(Run.Events, e => e.Kind == RunEventKind.RuleBroken);
    }

    [Fact]
    public void Encounters_before_the_first_poke_balls_do_not_count()
    {
        Begin();
        Fight(Pokemon(200, Poochyena, "X"), Route101, BattleOutcome.Won, balls: false);
        Assert.Empty(Run.Encounters);
        Fight(Pokemon(201, Wurmple, "Y"), Route101, BattleOutcome.Won);
        Assert.Equal(Wurmple, Assert.Single(Run.Encounters).Species);
    }

    [Theory]
    [InlineData(BattleTypes.Trainer)]
    [InlineData(BattleTypes.FirstBattle)]
    [InlineData(BattleTypes.WallyTutorial)]
    public void Scripted_and_trainer_battles_are_not_encounters(BattleTypes types)
    {
        Begin();
        Fight(Pokemon(200, Zigzagoon, "X"), Route101, BattleOutcome.Won, types);
        Assert.Empty(Run.Encounters);
    }

    [Fact]
    public void Dupes_clause_keeps_the_area_open()
    {
        Begin();
        Fight(Pokemon(200, Marshtomp, "X"), Route101, BattleOutcome.Won);
        Assert.Empty(Run.Encounters);
        Fight(Pokemon(201, Wurmple, "Y"), Route101, BattleOutcome.Caught);
        Assert.Equal(Wurmple, Assert.Single(Run.Encounters).Species);
    }

    [Fact]
    public void Dupes_clause_can_be_turned_off()
    {
        Begin();
        _tracker.SetRules(new NuzlockeRules { DupesClause = false });
        Fight(Pokemon(200, Marshtomp, "X"), Route101, BattleOutcome.Won);
        Assert.Single(Run.Encounters);
    }

    [Fact]
    public void Shinies_are_extra()
    {
        Begin();
        Fight(Pokemon(200, Poochyena, "X"), Route101, BattleOutcome.Won);
        Gen3Pokemon shiny = Pokemon((Player >> 16) ^ (Player & 0xFFFF), Wurmple, "Y");
        Assert.True(shiny.IsShiny);
        Fight(shiny, Route101, BattleOutcome.Caught);

        Assert.Equal(PokemonOrigin.ShinyClause, Run.Find(shiny.Key)!.Origin);
        Assert.DoesNotContain(Run.Events, e => e.Kind == RunEventKind.RuleBroken);
    }

    [Fact]
    public void Records_deaths_and_who_caused_them()
    {
        Begin();
        Gen3Pokemon enemy = Pokemon(900, Zigzagoon, "X");
        Send(Battling(enemy, Route103, BattleTypes.Trainer, _starter), 3);
        Send(Battling(enemy, Route103, BattleTypes.Trainer, _starter with { Hp = 0 }), 1);
        Assert.Equal(0, Run.DeathCount); // One sample could be a half-finished write.
        Send(Battling(enemy, Route103, BattleTypes.Trainer, _starter with { Hp = 0 }), 1);

        TrackedPokemon dead = Assert.Single(Run.Pokemon);
        Assert.True(dead.IsDead);
        Assert.Equal((Route103, Zigzagoon), (dead.DeathArea, dead.KilledBySpecies));
    }

    [Fact]
    public void Reviving_in_game_does_not_undo_a_death_and_using_it_is_flagged()
    {
        Begin();
        Send(Walking(Route101, _starter with { Hp = 0 }), 3); // Poison
        Send(Walking(Route101, _starter), 3);
        Assert.Equal(1, Run.DeathCount);

        Fight(Pokemon(900, Zigzagoon, "X"), Route101, BattleOutcome.Won, BattleTypes.Trainer);
        Assert.Single(Run.Events, e => e.Kind == RunEventKind.RuleBroken);
    }

    [Fact]
    public void A_death_undone_by_hand_is_not_recorded_again_until_it_faints_again()
    {
        Begin();
        Send(Walking(Route101, _starter with { Hp = 0 }), 3);
        _tracker.SetDead(_starter.Key, false);
        Send(Walking(Route101, _starter with { Hp = 0 }), 10);
        Assert.Equal(0, Run.DeathCount);

        Send(Walking(Route101, _starter), 3);
        Send(Walking(Route101, _starter with { Hp = 0 }), 3);
        Assert.Equal(1, Run.DeathCount);
    }

    [Fact]
    public void Battle_facilities_do_not_kill_or_add_pokemon()
    {
        Begin();
        Gen3Pokemon rental = Pokemon(5, Pikachu, "Rental");
        GameSnapshot frontier = Walking(BattleFrontier, rental) with { PartyIsBorrowed = true };
        Send(frontier, 40);
        Send(Battling(rental, BattleFrontier, BattleTypes.Trainer | BattleTypes.Factory, _starter with { Hp = 0 })
            with { PartyIsBorrowed = true }, 5);
        Send(frontier with { BattleOutcome = BattleOutcome.Lost }, 5);

        Assert.Single(Run.Pokemon);
        Assert.Equal(0, Run.DeathCount);
        Assert.False(Run.HasFailed);
    }

    [Theory]
    [InlineData(7, "ZIGZAGOON", false)]
    [InlineData(8, "ZIGZAGOON", true)] // Trained, so it was the player's own.
    [InlineData(7, "Ziggy", true)] // Named, so it was too.
    public void A_loan_older_versions_recorded_is_forgotten(int level, string name, bool isKept)
    {
        _tracker.SetRules(new NuzlockeRules { NoGifts = true });
        Begin();
        Gen3Pokemon lent = Pokemon(5, Zigzagoon, name) with { Level = level };
        Send(Walking(Petalburg, lent), 40); // As those versions saw it.
        Assert.NotNull(Run.Find(lent.Key));

        Send(Walking(Petalburg, _starter) with { PlayerIsFree = true }, 150);
        Assert.Equal(isKept, Run.Find(lent.Key) is not null);
        Assert.NotNull(Run.Find(_starter.Key));
        Assert.Equal(isKept, Run.Events.Exists(e => e.Kind is RunEventKind.Received && e.Text.Contains("Zigzagoon")));
        Assert.Equal(isKept, Run.Events.Exists(e => e.Kind is RunEventKind.RuleBroken));
    }

    [Fact]
    public void A_partners_pokemon_seen_briefly_are_not_added()
    {
        Begin();
        Send(Walking(Route101, _starter, Pokemon(5, Pikachu, "Partner")), 5);
        Send(Walking(Route101, _starter), 40);
        Assert.Single(Run.Pokemon);
    }

    [Fact]
    public void Whiting_out_fails_the_run()
    {
        Begin();
        Send(Battling(Pokemon(900, Zigzagoon, "X"), Route103, BattleTypes.Trainer, _starter), 3);
        // By the time the battle is over, some games have already taken the player back to the last Pokemon Center.
        Send(Walking(Route101, _starter) with { BattleOutcome = BattleOutcome.Lost, BattleTypes = BattleTypes.Trainer }, 3);
        Assert.True(Run.HasFailed);
        Assert.Contains("Whited out at Route 103", Run.Events[^1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_whiteout_can_only_be_counted_or_be_ignored()
    {
        Begin();
        _tracker.SetRules(new NuzlockeRules { Whiteouts = WhiteoutRule.Counted });
        Lose();
        Lose();
        Assert.Equal((2, false), (Run.Whiteouts, Run.HasFailed));
        _tracker.SetRules(new NuzlockeRules { Whiteouts = WhiteoutRule.Ignored });
        Lose();
        Assert.Equal(2, Run.Whiteouts);
        _tracker.SetRules(new NuzlockeRules());
        Lose();
        Assert.Equal((3, true), (Run.Whiteouts, Run.HasFailed));
        _tracker.KeepPlaying();
        Assert.False(Run.HasFailed);
        Assert.Equal(3, NewTrackerRun().Whiteouts);

        void Lose()
        {
            Gen3Pokemon fainted = _starter with { Hp = 0 };
            Send(Battling(Pokemon(900, Zigzagoon, "X"), Route103, BattleTypes.Trainer, fainted), 3);
            Send(Walking(Route103, fainted) with { BattleOutcome = BattleOutcome.Lost, BattleTypes = BattleTypes.Trainer }, 30);
            Send(Walking(Route101, _starter) with { BattleOutcome = BattleOutcome.Lost }, 3);
        }

        NuzlockeRun NewTrackerRun() => new RunStore(Path.Combine(_directory, "runs")).Latest!;
    }

    [Fact]
    public void Falling_to_poison_while_walking_is_a_whiteout_too()
    {
        Begin();
        Send(Walking(Route101, _starter with { Hp = 0 }), 30);
        Assert.Equal((1, true), (Run.Whiteouts, Run.HasFailed));

        _tracker = NewTracker(); // The app was closed, and the player answers before the game has been read.
        _tracker.KeepPlaying();
        Send(Walking(Route101, _starter with { Hp = 0 }), 30); // Still the same whiteout.
        Send(Walking(Route101, _starter), 5);
        Assert.Equal((1, false), (Run.Whiteouts, Run.HasFailed));
    }

    [Theory]
    [InlineData(null, 8, true)]
    [InlineData(10, 8, true)] // Kanto after Johto.
    [InlineData(9, 8, false)]
    [InlineData(null, 0, false)]
    public void Beating_the_champion_completes_the_run(int? nextBoss, int badges, bool completed)
    {
        Begin();
        Send(Walking(Route101, _starter) with { Badges = badges, NextBoss = nextBoss }, 40);
        Assert.Equal(completed, Run.IsCompleted);
        Send(Walking(Route101, _starter with { Hp = 0 }) with { Badges = badges, NextBoss = nextBoss }, 30);
        Assert.Equal(!completed, Run.HasFailed);
    }

    [Fact]
    public void A_wild_pokemon_that_fainted_is_not_blamed_for_what_the_other_one_does()
    {
        Begin();
        GameSnapshot battle = Battling(Pokemon(900, Zigzagoon, "X") with { Hp = 0 }, Route103, BattleTypes.None, _starter with { Hp = 0 });
        Send(battle with { OtherEnemy = Pokemon(901, Pikachu, "Y") }, 10);
        Assert.Equal(Pikachu, Assert.Single(Run.Pokemon).KilledBySpecies);
    }

    [Fact]
    public void Says_why_a_pokemon_died_once_the_game_does()
    {
        Begin();
        List<string> told = [];
        _tracker.EventLogged += e => told.Add(e.Text);
        GameSnapshot battle = Battling(Pokemon(900, Zigzagoon, "X"), Route103, BattleTypes.Trainer, _starter);
        Send(battle with { BattleText = "Muddy used TAKE DOWN!" }, 3);
        GameSnapshot dying = battle with { Party = [_starter with { Hp = 0 }], BattleText = "Muddy used TAKE DOWN!" };
        Send(dying, 5);
        Assert.Contains("against", Run.Events[^1].Text); // Kept straight away, but not told to the player yet.
        Assert.Empty(told);

        Send(dying with { BattleText = "Muddy is hit with recoil!" }, 3);
        Send(dying with { BattleText = "Muddy fainted!" }, 3);
        string text = Assert.Single(told);
        Assert.EndsWith("from recoil.", text);
        Assert.Equal(text, Assert.Single(Run.Events, e => e.Kind == RunEventKind.Died).Text);
        Assert.Equal("from recoil", Assert.Single(Run.Pokemon).CauseOfDeath);
    }

    [Fact]
    public void A_death_the_game_never_explains_is_told_when_the_battle_ends()
    {
        Begin();
        GameSnapshot battle = Battling(Pokemon(900, Zigzagoon, "X"), Route103, BattleTypes.None, _starter with { Hp = 0 });
        Send(battle with { BattleText = "What will Muddy do?" }, 5);
        List<string> told = [];
        _tracker.EventLogged += e => told.Add(e.Text);
        Send(Walking(Route103, _starter with { Hp = 0 }), 1);
        Assert.Contains(told, t => t.Contains("against Zigzagoon", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Explains_a_death_the_game_only_writes_down_after_the_battle()
    {
        Begin();
        GameSnapshot battle = Battling(Pokemon(900, Zigzagoon, "X"), Route103, BattleTypes.None, _starter);
        Send(battle with { BattleText = "Wild ZIGZAGOON appeared!" }, 3);
        Send(battle with { BattleText = "Enemy ZIGZAGOON used TACKLE!" }, 3);
        Send(battle with { BattleText = "Muddy fainted!" }, 3);
        Send(Walking(Route103, _starter with { Hp = 0 }) with { InOverworld = false, BattleOutcome = BattleOutcome.Lost }, 3);
        Assert.Equal("to Zigzagoon's Tackle", Assert.Single(Run.Pokemon).CauseOfDeath);
    }

    [Fact]
    public void Knows_when_poison_kills_while_walking()
    {
        Begin();
        Send(Walking(Route103, _starter with { Hp = 2 }), 5);
        Send(Walking(Route103, _starter with { Hp = 1 }), 5);
        Send(Walking(Route103, _starter with { Hp = 0 }), 5);
        Assert.Equal("from poison", Assert.Single(Run.Pokemon).CauseOfDeath);
    }

    [Fact]
    public void Evolving_updates_the_same_pokemon()
    {
        Begin();
        Send(Walking(Route101, _starter with { Species = Marshtomp, Level = 16 }), 3);
        TrackedPokemon pokemon = Assert.Single(Run.Pokemon);
        Assert.Equal((Marshtomp, 16), (pokemon.Species, pokemon.Level));
    }

    [Fact]
    public void Gifts_can_stay_secret_until_received()
    {
        Send(Walking(Route101, _starter), 40);
        var guide = new AreaEncounters(Route102, [],
        [
            new SpecialPokemon(SpecialKind.Gift, Wurmple, 5, "From a fossil"),
            new SpecialPokemon(SpecialKind.Egg, Pikachu, 0),
            new SpecialPokemon(SpecialKind.OneOff, Zigzagoon, 30),
        ]);
        Assert.Equal(["Gifts, trades and one-offs", "Gift Pokemon  ·  level 5", "From a fossil", "Egg", "Zigzagoon  ·  one-off battle, level 30"], Lines());

        // The egg hatches somewhere else, and the gift is only shown by one received here.
        Send(Walking(Route101, _starter, Pokemon(50, Pikachu, "Sparky"), Pokemon(51, Wurmple, "Other")), 40);
        Assert.Equal("Pikachu  ·  from an egg  ·  duplicate", Lines()[3]);
        Assert.Equal("Gift Pokemon  ·  level 5", Lines()[1]);
        Send(Walking(Route102, _starter, Pokemon(52, Wurmple, "Mine")), 40);
        Assert.Equal("Wurmple  ·  gift, level 5  ·  duplicate", Lines()[1]);

        List<string> Lines() => [.. TrackerReport.DescribeArea(Route102, guide, Run, _data, isHere: false, showSpecial: true, hideGifts: true).Lines.Select(l => l.Text)];
    }

    [Fact]
    public void Eggs_are_added_when_they_hatch()
    {
        Begin();
        Gen3Pokemon egg = Pokemon(50, Pikachu, "EGG") with { IsEgg = true };
        Send(Walking(Route101, _starter, egg), 40);
        Assert.Single(Run.Pokemon);
        Send(Walking(Route102, _starter, egg with { IsEgg = false }), 40);
        Assert.Equal(Route102, Run.Find(egg.Key)!.Area);
    }

    [Fact]
    public void Survives_the_app_closing_mid_battle()
    {
        Begin();
        Gen3Pokemon wild = Pokemon(200, Poochyena, "X");
        Send(Battling(wild, Route101, BattleTypes.None, _starter), 3);

        _tracker = NewTracker();
        Send(Battling(wild, Route101, BattleTypes.None, _starter), 3);
        Send(Walking(Route101, _starter) with { BattleOutcome = BattleOutcome.Caught }, 3);

        Assert.Equal(EncounterStatus.Caught, Assert.Single(Run.Encounters).Status);
        Assert.NotNull(Run.Find(wild.Key));
    }

    [Fact]
    public void Each_save_has_its_own_run()
    {
        Begin();
        Send(Walking(Littleroot, _starter) with { TrainerId = 99 }, 40);
        Assert.Equal(99u, Run.TrainerId);
        Send(Walking(Littleroot, _starter), 1);
        Assert.Equal(Player, Run.TrainerId);
    }

    [Fact]
    public void Clearing_an_encounter_reopens_the_area()
    {
        Begin();
        Fight(Pokemon(200, Poochyena, "X"), Route101, BattleOutcome.Won);
        _tracker.ClearEncounter(Route101);
        Fight(Pokemon(201, Wurmple, "Y"), Route101, BattleOutcome.Won);
        Assert.Equal(Wurmple, Assert.Single(Run.Encounters).Species);
    }

    [Fact]
    public void Randomised_evolutions_decide_what_is_a_duplicate()
    {
        var rom = new FakeRom(lowerCaseNames: true);
        rom.SetEvolution(Zigzagoon, 0, Pikachu);
        rom.SetEvolution(Pikachu, 0, Zigzagoon); // A loop, which the randomiser can produce.
        rom.SetEvolution(Mudkip, 0, Poochyena);
        GameData data = GameReader.TryCreate(new RomMemory(File.ReadAllBytes(rom.Save(_directory, "random.gba"))))!.Data;

        Assert.True(data.SameEvolutionLine(Pikachu, Zigzagoon));
        Assert.True(data.SameEvolutionLine(Poochyena, Mudkip));
        Assert.False(data.SameEvolutionLine(Mudkip, Marshtomp));
        Assert.True(data.SameEvolutionLine(Silcoon, Cascoon));
        Assert.Equal("Mudkip", data.SpeciesName(Mudkip));
    }

    [Theory]
    [InlineData(0xAF, (byte)'J')] // Japanese
    [InlineData(0xBC, 1)] // Another revision
    public void Refuses_games_with_another_layout(int offset, byte value)
    {
        var rom = new FakeRom();
        rom.SetHeaderByte(offset, value);
        Assert.Null(GameReader.TryCreate(new RomMemory(File.ReadAllBytes(rom.Save(_directory, "other.gba")))));
    }

    [Fact]
    public void Balls_are_blocked_only_against_extra_encounters()
    {
        Begin();
        Gen3Pokemon second = Pokemon(301, Zigzagoon, "ZIGZAGOON");
        Send(Battling(Pokemon(300, Poochyena, "POOCHYENA"), Route101, BattleTypes.None, _starter), 4);
        Assert.False(Restrictions().BlockPokeBalls);
        Send(Walking(Route101, _starter), 4);

        Send(Battling(second, Route101, BattleTypes.None, _starter), 4);
        Assert.True(Restrictions().BlockPokeBalls);
        _tracker.SetRules(new NuzlockeRules { OneCatchPerArea = false });
        Assert.False(Restrictions().BlockPokeBalls);

        Restrictions Restrictions() => _tracker.RestrictionsFor(Battling(second, Route101, BattleTypes.None, _starter));
    }

    [Fact]
    public void The_dead_are_kept_down_unless_nobody_is_left()
    {
        Begin();
        Gen3Pokemon other = Pokemon(400, Pikachu, "Sparky");
        _tracker.SetDead(_starter.Key, true);
        Assert.Equal([_starter.Key], _tracker.RestrictionsFor(Walking(Route101, _starter, other)).KeepFainted);
        Assert.Empty(_tracker.RestrictionsFor(Walking(Route101, _starter)).KeepFainted);
        Assert.Empty(_tracker.RestrictionsFor(Walking(Route101, _starter, other) with { PartyIsBorrowed = true }).KeepFainted);
    }

    [Fact]
    public void Revives_are_refused_only_while_everyone_who_fainted_is_dead()
    {
        Begin();
        Gen3Pokemon other = Pokemon(400, Pikachu, "Sparky");
        Gen3Pokemon third = Pokemon(401, Zigzagoon, "ZIGZAGOON");
        Assert.False(Refused(_starter, other));
        _tracker.SetDead(_starter.Key, true);
        Assert.True(Refused(_starter with { Hp = 0 }, other));
        Assert.True(Refused(_starter, other));
        Assert.False(Refused(_starter with { Hp = 0 }, other with { Hp = 0 }, third));
        Assert.False(Refused(_starter with { Hp = 0 }));
        Assert.False(Refused(other, third));
        _tracker.SetRules(new NuzlockeRules { OnlyWarn = WatchedRules.DeadStayDead });
        Assert.False(Refused(_starter with { Hp = 0 }, other));

        bool Refused(params Gen3Pokemon[] party) => _tracker.RestrictionsFor(Walking(Route101, party)).RefuseRevival;
    }

    [Fact]
    public void Rules_picked_beforehand_apply_to_the_next_run_only()
    {
        Assert.True(_tracker.NeedsRules);
        var picked = new NuzlockeRules { LevelCap = true, ShinyClause = false };
        _tracker.SetRules(picked);
        Assert.False(_tracker.NeedsRules);
        Begin();
        Assert.Equal(picked, Run.Rules);
        Assert.False(_tracker.StartedWithoutRules);

        _tracker.SetRules(picked with { SetMode = true });
        Assert.Contains(Run.Events, e => e.Kind == RunEventKind.RulesChanged);

        Send(Walking(Littleroot, _starter) with { TrainerId = 99 }, 40);
        Assert.True(_tracker.StartedWithoutRules);
        _tracker.SetRules(picked);
        Assert.Equal(picked, Run.Rules);
        Assert.DoesNotContain(Run.Events, e => e.Kind == RunEventKind.RulesChanged);
    }

    [Fact]
    public void Records_from_older_versions_keep_the_core_rules_on()
    {
        string runs = Path.Combine(_directory, "runs");
        Directory.CreateDirectory(runs);
        File.WriteAllText(Path.Combine(runs, "run-1234ABCD.json"), """
            {"TrainerId":305441741,"PlayerName":"JOSH","StartedAt":"2026-12-27T19:00:00+00:00",
             "Rules":{"DupesClause":false,"ShinyClause":true},"Pokemon":[],"Encounters":[],"Events":[],"Badges":0,"HasFailed":false}
            """);
        Send(Walking(Littleroot, _starter), 1);
        Assert.Equal(new NuzlockeRules { DupesClause = false }, Run.Rules);
        Assert.False(_tracker.NeedsRules);
        Assert.Equal([Littleroot], Run.VisitedAreas);
    }

    [Fact]
    public void Points_out_broken_rules_the_game_cannot_block()
    {
        _tracker.SetRules(new NuzlockeRules { Nicknames = true, NoGifts = true });
        Begin();
        Gen3Pokemon gift = Pokemon(500, Pikachu, "PIKACHU");
        Send(Walking(Route101, _starter, gift) with { PlayerIsFree = true }, 40);
        Assert.Equal(2, Run.Events.Count(e => e.Kind == RunEventKind.RuleBroken)); // The gift, and its missing name once.
    }

    [Fact]
    public void Points_out_party_members_that_share_a_first_type()
    {
        _tracker.SetRules(new NuzlockeRules { UniqueTypes = true });
        Begin();
        Gen3Pokemon sparky = Pokemon(400, Pikachu, "Sparky"), marsh = Pokemon(401, Marshtomp, "Marsh"), ziggy = Pokemon(402, Zigzagoon, "Ziggy");

        StartBattle(_starter, sparky, ziggy); // Only Sparky's second type is Water.
        StartBattle(_starter, marsh with { IsEgg = true });
        Assert.Empty(Breaks());

        StartBattle(_starter, sparky, marsh);
        StartBattle(marsh, _starter, sparky);
        Assert.Equal("Muddy and Marsh have the same first type, Water.", Assert.Single(Breaks()));

        StartBattle(_starter, sparky);
        StartBattle(_starter, marsh);
        Assert.Equal(2, Breaks().Count);

        _tracker.SetDead(marsh.Key, true);
        StartBattle(_starter, marsh with { Hp = 0 });
        Assert.Equal(2, Breaks().Count);

        _tracker.SetDead(marsh.Key, false);
        _tracker.SetRules(new NuzlockeRules());
        StartBattle(_starter, marsh);
        Assert.Equal(2, Breaks().Count);

        List<string> Breaks() => [.. Run.Events.Where(e => e.Kind == RunEventKind.RuleBroken).Select(e => e.Text)];

        void StartBattle(params Gen3Pokemon[] party)
        {
            Send(Walking(Route101, party), 20);
            Send(Battling(Pokemon(900, Zigzagoon, "X"), Route101, BattleTypes.Trainer, party), 3);
            Send(Walking(Route101, party) with { BattleOutcome = BattleOutcome.Won, BattleTypes = BattleTypes.Trainer }, 3);
        }
    }

    [Fact]
    public void Rules_can_warn_without_being_enforced()
    {
        _tracker.SetRules(new NuzlockeRules { LevelCap = true, OwnCaps = "10", OnlyWarn = WatchedRules.DeadStayDead | WatchedRules.Encounters | WatchedRules.LevelCap });
        Begin();
        Gen3Pokemon other = Pokemon(400, Pikachu, "Sparky", level: 99);
        _tracker.SetDead(_starter.Key, true);
        GameSnapshot second = Battling(Pokemon(302, Wurmple, "W"), Route101, BattleTypes.None, _starter, other) with { NextBoss = 0 };
        Fight(Pokemon(301, Zigzagoon, "Z"), Route101, BattleOutcome.Won);
        Send(second, 40);

        Assert.Equivalent(new Restrictions(), _tracker.RestrictionsFor(second));
        Assert.Contains(Run.Events, e => e.Text.Contains("is dead but"));
        Assert.Contains(Run.Events, e => e.Text.Contains("above the level cap"));
        Send(Walking(Route101, _starter, other) with { BattleOutcome = BattleOutcome.Caught }, 3);
        Assert.Contains(Run.Events, e => e.Text.Contains("already used"));
    }

    [Fact]
    public void Areas_can_have_more_than_one_encounter_or_no_limit()
    {
        _tracker.SetRules(new NuzlockeRules { EncountersPerArea = 2, DupesClause = false });
        Begin();
        Fight(Pokemon(301, Zigzagoon, "Z"), Route101, BattleOutcome.Won);
        Assert.Equal(1, Run.EncountersLeftIn(Route101));
        Gen3Pokemon second = Pokemon(302, Zigzagoon, "Y"), third = Pokemon(303, Wurmple, "X");
        Fight(second, Route101, BattleOutcome.Caught);
        Assert.Equal([EncounterStatus.Missed, EncounterStatus.Caught], Run.Encounters.Select(e => e.Status));
        Send(Battling(third, Route101, BattleTypes.None, _starter), 3);
        Assert.True(_tracker.RestrictionsFor(Battling(third, Route101, BattleTypes.None, _starter)).BlockPokeBalls);
        Send(Walking(Route101, _starter) with { BattleOutcome = BattleOutcome.Ran }, 3);

        _tracker.SetRules(new NuzlockeRules { OneCatchPerArea = false });
        Fight(third, Route101, BattleOutcome.Caught);
        Assert.Equal(PokemonOrigin.Caught, Run.Find(third.Key)!.Origin);
        Assert.Equal(2, Run.Encounters.Count);
        Assert.DoesNotContain(Run.Events, e => e.Kind == RunEventKind.RuleBroken);
    }

    [Fact]
    public void Duplicates_can_be_only_the_same_pokemon()
    {
        _tracker.SetRules(new NuzlockeRules { DupesAreExact = true });
        Begin();
        Fight(Pokemon(301, Mudkip, "M"), Route101, BattleOutcome.Won);
        Assert.Empty(Run.Encounters);
        Fight(Pokemon(302, Marshtomp, "N"), Route101, BattleOutcome.Won);
        Assert.Equal(Marshtomp, Assert.Single(Run.Encounters).Species);
    }

    [Fact]
    public void The_cap_can_be_moved_or_chosen()
    {
        var rules = new NuzlockeRules { CapOffset = -2, OwnCaps = NuzlockeRules.JoinCaps([null, 33, null]) };
        Assert.Equal(",33", rules.OwnCaps);
        Assert.Equal([12, 33, 1, 98], new[] { rules.CapFor(0, 14), rules.CapFor(1, 14), rules.CapFor(2, 2), rules.CapFor(9, 100) });
        Assert.Null(NuzlockeRules.JoinCaps([null, null]));
    }

    [Fact]
    public void Items_can_be_refused_in_trainer_battles_only()
    {
        _tracker.SetRules(new NuzlockeRules { NoBattleItems = true, ItemsInWildBattles = true, RefusedItems = ItemKinds.Boosters });
        Begin();
        Gen3Pokemon enemy = Pokemon(301, Zigzagoon, "Z");
        Assert.False(_tracker.RestrictionsFor(Battling(enemy, Route101, BattleTypes.None, _starter)).BlockBattleItems);
        Restrictions trainer = _tracker.RestrictionsFor(Battling(enemy, Route101, BattleTypes.Trainer, _starter));
        Assert.True(trainer.BlockBattleItems);
        Assert.Equal(ItemKinds.Boosters, trainer.BlockedItems);
    }

    [Fact]
    public void Every_choice_reads_back_what_it_set()
    {
        foreach (RuleChoice choice in RuleChoice.All.SelectMany(g => g.Choices))
        {
            for (int i = 0; i < Math.Max(2, choice.Options.Count); i++)
                Assert.Equal(i, choice.Read(NuzlockeRules.Parse(choice.With(NuzlockeRules.Hardcore, i).ToText())));
        }
    }

    [Fact]
    public void Presets_survive_as_text()
    {
        IReadOnlyList<RulePreset> presets = RulePreset.Add([], "Mine", new NuzlockeRules { SetMode = true, OwnCaps = "5" });
        presets = RulePreset.Add(presets, "mine", new NuzlockeRules { Notes = "Only Water types" });
        presets = RulePreset.Parse(RulePreset.ToText(presets));
        Assert.Equal(new RulePreset("mine", new NuzlockeRules { Notes = "Only Water types" }), Assert.Single(presets));
        Assert.Empty(RulePreset.Parse("nonsense"));
    }

    [Fact]
    public void Remembers_where_the_player_has_been()
    {
        Begin();
        Send(Walking(Route101, _starter), 5);
        Send(Walking(Littleroot, _starter), 5);
        Assert.Equal([Littleroot, Route101], Run.VisitedAreas);
    }

    [Fact]
    public void Notices_who_is_no_longer_in_the_party_or_pc()
    {
        Gen3Pokemon other = Pokemon(77, 263, "Ziggy");
        Begin();
        Send(Walking(Route101, _starter, other) with { PlayerIsFree = true }, 200);
        Assert.False(Run.Find(other.Key)!.IsAway);

        for (int i = 0; i < 200; i++)
            _tracker.Update(Walking(Route101, _starter) with { PlayerIsFree = true }, () => [other]);
        Assert.False(Run.Find(other.Key)!.IsAway);

        Send(Walking(Route101, _starter) with { PlayerIsFree = true }, 200);
        Assert.True(Run.Find(other.Key)!.IsAway);
        Assert.False(Run.Find(_starter.Key)!.IsAway);

        Send(Walking(Route101, _starter, other) with { PlayerIsFree = true }, 200);
        Assert.False(Run.Find(other.Key)!.IsAway);
    }

    private NuzlockeTracker NewTracker() => new(_data, new RunStore(Path.Combine(_directory, "runs")));

    private void Begin() => Send(Walking(Littleroot, _starter), 40);

    private void Fight(Gen3Pokemon enemy, int area, BattleOutcome outcome, BattleTypes types = BattleTypes.None, bool balls = true)
    {
        Send(Battling(enemy, area, types, _starter) with { HasPokeBalls = balls }, 3);
        Send(Walking(area, _starter) with { BattleOutcome = outcome, BattleTypes = types, HasPokeBalls = balls }, 3);
    }

    private void Send(GameSnapshot snapshot, int times)
    {
        for (int i = 0; i < times; i++)
            _tracker.Update(snapshot, () => []);
    }

    private static GameSnapshot Walking(int area, params Gen3Pokemon[] party) => new()
    {
        TrainerId = Player,
        PlayerName = "JOSH",
        Area = area,
        InOverworld = true,
        HasPokeBalls = true,
        Party = party,
    };

    private static GameSnapshot Battling(Gen3Pokemon enemy, int area, BattleTypes types, params Gen3Pokemon[] party) =>
        Walking(area, party) with { InOverworld = false, InBattle = true, BattleTypes = types, Enemy = enemy };

    private static Gen3Pokemon Pokemon(uint personality, int species, string nickname, int level = 5) => new()
    {
        Personality = personality,
        OriginalTrainerId = Player,
        Species = species,
        Nickname = nickname,
        IsEgg = false,
        Level = level,
        Hp = 20,
        MaxHp = 20,
    };

    private sealed class RomMemory(byte[] rom) : IGameMemory
    {
        public void Write(uint address, ReadOnlySpan<byte> data) => throw new NotSupportedException();

        public void Read(uint address, Span<byte> destination) =>
            rom.AsSpan((int)(address - 0x08000000), destination.Length).CopyTo(destination);
    }
}
