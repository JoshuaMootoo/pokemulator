using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen5;

/// <summary>Numbers of the text files the tracker needs.</summary>
internal sealed record TextFiles(int Species, int Areas, int Moves, int MoveDescriptions, int Items, int Abilities, int AbilityDescriptions,
    int Natures, int Types, int TrainerNames, int SpecialPlaces);

/// <summary>A number inside one of the game's scripts.</summary>
internal readonly record struct ScriptPlace(int File, int Offset);

/// <summary>A Pokemon that a script hands over or places on the map.</summary>
/// <param name="Level">Null for an egg.</param>
/// <param name="Map">Where it is, for scripts that do not belong to one map.</param>
/// <param name="IsObject">Whether the level is with the objects that stand on a map, and not in a script.</param>
internal sealed record ScriptedPokemon(SpecialKind Kind, ScriptPlace Species, ScriptPlace? Level, string? Note = null, int? Map = null, bool IsObject = false);

/// <summary>A trade someone offers, and the script of the map they are on.</summary>
/// <param name="Map">Where they are instead, for someone who comes and goes.</param>
/// <param name="TakesAny">Whether what the game's list asks for is ignored.</param>
internal readonly record struct TradePlace(int Trade, int Script, int? Map = null, bool TakesAny = false, string? Note = null);

/// <summary>A Pokemon that wanders the region. The offsets are inside the overlay that sets it going.</summary>
internal sealed record RoamingPokemon(int Overlay, int Species, int Level, string? Note);

/// <param name="Start">Where this version's Pokemon start in each grotto's file. The other version's are there too.</param>
/// <param name="Maps">Which map each file is for.</param>
internal sealed record HiddenGrottoes(string File, int Start, IReadOnlyList<int> Maps);

/// <summary>Where a Gen 5 game keeps things, in memory and in its files.</summary>
internal sealed record Gen5Layout
{
    public required string GameCode { get; init; }
    public required string Title { get; init; }

    /// <summary>The number the games know this one by.</summary>
    public required byte Version { get; init; }

    /// <summary>Holds a pointer to the object that everything else hangs from.</summary>
    public required uint GameSystem { get; init; }

    /// <summary>Says which colours each icon uses.</summary>
    public required uint IconPalettes { get; init; }

    /// <summary>Which piece of program runs battles.</summary>
    public required int BattleOverlay { get; init; }

    /// <summary>Which one has the rules for using items from the bag.</summary>
    public required int ItemOverlay { get; init; }

    /// <summary>Which one shows the bag during a battle.</summary>
    public required int BattleBagOverlay { get; init; }

    /// <summary>In the description of a battle: whether there is room for another Pokemon, among other things.</summary>
    public required uint BattleFlags { get; init; }

    /// <summary>How long a message in battle can be. Nothing else that the battle's main part has is this long.</summary>
    public required int BattleTextRoom { get; init; }
    public required uint EventFlags { get; init; }

    /// <summary>Where the item used last in battle is, among what the game remembers of the bag.</summary>
    public required uint LastItem { get; init; }

    /// <summary>Where the save keeps the difficulty, in the games that have a choice.</summary>
    public int? DifficultyPart { get; init; }

    public required int AreaMask { get; init; }
    public required TextFiles Files { get; init; }
    public required string Scripts { get; init; }

    /// <summary>What stands on each map.</summary>
    public required string Objects { get; init; }
    public required string Trainers { get; init; }
    public required string TrainerParties { get; init; }
    public required string WildEncounters { get; init; }
    public required string Trades { get; init; }

    /// <summary>Says which pocket of the battle bag each item goes in.</summary>
    public required string BattlePockets { get; init; }

    /// <summary>The bosses on each difficulty: just one, or easy, normal and challenge.</summary>
    public required IReadOnlyList<BossTrainers> Bosses { get; init; }

    /// <summary>Where the first Pokemon is given and the first battle takes place.</summary>
    public required int StarterMap { get; init; }
    public required IReadOnlyList<ScriptedPokemon> Scripted { get; init; }
    public IReadOnlyList<TradePlace> TradePlaces { get; init; } = [];
    public RoamingPokemon? Roaming { get; init; }
    public HiddenGrottoes? Grottoes { get; init; }

