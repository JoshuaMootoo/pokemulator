using System.Globalization;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Tracking;

/// <summary>
/// Turns a stream of game snapshots into a Nuzlocke record. Feed it a snapshot a few times a second;
/// it compares each one with what it already knows.
/// </summary>
public sealed class NuzlockeTracker(GameData data, RunStore store, TimeProvider? clock = null)
{
    // The game rearranges the party while loading and during tag battles. Only trust what holds still.
    private const int SamplesBeforeStarting = 15;
    private const int SamplesBeforeReceiving = 15;
    private const int SamplesBeforeDeath = 2;
    private const int SamplesBeforeWhiteout = 4;
    private const int SamplesBeforeCompleting = 15;
    private const int SamplesBetweenBoxes = 60; // Five seconds.

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, int> _newPartyMembers = [];
    private readonly Dictionary<string, int> _faintedSamples = [];
    private readonly HashSet<string> _nearlyFaintedWalking = [];
    private readonly List<Death> _unexplained = [];
    private readonly HashSet<string> _missing = [];
    private string? _sharedTypes;
    private int _startSamples, _samplesSinceBoxes, _whiteoutSamples, _completedSamples;
    private bool _whiteoutIsKnown;
    private uint _candidateTrainer;
    private Battle? _battle;
    private Battle? _lastBattle;
    private bool _changed;

    public NuzlockeRun? Run { get; private set; }

    /// <summary>Raised for things worth telling the player about.</summary>
    public event Action<RunEvent>? EventLogged;

    /// <param name="readBoxes">Reads the PC. Only called now and then, and when a run starts, or a battle was cut short.</param>
    public void Update(GameSnapshot game, Func<IReadOnlyList<Pokemon>> readBoxes)
    {
        if (!SelectRun(game, readBoxes))
            return;

        if (game.InOverworld)
            Visit(game.Area);
        TrackBattle(game, readBoxes);
        if (!IsExhibition(game))
        {
            TrackDeaths(game);
            TrackWhiteouts(game);
            if (game.InOverworld)
                TrackParty(game);
            if (game.PlayerIsFree)
                TrackWhoIsAway(game, readBoxes);
        }
        TrackBadges(game);
        TrackCompletion(game);
        SaveIfChanged();
    }

    /// <summary>Lets a run that a whiteout ended go on after all.</summary>
    public void KeepPlaying()
    {
        // The game may have only just opened, and not have been read yet.
        if ((Run ?? store.Latest) is not { HasFailed: true } run)
            return;
        run.HasFailed = false;
        run.Events.Add(new RunEvent(_clock.GetUtcNow(), RunEventKind.RunContinued, "Carried on after whiting out."));
        store.Save(run);
    }

    /// <summary>Records or undoes a death by hand.</summary>
    public void SetDead(string key, bool dead)
    {
        if (Run?.Find(key) is not { } pokemon || pokemon.IsDead == dead)
            return;
        pokemon.IsDead = dead;
        pokemon.DeathArea = null;
        pokemon.KilledBySpecies = null;
        pokemon.CauseOfDeath = null;
        _unexplained.RemoveAll(d => d.Pokemon == pokemon);
        pokemon.DeathForgiven = !dead;
        Log(dead ? RunEventKind.Died : RunEventKind.Revived,
            $"{pokemon.Nickname} was marked as {(dead ? "dead" : "alive")} by hand.");
        SaveIfChanged();
    }

    /// <summary>Call after changing a Pokemon's name in the game, so the record shows it straight away.</summary>
    public void OnRenamed(string key, string nickname)
    {
        if (Run?.Find(key) is not { } pokemon)
            return;
        pokemon.Nickname = nickname;
        _changed = true;
        SaveIfChanged();
    }

    /// <summary>Call after the app puts a Pokemon in the PC, so that taking it out again does not heal it.</summary>
    public void OnBoxed(string key, int hp)
    {
        if (Run?.Find(key) is not { } pokemon)
            return;
        pokemon.BoxedHp = hp;
        _changed = true;
        SaveIfChanged();
    }

