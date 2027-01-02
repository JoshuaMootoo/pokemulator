using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>A function in the main program or in an overlay, which only is in memory some of the time.</summary>
internal readonly record struct GameFunction(uint Address, int Size, int? Overlay = null);

/// <summary>A Pokemon given or placed by a map's script. The species and level are read from that script.</summary>
/// <param name="Variable">Where the script first puts the species, when it chooses between several.</param>
/// <param name="Choice">Which of the script's choices this game takes, counting from zero or, when negative, back from the end. Null when the player can have any.</param>
/// <param name="Skip">How many others of its kind come before it in a script that has several.</param>
internal sealed record ScriptedPokemon(int Map, SpecialKind Kind, string? Note = null, int? Variable = null, int? Choice = 0, int Skip = 0);

/// <summary>The numbers of the script commands that hand over or place a Pokemon.</summary>
internal sealed record ScriptCommands(int GivePokemon, int GiveEgg, int LendPokemon, int[] Battles, int[] SetVariable)
{
    public static ScriptCommands Sinnoh { get; } = new(0x96, 0x97, -1, [0x124, 0x2BD, 0x318, 0x319], [0x28]);
    public static ScriptCommands Johto { get; } = new(137, 138, 362, [589], [41, 43]);
}

/// <summary>Where a map's header has what the tracker reads.</summary>
/// <param name="Wild">The number of its wild Pokemon, which takes one byte or two.</param>
internal sealed record MapHeaderFormat(int Wild, bool WildIsByte, int Scripts, int Area)
{
    public static MapHeaderFormat Sinnoh { get; } = new(Wild: 0x0E, WildIsByte: false, Scripts: 4, Area: 0x12);
    public static MapHeaderFormat Johto { get; } = new(Wild: 0, WildIsByte: true, Scripts: 6, Area: 0x12);
}

/// <summary>The ways to meet Pokemon that only the Sinnoh games have.</summary>
internal sealed record SinnohPlaces
{
    /// <summary>The archive for the places below.</summary>
    public required string Archive { get; init; }

    /// <summary>The first of three files, from the usual finds to the rarest.</summary>
    public required int HoneyTreeFile { get; init; }
    public required IReadOnlyList<int> HoneyTreeMaps { get; init; }

    /// <summary>Whether each map's script has its own Pokemon for its tree, in place of those files.</summary>
    public bool HoneyTreesAreScripted { get; init; }
    public required IReadOnlyList<int> SwarmMaps { get; init; }

    /// <summary>Maps with grass for the Poke Radar that the game does not class as a town or route.</summary>
    public required IReadOnlyList<int> OtherRadarMaps { get; init; }
    /// <summary>The map where hidden tiles have Feebas, or null if they do not matter.</summary>
    public required int? FeebasMap { get; init; }

    /// <summary>The map with a daily Pokemon after the Champion, or null if there is none.</summary>
    public required int? TrophyGardenMap { get; init; }
    public required IReadOnlyList<int> GreatMarshMaps { get; init; }
}

/// <summary>The ways to meet Pokemon that only the Johto games have.</summary>
internal sealed record JohtoPlaces
{
    public required string Headbutt { get; init; }
    public required string Safari { get; init; }
    public required int SafariMap { get; init; }
    public required string BugContest { get; init; }
    public required int BugContestMap { get; init; }
    public required IReadOnlyList<int> GrassSwarmMaps { get; init; }
    public required IReadOnlyList<int> SurfingSwarmMaps { get; init; }
    public required IReadOnlyList<int> FishingSwarmMaps { get; init; }

    /// <summary>Where the code for the egg from Mr. Pokemon has its species, in one byte.</summary>
    public required (int Overlay, int Offset, int Map) MysteryEgg { get; init; }

    /// <summary>Pokemon lent to the player, by the number of their trade.</summary>
    public required IReadOnlyList<(int Map, int Trade, string Note)> Lent { get; init; }
}

