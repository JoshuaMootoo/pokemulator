namespace Pokemulator.Core.Games;

public enum EncounterMethod
{
    Walking,

    /// <summary>Instead of <see cref="Walking"/> after dark, in games where that differs.</summary>
    WalkingAtNight,

    /// <summary>The same, for early in the day.</summary>
    WalkingInMorning,

    /// <summary>Instead of <see cref="Walking"/> on days when the game says a Pokemon has appeared in great numbers.</summary>
    WalkingInSwarm,
    Surfing,
    RockSmash,
    Headbutt,
    OldRod,
    GoodRod,
    SuperRod,
    AnyRod,
    BugContest,

    /// <summary>Only when the Poke Radar has made the grass shake.</summary>
    PokeRadar,
    HoneyTree,

    /// <summary>In the grass, picked from a longer list that the game goes through day by day.</summary>
    WalkingOnSomeDays,

    /// <summary>In the grass, while the radio plays the music of another region.</summary>
    WalkingWithRadio,

    /// <summary>In the darker grass, where two can appear at once.</summary>
    DarkGrass,

    /// <summary>Where the grass shakes, dust rises or a shadow passes, which happens now and then.</summary>
    ShakingSpot,
    SurfingOnRipples,
    FishingInRipples,
    HiddenGrotto,

    /// <summary>A battle alongside others against one giant Pokemon, which can be caught afterwards.</summary>
    Raid,
}

public enum SpecialKind
{
    Starter,
    Gift,
    Egg,
    Trade,

    /// <summary>A single Pokemon waiting on the map to be battled, such as a legendary.</summary>
    OneOff,
}

/// <param name="Chance">Percent of encounters with this method, on the map in the area where it is most common.</param>
public sealed record WildPokemon(EncounterMethod Method, int Species, int MinLevel, int MaxLevel, int Chance, string? Note = null);

/// <param name="Level">Zero for eggs, and for trades, which match the level of what you give.</param>
public sealed record SpecialPokemon(SpecialKind Kind, int Species, int Level, string? Note = null)
{
    /// <summary>What a trade asks for in return. Zero when that is not fixed.</summary>
    public int WantedSpecies { get; init; }
}

public sealed record AreaEncounters(int Area, IReadOnlyList<WildPokemon> Wild, IReadOnlyList<SpecialPokemon> Special);