    /// <summary>Frees an area so its next wild Pokemon counts as the first encounter.</summary>
    public void ClearEncounter(int area)
    {
        if (Run is null || Run.Encounters.RemoveAll(e => e.Area == area) == 0)
            return;
        _changed = true;
        SaveIfChanged();
    }

    internal const string RulesChangedText = "The rules were changed during the run.";

    /// <summary>The current run's rules, or before one starts, those picked for it.</summary>
    public NuzlockeRules Rules => Run?.Rules ?? store.ChosenRules ?? store.Defaults;

    /// <summary>True until the player has been asked for the rules of a run that has not started.</summary>
    public bool NeedsRules => Run is null && store.ChosenRules is null && !store.HasRuns;

    /// <summary>True when the current run began without its rules being picked first, as a second playthrough can.</summary>
    public bool StartedWithoutRules { get; private set; }

    /// <summary>Changes the current run's rules, or picks them for the next.</summary>
    public void SetRules(NuzlockeRules rules)
    {
        if (Run is null)
        {
            store.ChosenRules = rules;
            return;
        }
        bool settingUp = StartedWithoutRules;
        StartedWithoutRules = false;
        if (Run.Rules == rules)
            return;
        Run.Rules = rules;
        _changed = true;
        if (!settingUp)
            Log(RunEventKind.RulesChanged, RulesChangedText);
        if (rules.Whiteouts != WhiteoutRule.EndsRun)
            KeepPlaying();
        SaveIfChanged();
    }

    /// <summary>The level cap and who sets it, or null when there is none.</summary>
    public Boss? CurrentCap(GameSnapshot game) =>
        Run is { Rules.LevelCap: true, HasFailed: false } run && game.NextBoss is { } next && data.BossesOn(game.Difficulty)[next] is { } boss
            ? boss with { TopLevel = run.Rules.CapFor(next, boss.TopLevel) } : null;

    /// <summary>What the game should stop the player doing right now.</summary>
    public Restrictions RestrictionsFor(GameSnapshot game)
    {
        if (Run is not { HasFailed: false } run || IsExhibition(game))
            return new Restrictions();
        NuzlockeRules rules = run.Rules;
        bool isWild = game.InBattle && (game.BattleTypes & BattleTypes.NotWild) == 0;
        // With nobody left alive the game needs someone to stand up, or it cannot carry on.
        bool IsDead(Pokemon member) => run.Find(member.Key) is { IsDead: true };
        bool keepDead = rules.DeadStayDead && rules.Enforces(WatchedRules.DeadStayDead) && game.Party.Any(p => !p.IsEgg && !IsDead(p));
        return new Restrictions
        {
            LevelCap = rules.Enforces(WatchedRules.LevelCap) && CurrentCap(game) is { } cap ? cap.TopLevel : 100,
            BlockPokeBalls = rules.OneCatchPerArea && rules.Enforces(WatchedRules.Encounters) && _battle is { Verdict: Verdict.AreaUsed },
            BlockBattleItems = rules.NoBattleItems && !(rules.ItemsInWildBattles && isWild),
            BlockedItems = rules.RefusedItems,
            ForceSetMode = rules.SetMode,
            KeepFainted = keepDead ? [.. game.Party.Where(p => p.Hp > 0 && IsDead(p)).Select(p => p.Key)] : [],
            RefuseRevival = keepDead && game.Party.Any(IsDead) && game.Party.All(p => p.Hp > 0 || p.IsEgg || IsDead(p)),
        };
    }

    /// <summary>Call after the game has jumped to a save state.</summary>
    /// <param name="then">The record kept with the state, or null if tracking had not begun.</param>
    public void OnStateLoaded(NuzlockeRun? then, DateTimeOffset savedAt)
    {
        ResetWorkingState();
        if (then is null)
        {
            // The state is from before this playthrough was tracked. The next snapshot finds the right record.
            Run = null;
            return;
        }

        NuzlockeRun now = (Run?.TrainerId == then.TrainerId ? Run : store.Load(then.TrainerId)) ?? then;
        string made = savedAt.ToLocalTime().ToString("d MMM, HH:mm", CultureInfo.InvariantCulture);
        if (now.Rules.RewindWithStates)
        {
            // Rules are the player's current choice, and having seen a place cannot be undone.
            then.Rules = now.Rules;
            then.Number = now.Number;
            then.VisitedAreas = [.. then.VisitedAreas.Union(now.VisitedAreas)];
            Run = then;
            Log(RunEventKind.StateLoaded, $"Loaded the save state from {made}. This record went back with it.");
        }
        else
        {
            Run = now;
            Log(RunEventKind.StateLoaded, $"Loaded the save state from {made}. This record was kept.");
        }
        SaveIfChanged();
    }

