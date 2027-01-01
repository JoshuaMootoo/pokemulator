using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen3;

/// <summary>What every version of a set of sister games has in common.</summary>
internal sealed record GameFamily
{
    public required string RegionName { get; init; }
    public TableSizes Sizes { get; init; } = new();
    public PokemonFormat PokemonFormat { get; init; } = new();

    /// <summary>Whether each move says if it is physical or special, instead of its type deciding.</summary>
    public bool MovesHaveCategories { get; init; }
    public bool HasHiddenAbilities { get; init; }

    // The table of area names. FireRed and LeafGreen number theirs from after the Hoenn ones.
    public required int FirstArea { get; init; }
    public required int EndOfAreas { get; init; }
    public required int AreaEntrySize { get; init; }
    public required uint AreaNamePointer { get; init; }
    public required int ItemCount { get; init; }

    /// <summary>Whether the game moves its save blocks around, so that they have to be found through pointers.</summary>
    public required bool SaveMoves { get; init; }

    // Offsets inside save block 1
    public uint PokeBallsPocket { get; init; }
    public required int PokeBallsPocketSlots { get; init; }
    public required uint Flags { get; init; }
    public required int FirstBadgeFlag { get; init; }
    public required int GameClearFlag { get; init; }

    /// <summary>Null when it is not known how to tell that the Elite Four has been started.</summary>
    public int? FirstEliteFourFlag { get; init; }

    /// <summary>Set during a Dynamax raid, in games that have them.</summary>
    public int? RaidBattleFlag { get; init; }

    /// <summary>The byte of the game's main structure that says a battle is on, in bit 1.</summary>
    public required uint InBattle { get; init; }

    /// <summary>Eight gym leaders, the last of the Elite Four and the Champion. Several trainers in one place are versions of one fight.</summary>
    public required int[][] Bosses { get; init; }

    /// <summary>Who takes the place of <see cref="Bosses"/> on each difficulty after the first, in the game's own order.</summary>
    public int[][][] BossesOnOtherDifficulties { get; init; } = [];

    /// <summary>Overrides the name in the ROM, for a Champion whose name the player picks.</summary>
    public string? ChampionName { get; init; }

    public required Gift[] Gifts { get; init; }
    public required int[] TradeAreas { get; init; }

    /// <summary>Whether somewhere lends the player Pokemon or undoes what happens to theirs. Takes the area, map group and map number.</summary>
    public Func<int, int, int, bool> LendsPokemon { get; init; } = (_, _, _) => false;

    /// <summary>Where the save counts how far the story of Wally's first catch is, in games that have it. The player's first Pokemon is swapped for one on loan.</summary>
    public uint? CatchingLessonStep { get; init; }

    /// <summary>The Pokemon on loan for that, as versions up to 0.20 took it for a gift.</summary>
    public LoanedPokemon? LessonLoan { get; init; }

    /// <summary>The game calls every dive spot "Underwater". This is the route above each one.</summary>
    public IReadOnlyDictionary<int, int> RoutesAbove { get; init; } = new Dictionary<int, int>();

    /// <summary>Turns the game's battle flags into <see cref="BattleTypes"/>, which has Emerald's meanings.</summary>
    public Func<uint, BattleTypes> BattleTypes { get; init; } = raw => (BattleTypes)raw;

    /// <param name="Level">Zero when the ROM says, or for eggs.</param>
    public sealed record Gift(int Area, SpecialKind Kind, string? Note, int Level = 0);

    public const int Route119 = 34, Route130 = 45;
    private const int Route120 = 35, BattleTower = 58;
    private static readonly LoanedPokemon NormansZigzagoon = new(Area: 7, Level: 7); // Petalburg City. Randomisers change the species.
    private const string RootFossil = "Revived from the Root Fossil", ClawFossil = "Revived from the Claw Fossil";
    private const string EggLady = "From the old lady by the hot springs", Beldum = "In Steven's house, after the Champion";
    private const string Castform = "At the Weather Institute", Unseen = "Unseen until you have the Devon Scope";
    private const string OnBridge = "On the bridge, with Steven", FakeItem = "Looks like an item", Ticket = "Needs an event ticket";
    private const string BirchBag = "One of three, from Professor Birch's bag";