    public static Gen5Layout? For(string gameCode) => All.FirstOrDefault(l => l.GameCode == gameCode);

    private static ScriptPlace At(int file, int offset) => new(file, offset);
    private static ScriptedPokemon Starter(int file, int species, int map) => new(SpecialKind.Starter, At(file, species), null, null, map);
    private static ScriptedPokemon OneOff(int file, int species, int level, string? note = null) => new(SpecialKind.OneOff, At(file, species), At(file, level), note);
    private static ScriptedPokemon Gift(int file, int species, int level, string? note = null) => new(SpecialKind.Gift, At(file, species), At(file, level), note);

    private static ScriptedPokemon FakeItem(int file, int species, int objects, int level) =>
        new(SpecialKind.OneOff, At(file, species), At(objects, level), "Looks like an item on the ground", IsObject: true);

    private static IEnumerable<ScriptedPokemon> Fossils(int file, int level, int first, int map)
    {
        const int fossils = 9, apart = 0x1F;
        return Enumerable.Range(0, fossils).Select(i => new ScriptedPokemon(SpecialKind.Gift, At(file, first + i * apart), At(file, level), "From a fossil", map));
    }

    private const string ByStarter = "Which of the three depends on your starter";

    private static readonly ScriptedPokemon[] UnovaPokemon =
    [
        Starter(782, 639, 389),
        Starter(782, 687, 389),
        Starter(782, 716, 389),
        Gift(304, 0x121, 0x29D, ByStarter),
        Gift(304, 0x131, 0x2BB, ByStarter),
        Gift(304, 0xFE, 0x26C, ByStarter),
        Gift(526, 0x758, 0x75C, "For sale"),
        Gift(94, 0x810, 0x44F, "Needs an event Celebi"),
        new(SpecialKind.Egg, At(776, 0x85), null),
        OneOff(316, 0x369, 0x36B),
        OneOff(316, 0x437, 0x439),
        OneOff(316, 0x505, 0x507),
        OneOff(316, 0x5D3, 0x5D5),
        OneOff(316, 0x6A1, 0x6A3),
        OneOff(306, 0x65, 0x91, "On Fridays"),
        OneOff(770, 0x2F8, 0x355, "Needs an event Entei, Raikou or Suicune"),
        OneOff(364, 0xE, 0x21),
        OneOff(474, 0x1CE, 0x20C, "Needs the Liberty Pass"),
        OneOff(670, 0x415, 0x428),
        OneOff(458, 0x10, 0x23),
        OneOff(312, 0x10, 0x23),
        OneOff(752, 0x66D, 0x6DF, "With Tornadus and Thundurus in the party"),
        OneOff(468, 0x4F, 0x62),
        FakeItem(897, 0x45, 331, 0x2AA),
        FakeItem(897, 0x45, 355, 0x196),
        FakeItem(897, 0xC1, 355, 0x24A),
        .. Fossils(877, 0x3F7, 0x601, 16),
    ];

    private static readonly Gen5Layout Black = new()
    {
        GameCode = "IRBO",
        Title = "Pokemon Black",
        Version = 21,
        GameSystem = 0x02146248,
        IconPalettes = 0x0209E474,
        BattleOverlay = 93,
        ItemOverlay = 91,
        BattleBagOverlay = 197,
        LastItem = 0x28,
        BattleFlags = 0x82,
        BattleTextRoom = 512,
        EventFlags = 0x27C,
        AreaMask = 0xFF,
        Files = new(Species: 70, Areas: 89, Moves: 203, MoveDescriptions: 202, Items: 54, Abilities: 182, AbilityDescriptions: 183,
            Natures: 24, Types: 287, TrainerNames: 190, SpecialPlaces: 92),
        Scripts = "a/0/5/7",
        Objects = "a/1/2/5",
        Trainers = "a/0/9/2",
        TrainerParties = "a/0/9/3",
        WildEncounters = "a/1/2/6",
        Trades = "a/1/6/5",
        BattlePockets = "a/2/3/2",
        Bosses = [new([[0x0C, 0x0B, 0x0D], [0x15], [0x16], [0x17], [0x18], [0x19], [0x83], [0x85]], [0xE4, 0xE5, 0xE6, 0xE7, 0xE8])],
        StarterMap = 389,
        Scripted = [.. UnovaPokemon, OneOff(556, 0xCFC, 0xCFE)],
        TradePlaces = [new(0, 46), new(2, 202), new(4, 686), new(5, 830), new(6, 764)],
        Roaming = new(Overlay: 10, Species: 0x9410, Level: 0x930E, "After a visit to Route 7"),
    };