    private void Visit(int area)
    {
        if (Run!.VisitedAreas.Contains(area))
            return;
        Run.VisitedAreas.Add(area);
        _changed = true;
    }

    private bool SelectRun(GameSnapshot game, Func<IReadOnlyList<Pokemon>> readBoxes)
    {
        if (Run?.TrainerId == game.TrainerId)
            return true;

        if (_candidateTrainer != game.TrainerId)
        {
            _candidateTrainer = game.TrainerId;
            _startSamples = 0;
        }

        if (store.Load(game.TrainerId) is { } saved)
        {
            ResetWorkingState();
            Run = saved;
            if (saved.Number == 0)
            {
                saved.Number = store.All.First(r => r.TrainerId == saved.TrainerId).Number;
                _changed = true;
            }
            // Records from before visits were kept can still tell some of where the player has been.
            if (saved.VisitedAreas.Count == 0)
                saved.VisitedAreas.AddRange(saved.Encounters.Select(e => e.Area).Concat(saved.Pokemon.Select(p => p.Area)).Distinct());
            return true;
        }

        // A new run begins once the player is walking around with a Pokemon.
        bool ready = game.InOverworld && !game.PartyIsBorrowed && game.Party.Any(p => !p.IsEgg);
        _startSamples = ready ? _startSamples + 1 : 0;
        if (_startSamples < SamplesBeforeStarting)
            return false;

        ResetWorkingState();
        Run = new NuzlockeRun
        {
            Number = store.NextNumber,
            TrainerId = game.TrainerId,
            PlayerName = game.PlayerName,
            StartedAt = _clock.GetUtcNow(),
            Badges = game.Badges,
            Rules = store.ChosenRules ?? store.Defaults,
        };
        StartedWithoutRules = store.ChosenRules is null;
        store.ChosenRules = null; // A later playthrough picks its own.
        Log(RunEventKind.RunStarted, $"Started tracking {game.PlayerName}'s run.");

        IReadOnlyList<Pokemon> boxed = readBoxes();
        bool isFreshStart = game.Badges == 0 && boxed.Count == 0 && game.Party.Count == 1;
        PokemonOrigin origin = isFreshStart ? PokemonOrigin.Received : PokemonOrigin.BeforeTracking;
        foreach (Pokemon pokemon in game.Party.Concat(boxed).Where(p => !p.IsEgg && Run.Find(p.Key) is null))
            AddPokemon(pokemon, game.Area, origin);
        return true;
    }

    private void ResetWorkingState()
    {
        _newPartyMembers.Clear();
        _faintedSamples.Clear();
        _nearlyFaintedWalking.Clear();
        _unexplained.Clear();
        _battle = null;
        _lastBattle = null;
        _startSamples = 0;
        _missing.Clear();
        _samplesSinceBoxes = 0;
        _sharedTypes = null;
        _whiteoutSamples = 0;
        _completedSamples = 0;
        _whiteoutIsKnown = true; // The app may have closed right after one. Someone has to be seen standing first.
    }