/// <summary>The gyms and last trainer of a second region, which open up after the League.</summary>
/// <param name="Badges">Where the player's part of the save has these badges.</param>
/// <param name="BeatLastTrainer">The variable that is no longer zero after beating the last trainer.</param>
internal sealed record SecondRegion(IReadOnlyList<BossTrainer> Gyms, int LastTrainer, uint Badges, int BeatLastTrainer);

/// <param name="Added">Where a randomiser puts a species and level of its own, from the start of the program.</param>
internal sealed record RoamingPokemon(int Species, int Level, string Note, (int Species, int Level) Added);

/// <param name="BadgeBit">Which bit of the badge case the win fills, or null for the League.</param>
internal sealed record BossTrainer(int Trainer, int? BadgeBit = null);

/// <summary>Where one Gen 4 game keeps what the tracker needs. Addresses are in memory, and paths are inside the ROM.</summary>
internal sealed record Gen4Layout
{
    public required string GameCode { get; init; }
    public required string Title { get; init; }

    /// <summary>The number the games know this one by.</summary>
    public required byte Version { get; init; }
    public required string RegionName { get; init; }

    // Pointers to the save and to the state of the world outside.
    public required uint SaveData { get; init; }
    public required uint FieldSystem { get; init; }
    public required uint BattleApplication { get; init; }

    /// <summary>Says which colours each icon uses.</summary>
    public required uint IconPalettes { get; init; }

    public required uint MapHeaders { get; init; }
    public required int MapCount { get; init; }

    // Within the save: the first part, and the list of where the parts are.
    public required uint SaveBody { get; init; }
    public required uint SaveParts { get; init; }

    /// <summary>How much room the save's parts have.</summary>
    public int SaveBodySize { get; init; } = 0x20000;

    // Within the state of the world outside: where the player is, and whether a map is running.
    public uint Location { get; init; } = 0x1C;
    public required uint RunningMap { get; init; }

    // Within a battle.
    public required uint BattleStatus { get; init; }
    public required uint BattleResult { get; init; }

    // Numbers of the parts of the save.
    public required int PlayerPart { get; init; }
    public required int PartyPart { get; init; }
    public required int BagPart { get; init; }
    public required int FlagsPart { get; init; }
    public required int BoxesPart { get; init; }

    public required int PokeBallsPocket { get; init; }
    public required int PokeBallsPocketSlots { get; init; }
    public required int VariableCount { get; init; }
    public required int LeagueStartedFlag { get; init; }
    public required int GameCompletedFlag { get; init; }
    public required int BoxCount { get; init; }
    public uint FirstBox { get; init; } = 4;
    public int BoxSize { get; init; } = 30 * Gen4Pokemon.BoxSize;

    /// <summary>Within the PC, the names of the boxes.</summary>
    public uint BoxNames { get; init; } = 4 + 18 * 30 * Gen4Pokemon.BoxSize;

    /// <summary>What the save keeps for each place in the party besides the Pokemon, such as what an Aprijuice has done.</summary>
    public int PartyExtraSize { get; init; }

    /// <summary>Within the PC, which boxes the next save has to write, one bit each. Null when a save writes them all or none.</summary>
    public uint? ChangedBoxes { get; init; }

    public MapHeaderFormat MapHeader { get; init; } = MapHeaderFormat.Sinnoh;
    public ScriptCommands Commands { get; init; } = ScriptCommands.Sinnoh;

    // Archives.
    public required string Text { get; init; }
    public required string Species { get; init; }
    public required string Experience { get; init; }
    public required string Evolutions { get; init; }
    public required string LevelUpMoves { get; init; }
    public required string Moves { get; init; }
    public required string Trainers { get; init; }
    public required string TrainerParties { get; init; }
    public required string WildEncounters { get; init; }
    public required string Scripts { get; init; }
    public required string Trades { get; init; }

    public required TextFiles Files { get; init; }