    private static readonly Gen5Layout White = Black with
    {
        GameCode = "IRAO",
        Title = "Pokemon White",
        Version = 20,
        GameSystem = 0x02146268,
        IconPalettes = 0x0209E48C,
        Bosses = [Black.Bosses[0] with { Gyms = [.. Black.Bosses[0].Gyms.Take(7), [0x84]] }],
        Scripted = [.. UnovaPokemon, OneOff(556, 0xD15, 0xD17)],
        TradePlaces = [new(1, 46), new(3, 202), new(4, 686), new(5, 830), new(6, 764)],
        Roaming = Black.Roaming! with { Species = 0x940C },
    };

    private const string AfterLeague = "After the Champion";

    private static readonly ScriptedPokemon[] SequelPokemon =
    [
        Starter(854, 0x58B, 427),
        Starter(854, 0x5C0, 427),
        Starter(854, 0x5E2, 427),
        OneOff(740, 0xCD, 0x12E),
        OneOff(730, 0x13A, 0x19D),
        OneOff(948, 0x45D, 0x48F),
        OneOff(1208, 0xF3D, 0xF50, AfterLeague),
        OneOff(32, 0x247, 0x2C3, AfterLeague),
        OneOff(684, 0x136, 0x1D5, AfterLeague),
        OneOff(950, 0xA1, 0x11D, AfterLeague),
        OneOff(1222, 0x134, 0x147, AfterLeague),
        OneOff(1018, 0x97, 0xAA, "With Regirock, Regice and Registeel in the party"),
        OneOff(526, 0x48D, 0x525, "Needs the Lunar Wing"),
        OneOff(1068, 0x193, 0x1E9, "Needs the Magma Stone"),
        OneOff(1080, 0x193, 0x1E9, "Needs the Magma Stone"),
        OneOff(364, 0xE, 0x34),
        OneOff(1030, 0x290, 0x2A3),
        OneOff(480, 0xE1, 0x10C, "On some days"),
        OneOff(1168, 0x2C, 0x51, "Always shiny"),
        Gift(988, 0x382, 0x386),
        Gift(664, 0x3B5, 0x3B9),
        new(SpecialKind.Egg, At(54, 0xDD), null),
        Gift(526, 0x27E, 0x282, "For sale"),
        Gift(208, 0x5A6, 0x5A8),
        FakeItem(1273, 0x45, 500, 0x46E),
        FakeItem(1273, 0x45, 506, 0x42A),
        FakeItem(1273, 0xC7, 534, 0x2F2),
        FakeItem(1273, 0xC7, 562, 0x3FE),
        FakeItem(1273, 0xC7, 563, 0x742),
        .. Fossils(1253, 0x3D6, 0x5E0, 16),
    ];

    private static readonly BossTrainers EasyBosses =
        new([[0x9C], [0x9D], [0x9A], [0x99], [0x9E], [0x9B], [0x9F], [0xA0]], [0x26, 0x27, 0x28, 0x29, 0x155],
            Maps: [489, 502, 488, 63, 97, 108, 121, 473, 144], LevelChange: -1);

    private static readonly BossTrainers NormalBosses = EasyBosses with { LevelChange = 0 };

    private static readonly BossTrainers ChallengeBosses =
        new([[0x2FC], [0x2FD], [0x2FE], [0x2FF], [0x300], [0x301], [0x302], [0x303]], [0x304, 0x305, 0x306, 0x307, 0x308],
            EasyBosses.Maps, LevelChange: 1);