    private void TrackBattle(GameSnapshot game, Func<IReadOnlyList<Pokemon>> readBoxes)
    {
        if (game.InBattle)
        {
            if (_battle is null)
            {
                _battle = new Battle(game.BattleTypes, game.Area, new BattleLog(game.BattleText));
                if (!IsExhibition(game))
                {
                    CheckForDeadPartyMembers(game);
                    CheckForSharedTypes(game);
                }
            }
            if (_battle.IsWild && _battle.Wild is null && game.Enemy is { } enemy)
                StartWildEncounter(_battle, enemy, game);
            _battle.Log.Add(game.BattleText);
            _battle.OtherWild ??= game.OtherEnemy;
            Pokemon? standing = game.Enemy is { Hp: 0 } ? game.OtherEnemy ?? game.Enemy : game.Enemy;
            _battle.OpposingSpecies = standing?.Species ?? _battle.OpposingSpecies;
            return;
        }

        if (_battle is not { } finished)
        {
            // The app closed mid-battle and the game went on without us seeing the result.
            if (game.InOverworld && Run!.Encounters.Find(e => e.Status == EncounterStatus.InProgress) is { } abandoned)
            {
                if (game.Party.Concat(readBoxes()).FirstOrDefault(p => p.Key == abandoned.PokemonKey) is { } caught && Run.Find(caught.Key) is null)
                {
                    abandoned.Status = EncounterStatus.Caught;
                    AddPokemon(caught, abandoned.Area, PokemonOrigin.Caught);
                }
                else
                {
                    Miss(abandoned);
                }
            }
            return;
        }

        ExplainDeaths(finished.Log, isOver: true);
        _lastBattle = finished;
        _battle = null;
        if (finished.Wild is not null)
        {
            // Of two wild Pokemon at once, either can be the one that was caught.
            if (game.BattleOutcome == BattleOutcome.Caught && finished.OtherWild is { } other
                && Run!.Find(other.Key) is null && game.Party.Concat(readBoxes()).Any(p => p.Key == other.Key))
                CountInstead(finished, other);
            FinishWildEncounter(finished, game);
        }
        if (game.BattleOutcome != BattleOutcome.Lost)
            return;
        _whiteoutIsKnown = true; // The party can still be at 0 HP for a while.
        if ((finished.Types & (BattleTypes.Exhibition | BattleTypes.FirstBattle)) == 0 && !game.PartyIsBorrowed)
            WhiteOut(finished.Area);
    }

    /// <summary>Notices the last one standing falling to poison, which happens outside battle.</summary>
    private void TrackWhiteouts(GameSnapshot game)
    {
        if (game.InBattle)
            return;
        if (!game.Party.Any(p => !p.IsEgg) || game.Party.Any(p => !p.IsEgg && (p.Hp > 0 || p.MaxHp == 0)))
        {
            _whiteoutIsKnown = false;
            _whiteoutSamples = 0;
            return;
        }
        if (_whiteoutIsKnown || ++_whiteoutSamples < SamplesBeforeWhiteout)
            return;
        _whiteoutIsKnown = true;
        WhiteOut(game.Area);
    }

    private void WhiteOut(int area)
    {
        // Nothing after the Champion can undo a win.
        if (Run is not { HasFailed: false, IsCompleted: false } run || run.Rules.Whiteouts == WhiteoutRule.Ignored)
            return;
        run.Whiteouts++;
        run.HasFailed = run.Rules.Whiteouts == WhiteoutRule.EndsRun;
        if (run.HasFailed)
            Log(RunEventKind.RunFailed, $"Whited out at {data.AreaName(area)}. The run is over.");
        else
            Log(RunEventKind.WhitedOut, $"Whited out at {data.AreaName(area)}, {run.Whiteouts} {(run.Whiteouts == 1 ? "time" : "times")} so far.");
    }

    private void TrackCompletion(GameSnapshot game)
    {
        // What follows the League, such as Kanto's gyms after Johto's, comes after these in the list of bosses.
        const int gyms = 8, lastOfLeague = 9;
        bool isChampion = game.Badges >= gyms && game.NextBoss is null or > lastOfLeague;
        _completedSamples = isChampion && !Run!.IsCompleted && !Run.HasFailed ? _completedSamples + 1 : 0;
        if (_completedSamples < SamplesBeforeCompleting)
            return;
        Run!.IsCompleted = true;
        Log(RunEventKind.RunCompleted, "Beat the Champion. The run is complete!");
    }