    public required IReadOnlyList<BossTrainer> Gyms { get; init; }
    /// <summary>How much longer a trainer's Pokemon is than in the first of these games.</summary>
    public int TrainerPokemonExtra { get; init; } = 2;
    public required int[] EliteFour { get; init; }
    public required int Champion { get; init; }
    public SecondRegion? SecondRegion { get; init; }

    public required IReadOnlyList<ScriptedPokemon> Scripted { get; init; }

    /// <summary>Where the starters are listed, in the main program when there is no overlay.</summary>
    public required (int? Overlay, int Offset, int Map, int Level) Starters { get; init; }
    public required (int? Overlay, int Offset, int Map, int Level) Fossils { get; init; }

    /// <summary>The map of each trade in the archive, or null for one that is not offered.</summary>
    public required IReadOnlyList<int?> TradeMaps { get; init; }
    public required IReadOnlyList<RoamingPokemon> Roaming { get; init; }

    /// <summary>An instruction that a randomiser replaces when it puts in roaming Pokemon of its own, and what it was.</summary>
    public (int Offset, ushort Instruction)? UnchangedRoaming { get; init; }
    public SinnohPlaces? Sinnoh { get; init; }
    public JohtoPlaces? Johto { get; init; }

    /// <summary>The number this game's code knows a Pokemon's level by.</summary>
    public required byte LevelAttribute { get; init; }

    /// <summary>Where the program compares with how many of 65536 values are shiny, which hacks raise. Null for the usual 8.</summary>
    public int? ShinyCheck { get; init; }
    public required GameFunction GainExperience { get; init; }
    public required GameFunction ShouldLevelUp { get; init; }
    public required IReadOnlyList<GameFunction> UseItem { get; init; }
    public required GameFunction UseBattleItem { get; init; }
    public required GameFunction FillBattleBag { get; init; }

    public static Gen4Layout? For(NdsRom rom) => RenegadePlatinum.Is(rom) ? RenegadePlatinum.Layout
        : new[] { Platinum, Diamond, Pearl, HeartGold, SoulSilver }.FirstOrDefault(l => l.GameCode == rom.GameCode);