    public static readonly GameFamily Emerald = new()
    {
        RegionName = "Hoenn",
        FirstArea = 0,
        EndOfAreas = 213,
        AreaEntrySize = 8,
        AreaNamePointer = 4,
        ItemCount = 377,
        SaveMoves = true,
        PokeBallsPocket = 0x650,
        PokeBallsPocketSlots = 16,
        Flags = 0x1270,
        FirstBadgeFlag = 0x867,
        GameClearFlag = 0x864,
        FirstEliteFourFlag = 0x4FB,
        InBattle = 0x439,
        // Roxanne, Brawly, Wattson, Flannery, Norman, Winona, Tate and Liza, Juan, Drake, Wallace
        Bosses = [[265], [266], [267], [268], [269], [270], [271], [272], [264], [335]],
        LendsPokemon = (area, group, number) => area == BattleTower || (group, number) switch // The Battle Frontier has the old tower's number.
        {
            (5, >= 1 and <= 3) => true, // Battle Tent in Fallarbor
            (6, >= 0 and <= 2) => true, // Verdanturf
            (9, >= 2 and <= 4) => true, // Slateport
            _ => false,
        },
        BattleTypes = raw => (BattleTypes)(raw & 0x07FFFFFF), // The rest say which legendary it is.
        CatchingLessonStep = 0x144A,
        LessonLoan = NormansZigzagoon,
        RoutesAbove = new Dictionary<int, int> { [50] = 124, [51] = 126, [52] = 127, [53] = 128, [206] = 105, [207] = 125, [208] = 129 },
        TradeAreas = [10, 11, 6, 58],
        Gifts =
        [
            new(16, SpecialKind.Starter, BirchBag, 5),
            new(16, SpecialKind.Starter, BirchBag, 5),
            new(16, SpecialKind.Starter, BirchBag, 5),
            new(0, SpecialKind.Gift, "One of three, after completing the Hoenn Pokedex"),
            new(0, SpecialKind.Gift, "One of three, after completing the Hoenn Pokedex"),
            new(0, SpecialKind.Gift, "One of three, after completing the Hoenn Pokedex"),
            new(3, SpecialKind.Egg, EggLady),
            new(10, SpecialKind.Gift, RootFossil),
            new(10, SpecialKind.Gift, ClawFossil),
            new(13, SpecialKind.Gift, Beldum),
            new(Route119, SpecialKind.Gift, Castform),
            new(Route119, SpecialKind.OneOff, Unseen),
            new(Route120, SpecialKind.OneOff, OnBridge),
            new(Route120, SpecialKind.OneOff, Unseen),
            new(62, SpecialKind.OneOff, FakeItem),
            new(62, SpecialKind.OneOff, FakeItem),
            new(62, SpecialKind.OneOff, FakeItem),
            new(197, SpecialKind.OneOff, FakeItem),
            new(197, SpecialKind.OneOff, FakeItem),
            new(81, SpecialKind.OneOff, null),
            new(82, SpecialKind.OneOff, null),
            new(83, SpecialKind.OneOff, null),
            new(85, SpecialKind.OneOff, null),
            new(203, SpecialKind.OneOff, "After the Champion"),
            new(205, SpecialKind.OneOff, "After the Champion"),
            new(58, SpecialKind.OneOff, "The odd tree"),
            new(73, SpecialKind.OneOff, Ticket),
            new(73, SpecialKind.OneOff, Ticket),
            new(200, SpecialKind.OneOff, Ticket),
            new(201, SpecialKind.OneOff, Ticket),
            new(211, SpecialKind.OneOff, Ticket),
            new(211, SpecialKind.OneOff, Ticket),
            // The roaming pair are set in code. They are the same species as the two on Southern Island, which randomisers keep in step.
            new(GameData.Roaming, SpecialKind.OneOff, "After the Champion, one of these two", 40),
            new(GameData.Roaming, SpecialKind.OneOff, "After the Champion, one of these two", 40),
        ],
    };

    public static readonly GameFamily RubySapphire = new()
    {
        RegionName = "Hoenn",
        FirstArea = 0,
        EndOfAreas = 88,
        AreaEntrySize = 8,
        AreaNamePointer = 4,
        ItemCount = 349,
        SaveMoves = false,
        PokeBallsPocket = 0x600,
        PokeBallsPocketSlots = 16,
        Flags = 0x1220,
        FirstBadgeFlag = 0x807,
        GameClearFlag = 0x804,
        FirstEliteFourFlag = 0x4DD,
        InBattle = 0x43D,
        // Roxanne, Brawly, Wattson, Flannery, Norman, Winona, Tate and Liza, Wallace, Drake, Steven
        Bosses = [[265], [266], [267], [268], [269], [270], [271], [272], [264], [335]],
        LendsPokemon = (area, _, _) => area == BattleTower,
        CatchingLessonStep = 0x13EE,
        LessonLoan = NormansZigzagoon,
        RoutesAbove = new Dictionary<int, int> { [50] = 124, [51] = 125, [52] = 126, [53] = 127, [69] = 128 },
        BattleTypes = raw => (BattleTypes)(raw & 0xFFFF), // The flags are half the size here, with something else after them.
        TradeAreas = [10, 11, 6],
        Gifts =
        [
            new(16, SpecialKind.Starter, BirchBag, 5),
            new(16, SpecialKind.Starter, BirchBag, 5),
            new(16, SpecialKind.Starter, BirchBag, 5),
            new(3, SpecialKind.Egg, EggLady),
            new(10, SpecialKind.Gift, RootFossil),
            new(10, SpecialKind.Gift, ClawFossil),
            new(13, SpecialKind.Gift, Beldum),
            new(Route119, SpecialKind.Gift, Castform),
            new(Route119, SpecialKind.OneOff, Unseen),
            new(Route120, SpecialKind.OneOff, OnBridge),
            new(Route120, SpecialKind.OneOff, Unseen),
            new(62, SpecialKind.OneOff, FakeItem),
            new(62, SpecialKind.OneOff, FakeItem),
            new(62, SpecialKind.OneOff, FakeItem),
            new(66, SpecialKind.OneOff, FakeItem),
            new(66, SpecialKind.OneOff, FakeItem),
            new(72, SpecialKind.OneOff, null),
            new(81, SpecialKind.OneOff, null),
            new(82, SpecialKind.OneOff, null),
            new(83, SpecialKind.OneOff, null),
            new(85, SpecialKind.OneOff, null),
            new(73, SpecialKind.OneOff, Ticket),
            new(GameData.Roaming, SpecialKind.OneOff, "After the Champion", 40),
        ],
    };