    private void StartWildEncounter(Battle battle, Pokemon enemy, GameSnapshot game)
    {
        battle.Wild = enemy;
        string name = data.SpeciesName(enemy.Species);
        string area = data.AreaName(game.Area);

        if (Run!.EncounterIn(game.Area) is { } existing)
        {
            // The same Pokemon again means the app was restarted during this battle.
            bool resumed = existing.PokemonKey == enemy.Key && existing.Status == EncounterStatus.InProgress;
            if (resumed || Run.EncountersLeftIn(game.Area) == 0)
            {
                battle.Verdict = resumed ? Verdict.Counts
                    : Run.Rules.ShinyClause && enemy.IsShiny ? Verdict.Shiny
                    : Run.Rules.OneCatchPerArea ? Verdict.AreaUsed
                    : Verdict.NoLimit;
                return;
            }
        }

        // Before the first Poke Balls there is nothing to catch with. The Safari Zone lends its own.
        if (!game.HasPokeBalls && (game.BattleTypes & BattleTypes.Safari) == 0)
        {
            battle.Verdict = Verdict.NotStarted;
            return;
        }

        if (Run.Rules.ShinyClause && enemy.IsShiny)
        {
            battle.Verdict = Verdict.Shiny;
            Log(RunEventKind.EncounterSkipped, $"Shiny {name}! It can be caught without using {area}'s encounter.");
            return;
        }

        if (Run.Rules.DupesClause && Run.Owns(enemy.Species, data))
        {
            battle.Verdict = Verdict.Duplicate;
            Log(RunEventKind.EncounterSkipped, $"{name} is a duplicate, so {area} is still open.");
            return;
        }

        battle.Verdict = Verdict.Counts;
        AddEncounter(battle, EncounterStatus.InProgress);
        string which = Run.Encounters.Count(e => e.Area == game.Area) > 1 ? "Another" : "First";
        Log(RunEventKind.Encounter, $"{which} encounter at {area}: {name}, level {enemy.Level}.");
    }

    private void CountInstead(Battle battle, Pokemon caught)
    {
        Encounter? counted = EncounterOf(battle);
        battle.Wild = caught;
        if (battle.Verdict != Verdict.Counts || counted is not { } encounter)
            return;
        Run!.Encounters.Remove(encounter);
        AddEncounter(battle, EncounterStatus.InProgress);
    }

    private void FinishWildEncounter(Battle battle, GameSnapshot game)
    {
        Pokemon wild = battle.Wild!;
        string name = data.SpeciesName(wild.Species);
        string area = data.AreaName(battle.Area);
        Encounter? encounter = EncounterOf(battle);

        if (game.BattleOutcome != BattleOutcome.Caught)
        {
            if (battle.Verdict == Verdict.Counts && encounter is not null)
                Miss(encounter);
            return;
        }

        if (Run!.Find(wild.Key) is not null)
            return;

        switch (battle.Verdict)
        {
            case Verdict.Counts:
                if (encounter is not null)
                    encounter.Status = EncounterStatus.Caught;
                AddPokemon(wild, battle.Area, PokemonOrigin.Caught);
                break;
            case Verdict.NoLimit:
                AddPokemon(wild, battle.Area, PokemonOrigin.Caught);
                break;
            case Verdict.Shiny:
                AddPokemon(wild, battle.Area, PokemonOrigin.ShinyClause);
                break;
            case Verdict.Duplicate:
            case Verdict.NotStarted:
                // Choosing to catch it makes it the area's encounter.
                AddEncounter(battle, EncounterStatus.Caught);
                AddPokemon(wild, battle.Area, PokemonOrigin.Caught);
                break;
            case Verdict.AreaUsed:
                AddPokemon(wild, battle.Area, PokemonOrigin.RuleBreak);
                Log(RunEventKind.RuleBroken, $"Caught {name}, but {area}'s {(Run.Rules.EncountersPerArea > 1 ? "encounters were" : "encounter was")} already used.");
                break;
        }
    }

    private Encounter? EncounterOf(Battle battle) => Run!.Encounters.FindLast(e => e.Area == battle.Area && e.PokemonKey == battle.Wild!.Key);

    private void Miss(Encounter encounter)
    {
        encounter.Status = EncounterStatus.Missed;
        Log(RunEventKind.Missed, $"Missed {data.SpeciesName(encounter.Species)} at {data.AreaName(encounter.Area)}.");
    }

