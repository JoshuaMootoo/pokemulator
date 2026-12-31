using System.Text.Json.Serialization;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Tracking;

public enum PokemonOrigin
{
    /// <summary>The area's counted wild encounter.</summary>
    Caught,

    /// <summary>A starter, gift, trade, fossil or hatched egg.</summary>
    Received,

    /// <summary>Allowed on top of the area's encounter by the shiny clause.</summary>
    ShinyClause,

    /// <summary>Already owned when tracking began.</summary>
    BeforeTracking,

    /// <summary>Caught although the area's encounter was already used.</summary>
    RuleBreak,
}

public enum EncounterStatus
{
    InProgress,
    Caught,
    Missed,
}

public enum RunEventKind
{
    RunStarted,
    Encounter,
    EncounterSkipped,
    Caught,
    Missed,
    Received,
    Died,
    Revived,
    BadgeEarned,
    RuleBroken,
    RunFailed,
    StateLoaded,
    RulesChanged,
    WhitedOut,
    RunContinued,
    RunCompleted,
}

public sealed class TrackedPokemon
{
    public required string Key { get; init; }
    public required int Species { get; set; }
    public required string Nickname { get; set; }
    public required int Level { get; set; }
    public required int Area { get; init; }
    public required PokemonOrigin Origin { get; init; }
    public bool IsShiny { get; init; }

    public bool IsDead { get; set; }
    public int? DeathArea { get; set; }

    /// <summary>The opposing species on the field when it died, if it died in battle.</summary>
    public int? KilledBySpecies { get; set; }

    /// <summary>What it died of, worded to follow the place, such as "to Pidgey's Gust". Null if the game never said.</summary>
    public string? CauseOfDeath { get; set; }

    /// <summary>Set when the player overrules a death, so the same 0 HP is not counted again.</summary>
    public bool DeathForgiven { get; set; }

    /// <summary>The HP it had when the app put it in the PC, until it is back in the party. The games forget it.</summary>
    public int? BoxedHp { get; set; }

    /// <summary>It is in neither the party nor the PC, so it was released, traded away or left at a Day Care.</summary>
    public bool IsAway { get; set; }

    /// <summary>A missing nickname has already been pointed out.</summary>
    public bool NicknameReminded { get; set; }
}

public sealed class Encounter
{
    public required int Area { get; init; }
    public required string PokemonKey { get; init; }
    public required int Species { get; init; }
    public required int Level { get; init; }
    public bool IsShiny { get; init; }
    public EncounterStatus Status { get; set; }
}

public sealed record RunEvent(DateTimeOffset Time, RunEventKind Kind, string Text);

/// <summary>Everything recorded about one playthrough.</summary>
public sealed class NuzlockeRun
{
    /// <summary>Which attempt at this game it is, from 1. Zero in records from before runs were numbered.</summary>
    public int Number { get; set; }
    public required uint TrainerId { get; init; }
    public required string PlayerName { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public NuzlockeRules Rules { get; set; } = new();
    public List<TrackedPokemon> Pokemon { get; init; } = [];
    public List<Encounter> Encounters { get; init; } = [];
    public List<RunEvent> Events { get; init; } = [];

    /// <summary>Areas the player has walked in, oldest first.</summary>
    public List<int> VisitedAreas { get; set; } = [];
    public int Badges { get; set; }

    /// <summary>A whiteout ended it. The app then offers the next run.</summary>
    public bool HasFailed { get; set; }
    public int Whiteouts { get; set; }

    /// <summary>The Champion has been beaten.</summary>
    public bool IsCompleted { get; set; }

    [JsonIgnore]
    public int DeathCount => Pokemon.Count(p => p.IsDead);

    [JsonIgnore]
    public DateTimeOffset LastPlayed => Events.Count > 0 ? Events[^1].Time : StartedAt;

    /// <summary>Whether two records are of the same playthrough, though maybe at different moments.</summary>
    public bool IsSameAs(NuzlockeRun other) => (TrainerId, StartedAt) == (other.TrainerId, other.StartedAt);

    /// <summary>How it is going, such as "3 badges  ·  2 dead".</summary>
    public string DescribeProgress() => $"{Badges} {(Badges == 1 ? "badge" : "badges")}  ·  {DeathCount} dead"
        + (Whiteouts == 0 ? "" : $"  ·  {Whiteouts} {(Whiteouts == 1 ? "whiteout" : "whiteouts")}");

    public TrackedPokemon? Find(string key) => Pokemon.Find(p => p.Key == key);

    /// <summary>The latest encounter in an area.</summary>
    public Encounter? EncounterIn(int area) => Encounters.FindLast(e => e.Area == area);

    /// <summary>How many more wild Pokemon count in an area. Zero when the rules set no limit.</summary>
    public int EncountersLeftIn(int area) =>
        Rules.OneCatchPerArea ? Math.Max(0, Rules.EncountersPerArea - Encounters.Count(e => e.Area == area)) : 0;

    /// <summary>Whether something from a species' line is already owned, as far as the duplicates clause is concerned.</summary>
    public bool Owns(int species, GameData data) =>
        Pokemon.Exists(p => Rules.DupesAreExact ? p.Species == species : data.SameEvolutionLine(p.Species, species));
}