    private static readonly HiddenGrottoes SequelGrottoes = new("a/2/7/3", 0x4E,
        [445, 329, 385, 331, 331, 337, 370, 370, 348, 232, 474, 475, 376, 376, 155, 154, 321, 321, 319, 387]);

    private static readonly TradePlace[] SequelTrades =
    [
        new(26, 686), new(27, 934), new(28, 764), new(29, 798), new(30, 798),
        // Curtis has the first twelve and Yancy the next. Both are met in Nimbasa City, which its Gym's map stands for.
        .. Enumerable.Range(0, 12).Select(i => FriendTrade(i, "From Curtis, who trades if you play as the girl")),
        .. Enumerable.Range(12, 12).Select(i => FriendTrade(i, "From Yancy, who trades if you play as the boy")),
    ];

    private static TradePlace FriendTrade(int trade, string note) => new(trade, 0, Map: 63, TakesAny: true, note);

    private static readonly Gen5Layout Black2 = new()
    {
        GameCode = "IREO",
        Title = "Pokemon Black 2",
        Version = 23,
        GameSystem = 0x021410F4,
        IconPalettes = 0x0209054C,
        BattleOverlay = 167,
        ItemOverlay = 165,
        BattleBagOverlay = 286,
        LastItem = 0x2E,
        BattleFlags = 0x9C,
        BattleTextRoom = 768,
        EventFlags = 0x35E,
        DifficultyPart = 0x45,
        AreaMask = 0x3FF,
        Files = new(Species: 90, Areas: 109, Moves: 403, MoveDescriptions: 402, Items: 64, Abilities: 374, AbilityDescriptions: 375,
            Natures: 27, Types: 489, TrainerNames: 382, SpecialPlaces: 112),
        Scripts = "a/0/5/6",
        Objects = "a/1/2/6",
        Trainers = "a/0/9/1",
        TrainerParties = "a/0/9/2",
        WildEncounters = "a/1/2/7",
        Trades = "a/1/6/3",
        BattlePockets = "a/2/2/8",
        Bosses = [EasyBosses, NormalBosses, ChallengeBosses],
        Grottoes = SequelGrottoes,
        StarterMap = 427,
        Scripted =
        [
            .. SequelPokemon,
            OneOff(426, 0x36B, 0x37E, AfterLeague),
            OneOff(304, 0xB5, 0x5B1, AfterLeague),
            OneOff(1226, 0x134, 0x147, AfterLeague),
            OneOff(652, 0x5C6, 0x5EB, "On some days"),
            Gift(880, 0xAB4, 0xAB8, "Always shiny"),
        ],
        TradePlaces = [new(24, 1040), .. SequelTrades],
    };

    private static readonly Gen5Layout White2 = Black2 with
    {
        GameCode = "IRDO",
        Title = "Pokemon White 2",
        Version = 22,
        GameSystem = 0x02141134,
        IconPalettes = 0x02090578,
        Grottoes = SequelGrottoes with { Start = 0 },
        Scripted =
        [
            .. SequelPokemon,
            OneOff(426, 0x38A, 0x39D, AfterLeague),
            OneOff(304, 0xCC, 0x5D0, AfterLeague),
            OneOff(1224, 0x134, 0x147, AfterLeague),
            OneOff(1102, 0x592, 0x5B7, "On some days"),
            Gift(880, 0xAD3, 0xAD7, "Always shiny"),
        ],
        TradePlaces = [new(25, 1056), .. SequelTrades],
    };

    public static readonly IReadOnlyList<Gen5Layout> All = [Black, White, Black2, White2];
}

/// <param name="Gyms">In order, the trainers who can be the leader. Only one of them is, depending on the starter.</param>
/// <param name="League">Everyone at the end who has to be beaten in one go.</param>
/// <param name="Maps">Where each gym leader and then the Champion is, for <paramref name="LevelChange"/>.</param>
/// <param name="LevelChange">
/// Whether the game takes away (-1) or adds (1) the number that each map has for this, when a trainer's battle starts.
/// </param>
internal sealed record BossTrainers(
    IReadOnlyList<IReadOnlyList<int>> Gyms, IReadOnlyList<int> League, IReadOnlyList<int>? Maps = null, int LevelChange = 0);