    private void CheckForDeadPartyMembers(GameSnapshot game)
    {
        foreach (Pokemon member in game.Party)
        {
            if (member.Hp > 0 && Run!.Rules.DeadStayDead && Run.Find(member.Key) is { IsDead: true } dead)
                Log(RunEventKind.RuleBroken, $"{dead.Nickname} is dead but went into battle with your party.");
            else if (member.Hp > 0 && CurrentCap(game) is { } cap && member.Level > cap.TopLevel)
                Log(RunEventKind.RuleBroken, $"{member.Nickname} went into battle above the level cap of {cap.TopLevel}.");
        }
    }

    /// <summary>Points out party members with the same first type, once for as long as it stays that way.</summary>
    private void CheckForSharedTypes(GameSnapshot game)
    {
        if (!Run!.Rules.UniqueTypes)
        {
            _sharedTypes = null; // So that turning the rule back on points them out again.
            return;
        }
        List<IGrouping<string, Pokemon>> shared = [.. game.Party.Where(p => !p.IsEgg && Run.Find(p.Key) is not { IsDead: true })
            .GroupBy(p => data.FirstTypeOf(p.Species)).Where(g => g.Key.Length > 0 && g.Count() > 1)];
        // In a fixed order, as reordering the party changes nothing.
        string now = string.Join(' ', shared.SelectMany(g => g.Select(p => $"{g.Key}:{p.Key}")).Order(StringComparer.Ordinal));
        if (now == _sharedTypes)
            return;
        _sharedTypes = now;
        foreach (IGrouping<string, Pokemon> type in shared)
        {
            string[] names = [.. type.Select(p => p.Nickname)];
            Log(RunEventKind.RuleBroken, $"{string.Join(", ", names[..^1])} and {names[^1]} have the same first type, {type.Key}.");
        }
    }

    private void TrackDeaths(GameSnapshot game)
    {
        foreach (Pokemon member in game.Party)
        {
            if (Run!.Find(member.Key) is not { } pokemon)
                continue;

            if (game.InBattle && (game.BattleTypes & BattleTypes.FirstBattle) != 0)
            {
                // The story lets the player lose this one and heals the party.
                if (member.Hp == 0)
                    pokemon.DeathForgiven = true;
                continue;
            }

            if (member.Hp > 0)
            {
                _faintedSamples.Remove(member.Key);
                if (game.InOverworld && member.Hp == 1)
                    _nearlyFaintedWalking.Add(member.Key);
                else
                    _nearlyFaintedWalking.Remove(member.Key);
                if (pokemon.DeathForgiven)
                {
                    pokemon.DeathForgiven = false;
                    _changed = true;
                }
                continue;
            }

            if (pokemon.IsDead || pokemon.DeathForgiven || member.MaxHp == 0)
                continue;

            int samples = _faintedSamples.GetValueOrDefault(member.Key) + 1;
            _faintedSamples[member.Key] = samples;
            if (samples < SamplesBeforeDeath)
                continue;

            pokemon.IsDead = true;
            pokemon.Level = member.Level;
            pokemon.DeathArea = game.Area;
            // Poison takes one HP at a time while walking, and nothing else does.
            bool isWalkingPoison = !game.InBattle && _nearlyFaintedWalking.Contains(member.Key);
            // Gold, Silver and Crystal only write down that the last one standing fell once the battle is over.
            Battle? battle = game.InBattle ? _battle : !isWalkingPoison && _lastBattle?.Log.HasFainted(pokemon.Nickname) == true ? _lastBattle : null;
            pokemon.KilledBySpecies = battle?.OpposingSpecies;
            pokemon.CauseOfDeath = isWalkingPoison ? "from poison" : battle?.Log.CauseOfDeath(pokemon.Nickname);
            if (_battle is null || game.BattleText is null)
            {
                Log(RunEventKind.Died, DescribeDeath(pokemon));
                continue;
            }
            // The game may only say why in a moment. Keep the death now, in case the app closes first.
            var entry = new RunEvent(_clock.GetUtcNow(), RunEventKind.Died, DescribeDeath(pokemon));
            Run.Events.Add(entry);
            _changed = true;
            _unexplained.Add(new Death(pokemon, entry));
        }
        if (_battle is not null)
            ExplainDeaths(_battle.Log, isOver: false);
    }