    /// <summary>English Platinum. Both printings keep everything in the same places.</summary>
    public static Gen4Layout Platinum { get; } = new()
    {
        GameCode = "CPUE",
        Title = "Pokemon Platinum",
        Version = 12,
        RegionName = "Sinnoh",
        SaveData = 0x021C0794,
        FieldSystem = 0x021C07DC,
        BattleApplication = 0x020EA358,
        IconPalettes = 0x020F0780,
        MapHeaders = 0x020E601C,
        MapCount = 593,
        SaveBody = 0x14,
        SaveParts = 0x20024,
        RunningMap = 0x68,
        BattleStatus = 0x240C,
        BattleResult = 0x2420,
        PlayerPart = 1,
        PartyPart = 2,
        BagPart = 3,
        FlagsPart = 4,
        BoxesPart = 37,
        PokeBallsPocket = (165 + 50 + 100 + 12 + 40 + 64) * 4,
        PokeBallsPocketSlots = 15,
        VariableCount = 288,
        LeagueStartedFlag = 176,
        GameCompletedFlag = 2404,
        BoxCount = 18,
        Text = "msgdata/pl_msg.narc",
        Species = "poketool/personal/pl_personal.narc",
        Experience = "poketool/personal/pl_growtbl.narc",
        Evolutions = "poketool/personal/evo.narc",
        LevelUpMoves = "poketool/personal/wotbl.narc",
        Moves = "poketool/waza/pl_waza_tbl.narc",
        Trainers = "poketool/trainer/trdata.narc",
        TrainerParties = "poketool/trainer/trpoke.narc",
        WildEncounters = "fielddata/encountdata/pl_enc_data.narc",
        Scripts = "fielddata/script/scr_seq.narc",
        Trades = "fielddata/pokemon_trade/fld_trade.narc",
        Files = new TextFiles(Species: 412, Moves: 647, MoveDescriptions: 646, Items: 392, Abilities: 610, AbilityDescriptions: 612,
            Natures: 202, Types: 624, Areas: 433, SpecialPlaces: 435, TrainerNames: 618),
        Gyms = [new(246, 0), new(315, 1), new(318, 4), new(317, 2), new(316, 3), new(250, 5), new(319, 6), new(320, 7)],
        EliteFour = [261, 262, 263, 264],
        Champion = 267,
        Scripted =
        [
            new(65, SpecialKind.Egg, "From Cynthia"),
            new(115, SpecialKind.Gift, "From Bebe"),
            new(147, SpecialKind.Gift),
            new(293, SpecialKind.Egg, "From Riley"),
            new(200, SpecialKind.OneOff, "Only on Fridays"),
            new(300, SpecialKind.OneOff, "In the television, at night"),
            new(356, SpecialKind.OneOff, "At the Hallowed Tower"),
            new(319, SpecialKind.OneOff),
            new(316, SpecialKind.OneOff),
            new(582, SpecialKind.OneOff),
            new(270, SpecialKind.OneOff, "If it was not caught in the Distortion World"),
            new(584, SpecialKind.OneOff, "After the Champion"),
            new(585, SpecialKind.OneOff, "After the Champion"),
            new(265, SpecialKind.OneOff, "After the Champion"),
            new(283, SpecialKind.OneOff, "After the Champion"),
            new(588, SpecialKind.OneOff, EventOnly),
            new(590, SpecialKind.OneOff, EventOnly),
            new(592, SpecialKind.OneOff, EventOnly),
            new(321, SpecialKind.OneOff, EventOnly),
            new(274, SpecialKind.OneOff, EventOnly),
            new(510, SpecialKind.OneOff, EventOnly),
        ],
        Starters = (Overlay: 78, Offset: 0x1BC0, Map: 342, Level: 5),
        Fossils = (Overlay: null, Offset: 0xEBFFC, Map: 59, Level: 20),
        TradeMaps = [54, 76, 170, 499],
        Roaming =
        [
            new(481, 50, "After meeting it at Lake Verity", (0x1024B0, 0x10248A)),
            new(488, 50, "After the Champion", (0x1024B4, 0x102490)),
            new(144, 60, "After the Champion", (0x1024C4, 0x1024A8)),
            new(145, 60, "After the Champion", (0x1024C0, 0x1024A2)),
            new(146, 60, "After the Champion", (0x1024BC, 0x10249C)),
        ],
        Sinnoh = new SinnohPlaces
        {
            Archive = "arc/encdata_ex.narc",
            HoneyTreeFile = 2,
            HoneyTreeMaps = [347, 349, 350, 353, 354, 356, 362, 363, 366, 367, 371, 373, 380, 382, 388, 392, 395, 200, 202, 204, 256],
            SwarmMaps = [342, 343, 344, 350, 353, 354, 356, 380, 382, 385, 388, 392, 395, 399, 400, 469, 403, 406, 407, 471, 200, 203],
            OtherRadarMaps = [203, 311, 312, 315],
            FeebasMap = 219,
            TrophyGardenMap = 287,
            GreatMarshMaps = [504, 505, 506, 507, 508, 509],
        },
        LevelAttribute = 161,
        ShinyCheck = 0x75E50,
        GainExperience = new(0x02248E74, 0xB4C, Overlay: 16),
        ShouldLevelUp = new(0x02076B14, 0x80),
        UseItem = [new(0x02096420, 0x51C), new(0x02096954, 0x5BE)],
        UseBattleItem = new(0x02226A5C, 0x1EC, Overlay: 13),
        FillBattleBag = new(0x02227AC8, 0xE0, Overlay: 13),
    };

