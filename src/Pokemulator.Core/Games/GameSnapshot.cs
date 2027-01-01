namespace Pokemulator.Core.Games;

[Flags]
public enum BattleTypes : uint
{
    None = 0,
    Link = 1 << 1,
    Trainer = 1 << 3,
    FirstBattle = 1 << 4,
    Safari = 1 << 7,
    BattleTower = 1 << 8,
    WallyTutorial = 1 << 9,
    EReaderTrainer = 1 << 11,
    Dome = 1 << 16,
    Palace = 1 << 17,
    Arena = 1 << 18,
    Factory = 1 << 19,
    Pike = 1 << 20,
    Pyramid = 1 << 21,
    Recorded = 1 << 24,
    RecordedLink = 1 << 25,
    TrainerHill = 1 << 26,

    // Not Emerald flags. These stand for battles only other games have, and the Game Boy games are translated to match.

    /// <summary>A Dynamax raid. What is caught in one is a reward, not the area's encounter.</summary>
    Raid = 1u << 29,

    /// <summary>A ghost in Pokemon Tower, which cannot be caught.</summary>
    Ghost = 1u << 30,

    /// <summary>The Pokedude's lessons, Trainer Tower and mock battles.</summary>
    OtherExhibition = 1u << 31,

    /// <summary>Battles where losing a Pokemon has no lasting effect in the game.</summary>
    Exhibition = Link | WallyTutorial | EReaderTrainer | BattleTower | Dome | Palace | Arena | Factory
        | Pike | Pyramid | Recorded | RecordedLink | TrainerHill | OtherExhibition,

    /// <summary>Battles that are never a catchable wild encounter.</summary>
    NotWild = Trainer | FirstBattle | Ghost | Raid | Exhibition,
}

public enum BattleOutcome : byte
{
    None = 0,
    Won = 1,
    Lost = 2,
    Drew = 3,
    Ran = 4,
    PlayerTeleported = 5,
    PokemonFled = 6,
    Caught = 7,
    NoSafariBalls = 8,
    Forfeited = 9,
    PokemonTeleported = 10,
}

/// <summary>What the tracker needs to know about the game at one moment.</summary>
public sealed record GameSnapshot
{
    public required uint TrainerId { get; init; }
    public required string PlayerName { get; init; }
    public required int Area { get; init; }

    /// <summary>The player is walking around, not in a menu, battle or loading screen.</summary>
    public bool InOverworld { get; init; }
    public bool InBattle { get; init; }
    public BattleTypes BattleTypes { get; init; }
    public BattleOutcome BattleOutcome { get; init; }

    /// <summary>What the message box says in battle, or null if there is no telling. It can be half written, or a menu.</summary>
    public string? BattleText { get; init; }

    /// <summary>The game has swapped in rental Pokemon, or one on loan.</summary>
    public bool PartyIsBorrowed { get; init; }
    public IReadOnlyList<Pokemon> Party { get; init; } = [];
    public Pokemon? Enemy { get; init; }

    /// <summary>The second wild Pokemon, when two appear at once.</summary>
    public Pokemon? OtherEnemy { get; init; }
    public int Badges { get; init; }

    /// <summary>Position in <see cref="GameData.BossesOn"/>, or null once the Champion is beaten.</summary>
    public int? NextBoss { get; init; }

    /// <summary>The game's own number for the difficulty, or zero for games without a choice.</summary>
    public int Difficulty { get; init; }

    /// <summary>No battle, menu, conversation or cutscene is in the way.</summary>
    public bool PlayerIsFree { get; init; }
    public bool HasPokeBalls { get; init; }
}