    /// <summary>Finishes the entries of Pokemon whose cause of death is now known, or never will be.</summary>
    private void ExplainDeaths(BattleLog log, bool isOver)
    {
        foreach (Death death in _unexplained.Where(d => isOver || log.HasFainted(d.Pokemon.Nickname)).ToList())
        {
            _unexplained.Remove(death);
            death.Pokemon.CauseOfDeath = log.CauseOfDeath(death.Pokemon.Nickname);
            RunEvent entry = death.Entry with { Text = DescribeDeath(death.Pokemon) };
            if (Run!.Events.LastIndexOf(death.Entry) is >= 0 and var index)
                Run.Events[index] = entry;
            _changed = true;
            EventLogged?.Invoke(entry);
        }
    }

    private string DescribeDeath(TrackedPokemon pokemon)
    {
        string how = pokemon.CauseOfDeath is { } cause ? $" {cause}"
            : pokemon.KilledBySpecies is { } species ? $" against {data.SpeciesName(species)}" : "";
        return $"{pokemon.Nickname} died at {data.AreaName(pokemon.DeathArea!.Value)}{how}.";
    }

    private void TrackParty(GameSnapshot game)
    {
        foreach (string key in _newPartyMembers.Keys.Where(key => !game.Party.Any(p => p.Key == key)).ToList())
            _newPartyMembers.Remove(key);

        foreach (Pokemon member in game.Party.Where(p => !p.IsEgg))
        {
            if (Run!.Find(member.Key) is { } known)
            {
                if (known.BoxedHp is not null)
                {
                    known.BoxedHp = null;
                    _changed = true;
                }
                if (game.PlayerIsFree) // Gifts are named in the conversation that hands them over.
                    RemindAboutNickname(known, member);
                if ((known.Species, known.Level, known.Nickname) == (member.Species, member.Level, member.Nickname))
                    continue;
                known.Species = member.Species;
                known.Level = member.Level;
                known.Nickname = member.Nickname;
                _changed = true;
                continue;
            }

            int samples = _newPartyMembers.GetValueOrDefault(member.Key) + 1;
            _newPartyMembers[member.Key] = samples;
            if (samples < SamplesBeforeReceiving)
                continue;
            _newPartyMembers.Remove(member.Key);
            AddPokemon(member, game.Area, PokemonOrigin.Received);
            if (Run.Rules.NoGifts)
                Log(RunEventKind.RuleBroken, NoGiftsText(data.SpeciesName(member.Species)));
        }
    }

    /// <summary>Notes who can no longer be found, and takes that back when they turn up again.</summary>
    private void TrackWhoIsAway(GameSnapshot game, Func<IReadOnlyList<Pokemon>> readBoxes)
    {
        if (++_samplesSinceBoxes < SamplesBetweenBoxes)
            return;
        _samplesSinceBoxes = 0;

        var here = new HashSet<string>(game.Party.Select(p => p.Key));
        if (Run!.Pokemon.Exists(p => !here.Contains(p.Key)))
            here.UnionWith(readBoxes().Select(p => p.Key));
        foreach (TrackedPokemon pokemon in Run.Pokemon)
        {
            // The game could have been moving it just then, so it has to be missing twice.
            bool isMissing = !here.Contains(pokemon.Key), isAway = isMissing && !_missing.Add(pokemon.Key);
            if (!isMissing)
                _missing.Remove(pokemon.Key);
            if (pokemon.IsAway == isAway)
                continue;
            pokemon.IsAway = isAway;
            _changed = true;
        }
        ForgetLoan();
    }

