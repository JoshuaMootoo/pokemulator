using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen4;

/// <summary>A function in the main program or in an overlay, which only is in memory some of the time.</summary>
internal readonly record struct GameFunction(uint Address, int Size, int? Overlay = null);

/// <summary>A Pokemon given or placed by a map's script. The species and level are read from that script.</summary>
internal sealed record ScriptedPokemon(int Map, SpecialKind Kind, string? Note = null);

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
    public required IReadOnlyList<(int Species, int Level, string Note)> Roaming { get; init; }
    public required IReadOnlyList<int> HoneyTreeMaps { get; init; }
    public required IReadOnlyList<int> SwarmMaps { get; init; }
    public required int FeebasMap { get; init; }
    public required int TrophyGardenMap { get; init; }
    public required IReadOnlyList<int> GreatMarshMaps { get; init; }

    public required GameFunction GainExperience { get; init; }
    public required GameFunction ShouldLevelUp { get; init; }
    public required IReadOnlyList<GameFunction> UseItem { get; init; }
    public required GameFunction UseBattleItem { get; init; }
    public required GameFunction FillBattleBag { get; init; }
    public required GameFunction CanRepeatLastItem { get; init; }

    public static Gen4Layout? For(string gameCode) => gameCode == Platinum.GameCode ? Platinum : null;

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
            (481, 50, "After meeting it at Lake Verity"),
            (488, 50, "After the Champion"),
            (144, 60, "After the Champion"),
            (145, 60, "After the Champion"),
            (146, 60, "After the Champion"),
        ],
        HoneyTreeMaps = [347, 349, 350, 353, 354, 356, 362, 363, 366, 367, 371, 373, 380, 382, 388, 392, 395, 200, 202, 204, 256],
        SwarmMaps = [342, 343, 344, 350, 353, 354, 356, 380, 382, 385, 388, 392, 395, 399, 400, 469, 403, 406, 407, 471, 200, 203],
        FeebasMap = 219,
        TrophyGardenMap = 287,
        GreatMarshMaps = [504, 505, 506, 507, 508, 509],
        GainExperience = new(0x02248E74, 0xB4C, Overlay: 16),
        ShouldLevelUp = new(0x02076B14, 0x80),
        UseItem = [new(0x02096420, 0x51C), new(0x02096954, 0x5BE)],
        UseBattleItem = new(0x02226A5C, 0x1EC, Overlay: 13),
        FillBattleBag = new(0x02227AC8, 0xE0, Overlay: 13),
        CanRepeatLastItem = new(0x02227A4C, 0x2E, Overlay: 13),
    };

    private const string EventOnly = "Needs something that was only given out at events";
}

/// <summary>The number of each kind of text's file.</summary>
internal sealed record TextFiles(int Species, int Moves, int MoveDescriptions, int Items, int Abilities, int AbilityDescriptions,
    int Natures, int Types, int Areas, int SpecialPlaces, int TrainerNames);