    public static readonly GameFamily FireRedLeafGreen = new()
    {
        RegionName = "Kanto",
        FirstArea = 88,
        EndOfAreas = 197,
        AreaEntrySize = 4,
        AreaNamePointer = 0,
        ItemCount = 375,
        SaveMoves = true,
        PokeBallsPocket = 0x430,
        PokeBallsPocketSlots = 13,
        Flags = 0xEE0,
        FirstBadgeFlag = 0x820,
        GameClearFlag = 0x82C,
        FirstEliteFourFlag = 0x4B8,
        InBattle = 0x439,
        // Brock, Misty, Lt. Surge, Erika, Koga, Sabrina, Blaine, Giovanni, Lance, and the rival for each starter
        Bosses = [[414], [415], [416], [417], [418], [420], [419], [350], [413], [438, 439, 440]],
        ChampionName = "Champion",
        BattleTypes = ReadKantoBattleTypes,
        TradeAreas = [102, 91, 129, 93, 111, 118, 96, 96, 96],
        Gifts =
        [
            new(88, SpecialKind.Starter, "One of three, from Professor Oak", 5),
            new(88, SpecialKind.Starter, "One of three, from Professor Oak", 5),
            new(88, SpecialKind.Starter, "One of three, from Professor Oak", 5),
            new(94, SpecialKind.Gift, "In the mansion's rooftop room"),
            new(98, SpecialKind.Gift, "One of two, from the Fighting Dojo"),
            new(98, SpecialKind.Gift, "One of two, from the Fighting Dojo"),
            new(142, SpecialKind.OneOff, FakeItem),
            new(142, SpecialKind.OneOff, FakeItem),
            new(142, SpecialKind.OneOff, null),
            new(139, SpecialKind.OneOff, null),
            new(175, SpecialKind.OneOff, null),
            new(141, SpecialKind.OneOff, "After the Champion"),
            new(112, SpecialKind.OneOff, "Needs the Poke Flute"),
            new(116, SpecialKind.OneOff, "Needs the Poke Flute"),
            new(176, SpecialKind.OneOff, "While rescuing Lostelle"),
            new(187, SpecialKind.OneOff, Ticket),
            new(174, SpecialKind.OneOff, Ticket),
            new(174, SpecialKind.OneOff, Ticket),
            new(96, SpecialKind.Gift, "Revived from the Old Amber"),
            new(96, SpecialKind.Gift, "Revived from the Helix Fossil"),
            new(96, SpecialKind.Gift, "Revived from the Dome Fossil"),
            new(134, SpecialKind.Gift, "From a Silph Co. worker"),
            new(104, SpecialKind.Gift, "For sale in the Pokemon Center"),
            new(94, SpecialKind.Gift, "Game Corner prize"),
            new(94, SpecialKind.Gift, "Game Corner prize"),
            new(94, SpecialKind.Gift, "Game Corner prize"),
            new(94, SpecialKind.Gift, "Game Corner prize"),
            new(94, SpecialKind.Gift, "Game Corner prize"),
            new(160, SpecialKind.Egg, "From a man who likes how friendly your first Pokemon is"),
            new(GameData.Roaming, SpecialKind.OneOff, "After the Champion. Your starter decides which of three", 50),
            new(GameData.Roaming, SpecialKind.OneOff, "After the Champion. Your starter decides which of three", 50),
            new(GameData.Roaming, SpecialKind.OneOff, "After the Champion. Your starter decides which of three", 50),
        ],
    };

    private static BattleTypes ReadKantoBattleTypes(uint raw)
    {
        const uint sharedFlags = 0x1FFF, ghost = 1 << 15, pokedude = 1 << 16, trainerTower = 1 << 19;
        var types = (BattleTypes)(raw & sharedFlags);
        if ((raw & ghost) != 0)
            types |= Games.BattleTypes.Ghost;
        if ((raw & (pokedude | trainerTower)) != 0)
            types |= Games.BattleTypes.OtherExhibition;
        return types;
    }
}