    /// <summary>English Diamond, in the printing that everyone has.</summary>
    public static Gen4Layout Diamond { get; } = Platinum with
    {
        GameCode = "ADAE",
        Title = "Pokemon Diamond",
        Version = 10,
        SaveData = 0x021C59C8,
        FieldSystem = 0x021C5A08,
        BattleApplication = 0x020F2D94,
        IconPalettes = 0x020F8074,
        MapHeaders = 0x020EEDBC,
        MapCount = 559,
        SaveBody = 0x214,
        SaveParts = 0x20224,
        RunningMap = 0x64,
        BattleStatus = 0x2408,
        BattleResult = 0x241C,
        BoxesPart = 35,
        Text = "msgdata/msg.narc",
        Species = "poketool/personal/personal.narc",
        Experience = "poketool/personal/growtbl.narc",
        Moves = "poketool/waza/waza_tbl.narc",
        WildEncounters = "fielddata/encountdata/d_enc_data.narc",
        Scripts = "fielddata/script/scr_seq_release.narc",
        Files = new TextFiles(Species: 362, Moves: 588, MoveDescriptions: 587, Items: 344, Abilities: 552, AbilityDescriptions: 554,
            Natures: 190, Types: 565, Areas: 382, SpecialPlaces: 384, TrainerNames: 559),
        Gyms = [new(246, 0), new(315, 1), new(317, 2), new(316, 3), new(318, 4), new(250, 5), new(319, 6), new(320, 7)],
        Scripted =
        [
            new(86, SpecialKind.Egg),
            new(115, SpecialKind.Gift, "From Bebe, after the Champion"),
            new(293, SpecialKind.Egg, "From Riley"),
            new(200, SpecialKind.OneOff, "Only on Fridays"),
            new(300, SpecialKind.OneOff, "In the television, at night"),
            new(356, SpecialKind.OneOff, "At the Hallowed Tower"),
            new(220, SpecialKind.OneOff, Variable: 0x8005, Choice: -1),
            new(319, SpecialKind.OneOff),
            new(316, SpecialKind.OneOff),
            new(265, SpecialKind.OneOff, "After the Champion"),
            new(270, SpecialKind.OneOff, "After the Champion"),
            new(283, SpecialKind.OneOff, "After the Champion"),
            new(321, SpecialKind.OneOff, EventOnly),
            new(274, SpecialKind.OneOff, EventOnly),
            new(510, SpecialKind.OneOff, EventOnly),
        ],
        Starters = (Overlay: 64, Offset: 0x1B88, Map: 311, Level: 5),
        Fossils = (Overlay: null, Offset: 0xF450C, Map: 59, Level: 20),
        Roaming =
        [
            new(481, 50, "After meeting it at Lake Verity", (0x60580, 0x604B6)),
            new(488, 50, "After the Champion", (0x60584, 0x604BE)),
        ],
        Sinnoh = Platinum.Sinnoh! with
        {
            SwarmMaps = [342, 343, 344, 350, 353, 354, 356, 373, 380, 382, 383, 385, 388, 392, 395, 399, 400, 469, 403, 406, 407, 471, 312, 315, 318, 200, 203, 204],
        },
        UnchangedRoaming = (0x604BA, 0x277A),
        TrainerPokemonExtra = 0,
        LevelAttribute = 160,
        ShinyCheck = null,
        GainExperience = new(0x0223A79C, 0xB40, Overlay: 11),
        ShouldLevelUp = new(0x020690E8, 0x80),
        UseItem = [new(0x020842DC, 0x51C), new(0x02084810, 0x5BE)],
        UseBattleItem = new(0x02218C58, 0x1EC, Overlay: 9),
        FillBattleBag = new(0x02219CB4, 0xE0, Overlay: 9),
    };

    /// <summary>English Pearl, which keeps everything where Diamond does.</summary>
    public static Gen4Layout Pearl { get; } = Diamond with
    {
        GameCode = "APAE",
        Title = "Pokemon Pearl",
        Version = 11,
        Species = "poketool/personal_pearl/personal.narc",
        WildEncounters = "fielddata/encountdata/p_enc_data.narc",
        Scripted = [.. Diamond.Scripted.Select(s => s.Variable is null ? s : s with { Variable = 0x8006 })],
        Sinnoh = Diamond.Sinnoh! with { HoneyTreeFile = 5 },
    };

