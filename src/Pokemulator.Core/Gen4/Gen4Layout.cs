using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen4;

/// <summary>A function in the main program or in an overlay, which only is in memory some of the time.</summary>
internal readonly record struct GameFunction(uint Address, int Size, int? Overlay = null);

/// <summary>A Pokemon given or placed by a map's script. The species and level are read from that script.</summary>
/// <param name="Variable">Where the script first puts the species, when it chooses between several.</param>
internal sealed record ScriptedPokemon(int Map, SpecialKind Kind, string? Note = null, int? Variable = null);

/// <param name="Added">Where a randomiser puts a species and level of its own, from the start of the program.</param>
internal sealed record RoamingPokemon(int Species, int Level, string Note, (int Species, int Level) Added);

/// <param name="BadgeBit">Which bit of the badge case the win fills, or null for the League.</param>
internal sealed record BossTrainer(int Trainer, int? BadgeBit = null);

/// <summary>Where one Gen 4 game keeps what the tracker needs. Addresses are in memory, and paths are inside the ROM.</summary>
internal sealed record Gen4Layout
{
    public required string GameCode { get; init; }
    public required string Title { get; init; }
    public required string RegionName { get; init; }

    // Pointers to the save and to the state of the world outside.
    public required uint SaveData { get; init; }
    public required uint FieldSystem { get; init; }
    public required uint BattleApplication { get; init; }

    public required uint MapHeaders { get; init; }
    public required int MapCount { get; init; }

    // Within the save: the first part, and the list of where the parts are.
    public required uint SaveBody { get; init; }
    public required uint SaveParts { get; init; }

    /// <summary>Within the state of the world outside: whether a map is running.</summary>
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
    public required string SpecialEncounters { get; init; }
    public required string Scripts { get; init; }
    public required string Trades { get; init; }

    public required TextFiles Files { get; init; }

    public required IReadOnlyList<BossTrainer> Gyms { get; init; }
    public required int[] EliteFour { get; init; }
    public required int Champion { get; init; }

    public required IReadOnlyList<ScriptedPokemon> Scripted { get; init; }
    public required (int Overlay, int Offset, int Map, int Level) Starters { get; init; }
    public required (uint Table, int Count, int Map, int Level) Fossils { get; init; }
    public required IReadOnlyList<int> TradeMaps { get; init; }
    public required IReadOnlyList<RoamingPokemon> Roaming { get; init; }
    /// <summary>The first of three files, from the usual finds to the rarest.</summary>
    public required int HoneyTreeFile { get; init; }
    public required IReadOnlyList<int> HoneyTreeMaps { get; init; }
    public required IReadOnlyList<int> SwarmMaps { get; init; }
    public required int FeebasMap { get; init; }
    public required int TrophyGardenMap { get; init; }
    public required IReadOnlyList<int> GreatMarshMaps { get; init; }

    /// <summary>The number this game's code knows a Pokemon's level by.</summary>
    public required byte LevelAttribute { get; init; }
    public required GameFunction GainExperience { get; init; }
    public required GameFunction ShouldLevelUp { get; init; }
    public required IReadOnlyList<GameFunction> UseItem { get; init; }
    public required GameFunction UseBattleItem { get; init; }
    public required GameFunction FillBattleBag { get; init; }

    public static Gen4Layout? For(string gameCode) => 
        new[] { Platinum, Diamond, Pearl }.FirstOrDefault(l => l.GameCode == gameCode);

    /// <summary>English Platinum. Both printings keep everything in the same places.</summary>
    public static Gen4Layout Platinum { get; } = new()
    {
        GameCode = "CPUE",
        Title = "Pokemon Platinum",
        RegionName = "Sinnoh",
        SaveData = 0x021C0794,
        FieldSystem = 0x021C07DC,
        BattleApplication = 0x020EA358,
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
        SpecialEncounters = "arc/encdata_ex.narc",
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
        Fossils = (Table: 0x020EBFFC, Count: 7, Map: 59, Level: 20),
        TradeMaps = [54, 76, 170, 499],
        Roaming =
        [
            new(481, 50, "After meeting it at Lake Verity", (0x1024B0, 0x10248A)),
            new(488, 50, "After the Champion", (0x1024B4, 0x102490)),
            new(144, 60, "After the Champion", (0x1024C4, 0x1024A8)),
            new(145, 60, "After the Champion", (0x1024C0, 0x1024A2)),
            new(146, 60, "After the Champion", (0x1024BC, 0x10249C)),
        ],
        HoneyTreeFile = 2,
        HoneyTreeMaps = [347, 349, 350, 353, 354, 356, 362, 363, 366, 367, 371, 373, 380, 382, 388, 392, 395, 200, 202, 204, 256],
        SwarmMaps = [342, 343, 344, 350, 353, 354, 356, 380, 382, 385, 388, 392, 395, 399, 400, 469, 403, 406, 407, 471, 200, 203],
        FeebasMap = 219,
        TrophyGardenMap = 287,
        GreatMarshMaps = [504, 505, 506, 507, 508, 509],
        LevelAttribute = 161,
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
        SaveData = 0x021C59C8,
        FieldSystem = 0x021C5A08,
        BattleApplication = 0x020F2D94,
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
            new(220, SpecialKind.OneOff, Variable: 0x8005),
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
        Fossils = (Table: 0x020F450C, Count: 7, Map: 59, Level: 20),
        Roaming =
        [
            new(481, 50, "After meeting it at Lake Verity", (0x60580, 0x604B6)),
            new(488, 50, "After the Champion", (0x60584, 0x604BE)),
        ],
        SwarmMaps = [342, 343, 344, 350, 353, 354, 356, 373, 380, 382, 383, 385, 388, 392, 395, 399, 400, 469, 403, 406, 407, 471, 312, 315, 318, 200, 203, 204],
        LevelAttribute = 160,
        GainExperience = new(0x0223A79C, 0xB40, Overlay: 11),
        ShouldLevelUp = new(0x020690E8, 0x80),
        UseItem = [new(0x02085338, 0x51C), new(0x02085854, 0x5BE)],
        UseBattleItem = new(0x02218C58, 0x1EC, Overlay: 9),
        FillBattleBag = new(0x02219CB4, 0xE0, Overlay: 9),
    };

    /// <summary>English Pearl, which keeps everything where Diamond does.</summary>
    public static Gen4Layout Pearl { get; } = Diamond with
    {
        GameCode = "APAE",
        Title = "Pokemon Pearl",
        Species = "poketool/personal_pearl/personal.narc",
        WildEncounters = "fielddata/encountdata/p_enc_data.narc",
        Scripted = [.. Diamond.Scripted.Select(s => s.Variable is null ? s : s with { Variable = 0x8006 })],
        HoneyTreeFile = 5,
    };

    private const string EventOnly = "Needs something that was only given out at events";
}

/// <summary>The number of each kind of text's file.</summary>
internal sealed record TextFiles(int Species, int Moves, int MoveDescriptions, int Items, int Abilities, int AbilityDescriptions,
    int Natures, int Types, int Areas, int SpecialPlaces, int TrainerNames);