    /// <summary>Versions up to 0.20 took the Pokemon lent for the catching lesson for a gift. Records and save states can still hold it.</summary>
    private void ForgetLoan()
    {
        if (data.LessonLoan is not { } loan || Run!.Pokemon.Find(p => p is { Origin: PokemonOrigin.Received, IsAway: true, IsDead: false }
            && (p.Area, p.Level) == (loan.Area, loan.Level) && p.Nickname.Equals(data.SpeciesName(p.Species), StringComparison.OrdinalIgnoreCase)) is not { } lent)
            return;
        Run.Pokemon.Remove(lent);
        string name = data.SpeciesName(lent.Species);
        int received = Run.Events.FindIndex(e => e.Kind == RunEventKind.Received && e.Text == ReceivedText(name, lent.Area));
        if (received >= 0)
        {
            Run.Events.RemoveAt(received);
            if (received < Run.Events.Count && Run.Events[received].Text == NoGiftsText(name))
                Run.Events.RemoveAt(received);
        }
        _changed = true;
    }

    private string ReceivedText(string name, int area) => $"Received {name} at {data.AreaName(area)}.";

    private static string NoGiftsText(string name) => $"{name} was a gift or trade, which your rules do not allow.";

    private void RemindAboutNickname(TrackedPokemon known, Pokemon member)
    {
        if (!Run!.Rules.Nicknames || known.NicknameReminded || known.Origin == PokemonOrigin.BeforeTracking
            || !member.Nickname.Equals(data.SpeciesName(member.Species), StringComparison.OrdinalIgnoreCase))
            return;
        known.NicknameReminded = true;
        Log(RunEventKind.RuleBroken, $"{data.SpeciesName(member.Species)} has no nickname. Tap it to rename it.");
    }

    private void TrackBadges(GameSnapshot game)
    {
        if (game.Badges == Run!.Badges)
            return;
        // Fewer badges means the player went back to an older save, which is not news.
        bool earned = game.Badges > Run.Badges;
        Run.Badges = game.Badges;
        _changed = true;
        if (earned)
            Log(RunEventKind.BadgeEarned, $"Earned badge {game.Badges} of {data.BadgeCount}.");
    }

    private void AddEncounter(Battle battle, EncounterStatus status) => Run!.Encounters.Add(new Encounter
    {
        Area = battle.Area,
        PokemonKey = battle.Wild!.Key,
        Species = battle.Wild.Species,
        Level = battle.Wild.Level,
        IsShiny = battle.Wild.IsShiny,
        Status = status,
    });

    private void AddPokemon(Pokemon pokemon, int area, PokemonOrigin origin)
    {
        Run!.Pokemon.Add(new TrackedPokemon
        {
            Key = pokemon.Key,
            Species = pokemon.Species,
            Nickname = pokemon.Nickname,
            Level = pokemon.Level,
            Area = area,
            Origin = origin,
            IsShiny = pokemon.IsShiny,
        });
        _changed = true;

        string name = data.SpeciesName(pokemon.Species);
        if (origin is PokemonOrigin.Caught or PokemonOrigin.ShinyClause)
            Log(RunEventKind.Caught, $"Caught {name} at {data.AreaName(area)}.");
        else if (origin == PokemonOrigin.Received)
            Log(RunEventKind.Received, ReceivedText(name, area));
    }

    private void Log(RunEventKind kind, string text)
    {
        var entry = new RunEvent(_clock.GetUtcNow(), kind, text);
        Run!.Events.Add(entry);
        _changed = true;
        EventLogged?.Invoke(entry);
    }

    private void SaveIfChanged()
    {
        if (!_changed || Run is null)
            return;
        store.Save(Run);
        _changed = false;
    }

    private static bool IsExhibition(GameSnapshot game) =>
        game.PartyIsBorrowed || (game.InBattle && (game.BattleTypes & BattleTypes.Exhibition) != 0);

    private enum Verdict
    {
        Counts,
        Shiny,
        Duplicate,
        AreaUsed,
        NoLimit,
        NotStarted,
    }

    /// <summary>A death that has yet to be explained, and what the record says until then.</summary>
    private sealed record Death(TrackedPokemon Pokemon, RunEvent Entry);

    private sealed class Battle(BattleTypes types, int area, BattleLog log)
    {
        public BattleLog Log => log;
        public BattleTypes Types => types;
        public bool IsWild => (types & BattleTypes.NotWild) == 0;
        public Pokemon? Wild { get; set; }
        public Pokemon? OtherWild { get; set; }
        public Verdict Verdict { get; set; }
        public int Area => area;
        public int? OpposingSpecies { get; set; }
    }
}