    /// <summary>English HeartGold.</summary>
    public static Gen4Layout HeartGold { get; } = new()
    {
        GameCode = "IPKE",
        Title = "Pokemon HeartGold",
        Version = 7,
        RegionName = "Johto and Kanto",
        SaveData = 0x021D2228,
        FieldSystem = 0x021D4158,
        BattleApplication = 0x020FA484,
        IconPalettes = 0x020FFC10,
        MapHeaders = 0x020F6BE0,
        MapCount = 540,
        SaveBody = 0x10,
        SaveParts = 0x23014,
        SaveBodySize = 0x23000,
        Location = 0x20,
        RunningMap = 0x6C,
        BattleStatus = 0x240C,
        BattleResult = 0x2420,
        PlayerPart = 1,
        PartyPart = 2,
        BagPart = 3,
        FlagsPart = 4,
        BoxesPart = 41,
        PokeBallsPocket = (165 + 50 + 101 + 12 + 40 + 64) * 4,
        PokeBallsPocketSlots = 24,
        VariableCount = 368,
        LeagueStartedFlag = 0xE4,
        GameCompletedFlag = 0x964,
        BoxCount = 18,
        FirstBox = 0,
        BoxSize = 0x1000,
        ChangedBoxes = 0x12004,
        BoxNames = 0x12008,
        PartyExtraSize = 5,
        MapHeader = MapHeaderFormat.Johto,
        Commands = ScriptCommands.Johto,
        Text = "a/0/2/7",
        Species = "a/0/0/2",
        Experience = "a/0/0/3",
        Evolutions = "a/0/3/4",
        LevelUpMoves = "a/0/3/3",
        Moves = "a/0/1/1",
        Trainers = "a/0/5/5",
        TrainerParties = "a/0/5/6",
        WildEncounters = "a/0/3/7",
        Scripts = "a/0/1/2",
        Trades = "a/1/1/2",
        Files = new TextFiles(Species: 237, Moves: 750, MoveDescriptions: 749, Items: 222, Abilities: 720, AbilityDescriptions: 722,
            Natures: 34, Types: 735, Areas: 279, SpecialPlaces: 281, TrainerNames: 729),
        Gyms = [new(20, 0), new(21, 1), new(30, 2), new(31, 3), new(34, 4), new(33, 5), new(32, 6), new(35, 7)],
        EliteFour = [245, 247, 418, 246],
        Champion = 244,
        SecondRegion = new SecondRegion([new(255, 2), new(258, 5), new(254, 1), new(256, 3), new(257, 4), new(253, 0), new(259, 6), new(261, 7)],
            LastTrainer: 260, Badges: 0x23, BeatLastTrainer: 0x131),
        Scripted =
        [
            new(158, SpecialKind.Egg, "From Primo, for the right words", Choice: null),
            new(203, SpecialKind.Gift, "From Bill"),
            new(236, SpecialKind.Gift, "With only one Pokémon in the party"),
            new(252, SpecialKind.Gift, "From the Karate King"),
            new(288, SpecialKind.Gift, "From the Elder"),
            new(536, SpecialKind.Gift, "Game Corner prize", Variable: 0x4002, Choice: 0),
            new(536, SpecialKind.Gift, "Game Corner prize", Variable: 0x4002, Choice: 1),
            new(536, SpecialKind.Gift, "Game Corner prize", Variable: 0x4002, Choice: 2),
            new(382, SpecialKind.Gift, "Game Corner prize", Variable: 0x4002, Choice: null),
            new(505, SpecialKind.Gift, "From Professor Oak, after Red", Variable: 0x8004, Choice: null),
            new(402, SpecialKind.Gift, "From Steven, after Red", Variable: 0x8004, Choice: null),
            new(40, SpecialKind.OneOff),
            new(154, SpecialKind.OneOff, "Only on Fridays"),
            new(88, SpecialKind.OneOff),
            new(248, SpecialKind.OneOff),
            new(340, SpecialKind.OneOff, Variable: 0x400A, Choice: 0),
            new(244, SpecialKind.OneOff, Variable: 0x400A, Choice: 0),
            new(29, SpecialKind.OneOff),
            new(19, SpecialKind.OneOff),
            new(18, SpecialKind.OneOff),
            new(456, SpecialKind.OneOff),
            new(462, SpecialKind.OneOff),
            new(451, SpecialKind.OneOff),
            new(525, SpecialKind.OneOff, "After Red"),
            new(526, SpecialKind.OneOff, "After Red"),
            new(51, SpecialKind.OneOff, EventOnly, Variable: 0x400A, Choice: 0),
        ],
        Starters = (Overlay: null, Offset: 0x108514, Map: 61, Level: 5),
        Fossils = (Overlay: 21, Offset: 0x130, Map: 471, Level: 20),
        TradeMaps = [162, 195, 228, 290, null, 138, null, null, 467, 475, 400, 106, 402],
        Roaming =
        [
            new(243, 40, "After meeting it in the Burned Tower", (0x111F08, 0x111EEE)),
            new(244, 40, "After meeting it in the Burned Tower", (0x111F0C, 0x111EF4)),
            new(380, 35, "After meeting Steven in Vermilion City", (0x111F10, 0x111EFA)),
        ],
        Johto = new JohtoPlaces
        {
            Headbutt = "a/2/5/2",
            Safari = "a/2/3/0",
            SafariMap = 343,
            BugContest = "data/mushi/mushi_encount.bin",
            BugContestMap = 487,
            GrassSwarmMaps = [9, 11, 17, 21, 29, 38, 39, 42, 47, 151, 119, 176, 147],
            SurfingSwarmMaps = [91, 31, 54],
            FishingSwarmMaps = [20, 36, 46, 73],
            MysteryEgg = (Overlay: 1, Offset: 0x1C80E, Map: 157),
            Lent = [(232, 6, "Shuckie, from Kirk"), (101, 7, "Kenya, to deliver to a friend")],
        },
        LevelAttribute = 161,
        GainExperience = new(0x02245898, 0xB50, Overlay: 12),
        ShouldLevelUp = new(0x02070DB4, 0x80),
        UseItem = [new(0x0208FD9C, 0x51C), new(0x020902D0, 0x5DA)],
        UseBattleItem = new(0x02222B8C, 0x1EC, Overlay: 8),
        FillBattleBag = new(0x02223BF4, 0xE0, Overlay: 8),
    };

    /// <summary>English SoulSilver, which keeps everything where HeartGold does.</summary>
    public static Gen4Layout SoulSilver { get; } = HeartGold with
    {
        GameCode = "IPGE",
        Title = "Pokemon SoulSilver",
        Version = 8,
        WildEncounters = "a/1/3/6",
        Scripted =
        [
            .. HeartGold.Scripted.Select(s => (s.Kind, s.Choice, s.Map) switch
            {
                (SpecialKind.OneOff, 0, _) when s.Variable is not null => s with { Choice = 1 },
                (_, 1, 536) => s with { Choice = 3 },
                (_, _, 525) => s with { Map = 524 },
                _ => s,
            }),
        ],
        Roaming = [HeartGold.Roaming[0], HeartGold.Roaming[1], new(381, 35, HeartGold.Roaming[2].Note, (0x111F14, 0x111F00))],
    };

    private const string EventOnly = "Needs something that was only given out at events";
}

/// <summary>The number of each kind of text's file.</summary>
internal sealed record TextFiles(int Species, int Moves, int MoveDescriptions, int Items, int Abilities, int AbilityDescriptions,
    int Natures, int Types, int Areas, int SpecialPlaces, int TrainerNames);
