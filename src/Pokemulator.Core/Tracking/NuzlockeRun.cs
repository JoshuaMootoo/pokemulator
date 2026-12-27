using System.Text.Json.Serialization;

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

    /// <summary>Set when the player overrules a death, so the same 0 HP is not counted again.</summary>
    public bool DeathForgiven { get; set; }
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

public sealed class NuzlockeRules
{
    /// <summary>Wild Pokemon from a line you already own do not use up an area's encounter.</summary>
    public bool DupesClause { get; set; } = true;

    /// <summary>Shiny Pokemon can always be caught.</summary>
    public bool ShinyClause { get; set; } = true;

    /// <summary>Loading a save state also takes this record back to when the state was made.</summary>
    public bool RewindWithStates { get; set; } = true;
}

/// <summary>Everything recorded about one playthrough.</summary>
public sealed class NuzlockeRun
{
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
    public bool HasFailed { get; set; }

    [JsonIgnore]
    public int DeathCount => Pokemon.Count(p => p.IsDead);

    public TrackedPokemon? Find(string key) => Pokemon.Find(p => p.Key == key);

    public Encounter? EncounterIn(int area) => Encounters.Find(e => e.Area == area);
}
