namespace Pokemulator.Core.Gen3;

/// <summary>
/// The English versions of every Gen 3 game. Addresses come from the symbol files of the pret projects, and those
/// inside scripts were checked against the Universal Pokemon Randomizer.
/// </summary>
internal static class GameLayouts
{
    public static readonly GameLayout[] All =
    [
        new()
        {
            Family = GameFamily.Emerald,
            Title = "Pokemon Emerald",
            Code = "BPEE",
            Revisions = [0],
            SpeciesNames = 0x083185C8,
            EvolutionTable = 0x0832531C,
            AreaNames = 0x085A147C,
            Trainers = 0x08310030,
            MoveNames = 0x0831977C,
            TypeNames = 0x0831AE38,
            AbilityNames = 0x0831B6DB,
            AbilityDescriptions = 0x0831BAD4,
            Moves = 0x0831C898,
            NatureStats = 0x0831E818,
            NatureNames = 0x0861CB50,
            ExperienceTables = 0x0831F72C,
            SpeciesInfo = 0x083203CC,
            LevelUpMoves = 0x0832937C,
            MoveDescriptions = 0x0861C524,
            Items = 0x085839A0,
            InGameTrades = 0x08338ED0,
            MapGroups = 0x08486578,
            WildEncounters = 0x08552D48,
            Feebas = 0x08553A78,
            FieldControlsLocked = 0x03000F2C,
            BattleTypeFlags = 0x02022FEC,
            BattleText = 0x02022E2C,
            BattleOutcome = 0x0202433A,
            PlayerParty = 0x020244EC,
            PartyCount = 0x020244E9,
            EnemyParty = 0x02024744,
            MapHeader = 0x02037318,
            Main = 0x030022C0,
            SaveBlock1 = 0x03005D8C,
            SaveBlock2 = 0x03005D90,
            PokemonStorage = 0x03005D94,
            Menus = MenuLayout.Emerald,
            Overworld = 0x08085E5C,
            GainExperience = new(0x0804A32C, 0x9A4),
            UseItem = [new(0x0806BD28, 0x1044)],
            UsePokeBall = new(0x080FE394, 0x74),
            IsStorageFull = 0x0806B8B0,
            UseBattleItem =
            [
                new(0x080FE4B8, 0x94), // StatIncrease
                new(0x080FE590, 0x1C), // Medicine
                new(0x080FE5AC, 0x1C), // SacredAsh
                new(0x080FE5C8, 0x1C), // PPRecovery
                new(0x080FE5E4, 0x6C), // Escape
                new(0x080FE77C, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x085E9125,
            Gifts =
            [
                new(0x085B1DF8, 0), new(0x085B1DFA, 0), new(0x085B1DFC, 0), new(0x081FA076, 0x081FA078),
                new(0x081FA117, 0x081FA119), new(0x081FA1B8, 0x081FA1BA), new(0x081EA783, 0), new(0x08211A44, 0x08211A46),
                new(0x08211AE7, 0x08211AE9), new(0x0822286B, 0x0822286D), new(0x0827005B, 0x0827005D), new(0x0827238D, 0x0827238F),
                new(0x081F56DF, 0x081F56E1), new(0x0827238D, 0x0827238F), new(0x082377B2, 0x082377B4), new(0x082377FF, 0x08237801),
                new(0x0823784C, 0x0823784E), new(0x082339EE, 0x082339F0), new(0x08233A3B, 0x08233A3D), new(0x08238F65, 0x08238F67),
                new(0x0822DA0F, 0x0822DA11), new(0x08239067, 0x08239069), new(0x0823972E, 0x08239730), new(0x0823B040, 0x0823B042),
                new(0x0823B111, 0x0823B113), new(0x08242D29, 0x08242D2B), new(0x08242BA7, 0x08242BAC), new(0x08242BBA, 0x08242BBF),
                new(0x08267FF7, 0x08267FFC), new(0x08267E47, 0x08267E4C), new(0x082691CE, 0x082691D3), new(0x082692F2, 0x082692F7),
                new(0x08242BA7, 0), new(0x08242BBA, 0),
            ],
        },
        new()
        {
            Family = GameFamily.RubySapphire,
            Title = "Pokemon Ruby",
            Code = "AXVE",
            Revisions = [0],
            SpeciesNames = 0x081F716C,
            EvolutionTable = 0x08203B68,
            AreaNames = 0x083E73C4,
            Trainers = 0x081F04FC,
            MoveNames = 0x081F8320,
            TypeNames = 0x081F9870,
            AbilityNames = 0x081FA248,
            AbilityDescriptions = 0x081FA110,
            Moves = 0x081FB12C,
            NatureStats = 0x081FD070,
            NatureNames = 0x083C1004,
            ExperienceTables = 0x081FDF78,
            SpeciesInfo = 0x081FEC18,
            LevelUpMoves = 0x08207BC8,
            MoveDescriptions = 0x083C09D8,
            Items = 0x083C5564,
            InGameTrades = 0x08215AC4,
            MapGroups = 0x08308588,
            WildEncounters = 0x0839D454,
            Feebas = 0x0839DBFC,
            FieldControlsLocked = 0x030006A4,
            BattleTypeFlags = 0x020239F8,
            BattleText = 0x020238CC,
            BattleOutcome = 0x02024D26,
            PlayerParty = 0x03004360,
            PartyCount = 0x03004350,
            EnemyParty = 0x030045C0,
            MapHeader = 0x0202E828,
            Main = 0x03001770,
            SaveBlock1 = 0x02025734,
            SaveBlock2 = 0x02024EA4,
            PokemonStorage = 0x020300A0,
            Overworld = 0x080543A4,
            GainExperience = new(0x08020004, 0x9B0),
            UseItem = [new(0x0803E1B0, 0xFBC)],
            UsePokeBall = new(0x080CA244, 0x50),
            IsStorageFull = 0x0803DD20,
            UseBattleItem =
            [
                new(0x080CA310, 0x84), // StatIncrease
                new(0x080CA3F4, 0x1C), // Medicine
                new(0x080CA42C, 0x1C), // PPRecovery
                new(0x080CA4C8, 0x58), // Escape
                new(0x080CA64C, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x0840EAF4,
            Gifts =
            [
                new(0x083F76C4, 0), new(0x083F76C6, 0), new(0x083F76C8, 0), new(0x0814E79A, 0),
                new(0x08157691, 0x08157693), new(0x081576E4, 0x081576E6), new(0x0815AAAF, 0x0815AAB1), new(0x08163D99, 0x08163D9B),
                new(0x081A05EB, 0x081A05ED), new(0x081518F1, 0x081518F3), new(0x081A05EB, 0x081A05ED), new(0x0815E903, 0x0815E905),
                new(0x0815E921, 0x0815E923), new(0x0815E93F, 0x0815E941), new(0x081A0500, 0x081A0502), new(0x081A051E, 0x081A0520),
                new(0x0815DE26, 0x0815DE28), new(0x0815EFAA, 0x0815EFAC), new(0x0815CB92, 0x0815CB94), new(0x0815F05D, 0x0815F05F),
                new(0x0815F319, 0x0815F31B), new(0x08160BF4, 0x08160BF6), new(0x081342F8, 0),
            ],
        },
        new()
        {
            Family = GameFamily.RubySapphire,
            Title = "Pokemon Ruby",
            Code = "AXVE",
            Revisions = [1, 2],
            SpeciesNames = 0x081F7184,
            EvolutionTable = 0x08203B80,
            AreaNames = 0x083E73E0,
            Trainers = 0x081F0514,
            MoveNames = 0x081F8338,
            TypeNames = 0x081F9888,
            AbilityNames = 0x081FA260,
            AbilityDescriptions = 0x081FA128,
            Moves = 0x081FB144,
            NatureStats = 0x081FD088,
            NatureNames = 0x083C1020,
            ExperienceTables = 0x081FDF90,
            SpeciesInfo = 0x081FEC30,
            LevelUpMoves = 0x08207BE0,
            MoveDescriptions = 0x083C09F4,
            Items = 0x083C5580,
            InGameTrades = 0x08215ADC,
            MapGroups = 0x083085A0,
            WildEncounters = 0x0839D46C,
            Feebas = 0x0839DC14,
            FieldControlsLocked = 0x030006A4,
            BattleTypeFlags = 0x020239F8,
            BattleText = 0x020238CC,
            BattleOutcome = 0x02024D26,
            PlayerParty = 0x03004360,
            PartyCount = 0x03004350,
            EnemyParty = 0x030045C0,
            MapHeader = 0x0202E828,
            Main = 0x03001770,
            SaveBlock1 = 0x02025734,
            SaveBlock2 = 0x02024EA4,
            PokemonStorage = 0x020300A0,
            Overworld = 0x080543C4,
            GainExperience = new(0x08020004, 0x9B0),
            UseItem = [new(0x0803E1B0, 0xFBC)],
            UsePokeBall = new(0x080CA264, 0x50),
            IsStorageFull = 0x0803DD20,
            UseBattleItem =
            [
                new(0x080CA330, 0x84), // StatIncrease
                new(0x080CA414, 0x1C), // Medicine
                new(0x080CA44C, 0x1C), // PPRecovery
                new(0x080CA4E8, 0x58), // Escape
                new(0x080CA66C, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x0840EB10,
            Gifts =
            [
                new(0x083F76E0, 0), new(0x083F76E2, 0), new(0x083F76E4, 0), new(0x0814E7BA, 0),
                new(0x081576B1, 0x081576B3), new(0x08157704, 0x08157706), new(0x0815AACF, 0x0815AAD1), new(0x08163DB9, 0x08163DBB),
                new(0x081A060B, 0x081A060D), new(0x08151911, 0x08151913), new(0x081A060B, 0x081A060D), new(0x0815E923, 0x0815E925),
                new(0x0815E941, 0x0815E943), new(0x0815E95F, 0x0815E961), new(0x081A0520, 0x081A0522), new(0x081A053E, 0x081A0540),
                new(0x0815DE46, 0x0815DE48), new(0x0815EFCA, 0x0815EFCC), new(0x0815CBB2, 0x0815CBB4), new(0x0815F07D, 0x0815F07F),
                new(0x0815F339, 0x0815F33B), new(0x08160C14, 0x08160C16), new(0x08134318, 0),
            ],
        },
        new()
        {
            Family = GameFamily.RubySapphire,
            Title = "Pokemon Sapphire",
            Code = "AXPE",
            Revisions = [0],
            SpeciesNames = 0x081F70FC,
            EvolutionTable = 0x08203AF8,
            AreaNames = 0x083E741C,
            Trainers = 0x081F048C,
            MoveNames = 0x081F82B0,
            TypeNames = 0x081F9800,
            AbilityNames = 0x081FA1D8,
            AbilityDescriptions = 0x081FA0A0,
            Moves = 0x081FB0BC,
            NatureStats = 0x081FD000,
            NatureNames = 0x083C105C,
            ExperienceTables = 0x081FDF08,
            SpeciesInfo = 0x081FEBA8,
            LevelUpMoves = 0x08207B58,
            MoveDescriptions = 0x083C0A30,
            Items = 0x083C55BC,
            InGameTrades = 0x08215A54,
            MapGroups = 0x08308518,
            WildEncounters = 0x0839D29C,
            Feebas = 0x0839DA44,
            FieldControlsLocked = 0x030006A4,
            BattleTypeFlags = 0x020239F8,
            BattleText = 0x020238CC,
            BattleOutcome = 0x02024D26,
            PlayerParty = 0x03004360,
            PartyCount = 0x03004350,
            EnemyParty = 0x030045C0,
            MapHeader = 0x0202E828,
            Main = 0x03001770,
            SaveBlock1 = 0x02025734,
            SaveBlock2 = 0x02024EA4,
            PokemonStorage = 0x020300A0,
            Overworld = 0x080543A8,
            GainExperience = new(0x08020004, 0x9B0),
            UseItem = [new(0x0803E1B0, 0xFBC)],
            UsePokeBall = new(0x080CA244, 0x50),
            IsStorageFull = 0x0803DD20,
            UseBattleItem =
            [
                new(0x080CA310, 0x84), // StatIncrease
                new(0x080CA3F4, 0x1C), // Medicine
                new(0x080CA42C, 0x1C), // PPRecovery
                new(0x080CA4C8, 0x58), // Escape
                new(0x080CA64C, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x0840EB50,
            Gifts =
            [
                new(0x083F771C, 0), new(0x083F771E, 0), new(0x083F7720, 0), new(0x0814E72E, 0),
                new(0x08157621, 0x08157623), new(0x08157674, 0x08157676), new(0x0815AA3F, 0x0815AA41), new(0x08163D29, 0x08163D2B),
                new(0x081A057B, 0x081A057D), new(0x08151885, 0x08151887), new(0x081A057B, 0x081A057D), new(0x0815E893, 0x0815E895),
                new(0x0815E8B1, 0x0815E8B3), new(0x0815E8CF, 0x0815E8D1), new(0x081A0490, 0x081A0492), new(0x081A04AE, 0x081A04B0),
                new(0x0815DDB6, 0x0815DDB8), new(0x0815EF3A, 0x0815EF3C), new(0x0815CB22, 0x0815CB24), new(0x0815EFED, 0x0815EFEF),
                new(0x0815F2A9, 0x0815F2AB), new(0x08160B84, 0x08160B86), new(0x081342FC, 0),
            ],
        },
        new()
        {
            Family = GameFamily.RubySapphire,
            Title = "Pokemon Sapphire",
            Code = "AXPE",
            Revisions = [1, 2],
            SpeciesNames = 0x081F7114,
            EvolutionTable = 0x08203B10,
            AreaNames = 0x083E743C,
            Trainers = 0x081F04A4,
            MoveNames = 0x081F82C8,
            TypeNames = 0x081F9818,
            AbilityNames = 0x081FA1F0,
            AbilityDescriptions = 0x081FA0B8,
            Moves = 0x081FB0D4,
            NatureStats = 0x081FD018,
            NatureNames = 0x083C107C,
            ExperienceTables = 0x081FDF20,
            SpeciesInfo = 0x081FEBC0,
            LevelUpMoves = 0x08207B70,
            MoveDescriptions = 0x083C0A50,
            Items = 0x083C55DC,
            InGameTrades = 0x08215A6C,
            MapGroups = 0x08308530,
            WildEncounters = 0x0839D2B4,
            Feebas = 0x0839DA5C,
            FieldControlsLocked = 0x030006A4,
            BattleTypeFlags = 0x020239F8,
            BattleText = 0x020238CC,
            BattleOutcome = 0x02024D26,
            PlayerParty = 0x03004360,
            PartyCount = 0x03004350,
            EnemyParty = 0x030045C0,
            MapHeader = 0x0202E828,
            Main = 0x03001770,
            SaveBlock1 = 0x02025734,
            SaveBlock2 = 0x02024EA4,
            PokemonStorage = 0x020300A0,
            Overworld = 0x080543C8,
            GainExperience = new(0x08020004, 0x9B0),
            UseItem = [new(0x0803E1B0, 0xFBC)],
            UsePokeBall = new(0x080CA264, 0x50),
            IsStorageFull = 0x0803DD20,
            UseBattleItem =
            [
                new(0x080CA330, 0x84), // StatIncrease
                new(0x080CA414, 0x1C), // Medicine
                new(0x080CA44C, 0x1C), // PPRecovery
                new(0x080CA4E8, 0x58), // Escape
                new(0x080CA66C, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x0840EB70,
            Gifts =
            [
                new(0x083F773C, 0), new(0x083F773E, 0), new(0x083F7740, 0), new(0x0814E74E, 0),
                new(0x08157641, 0x08157643), new(0x08157694, 0x08157696), new(0x0815AA5F, 0x0815AA61), new(0x08163D49, 0x08163D4B),
                new(0x081A059B, 0x081A059D), new(0x081518A5, 0x081518A7), new(0x081A059B, 0x081A059D), new(0x0815E8B3, 0x0815E8B5),
                new(0x0815E8D1, 0x0815E8D3), new(0x0815E8EF, 0x0815E8F1), new(0x081A04B0, 0x081A04B2), new(0x081A04CE, 0x081A04D0),
                new(0x0815DDD6, 0x0815DDD8), new(0x0815EF5A, 0x0815EF5C), new(0x0815CB42, 0x0815CB44), new(0x0815F00D, 0x0815F00F),
                new(0x0815F2C9, 0x0815F2CB), new(0x08160BA4, 0x08160BA6), new(0x0813431C, 0),
            ],
        },
        new()
        {
            Family = GameFamily.FireRedLeafGreen,
            Title = "Pokemon FireRed",
            Code = "BPRE",
            Revisions = [0],
            SpeciesNames = 0x08245EE0,
            EvolutionTable = 0x08259754,
            AreaNames = 0x083F1CAC,
            Trainers = 0x0823EAC8,
            MoveNames = 0x08247094,
            TypeNames = 0x0824F1A0,
            AbilityNames = 0x0824FC40,
            AbilityDescriptions = 0x0824FB08,
            Moves = 0x08250C04,
            NatureStats = 0x08252B48,
            NatureNames = 0x08463E60,
            ExperienceTables = 0x08253AE4,
            SpeciesInfo = 0x08254784,
            LevelUpMoves = 0x0825D7B4,
            MoveDescriptions = 0x084886E8,
            Items = 0x083DB028,
            InGameTrades = 0x0826CF8C,
            MapGroups = 0x083526A8,
            WildEncounters = 0x083C9CB8,
            Feebas = 0,
            FieldControlsLocked = 0x03000F9C,
            BattleTypeFlags = 0x02022B4C,
            BattleText = 0x0202298C,
            BattleOutcome = 0x02023E8A,
            PlayerParty = 0x02024284,
            PartyCount = 0x02024029,
            EnemyParty = 0x0202402C,
            MapHeader = 0x02036DFC,
            Main = 0x030030F0,
            QuestLogState = 0x0203ADFA,
            SaveBlock1 = 0x03005008,
            SaveBlock2 = 0x0300500C,
            PokemonStorage = 0x03005010,
            Overworld = 0x080565B4,
            GainExperience = new(0x08021A68, 0x990),
            UseItem = [new(0x080413E4, 0xFC0), new(0x08042414, 0x7D4)],
            UsePokeBall = new(0x080A1E1C, 0x48),
            IsStorageFull = 0x08040F6C,
            UseBattleItem =
            [
                new(0x080A1E7C, 0x78), // StatBooster
                new(0x080A1FBC, 0x1C), // Medicine
                new(0x080A1FD8, 0x1C), // SacredAsh
                new(0x080A1FF4, 0x1C), // Ether
                new(0x080A2010, 0x56), // PokeDoll
                new(0x080A1E64, 0x18), // PokeFlute
                new(0x080A18B8, 0x20), // BerryPouch
                new(0x080A2194, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x08416631,
            Gifts =
            [
                new(0x08169BB5, 0), new(0x08169D82, 0), new(0x08169DB8, 0), new(0x0816C475, 0x0816C477),
                new(0x0816EC13, 0x0816EC86), new(0x0816EC59, 0x0816EC86), new(0x08163840, 0x08163842), new(0x0816389E, 0x081638A0),
                new(0x081637CC, 0x081637CE), new(0x081631C0, 0x081631C2), new(0x08163B47, 0x08163B49), new(0x0816251E, 0x08162520),
                new(0x08168049, 0x0816804B), new(0x08168156, 0x08168158), new(0x08163CC2, 0x08163CC4), new(0x081652F6, 0x081652FB),
                new(0x0816506B, 0x08165070), new(0x08165195, 0x0816519A), new(0x0816E7F4, 0x0816E7F6), new(0x0816E76A, 0x0816E76C),
                new(0x0816E7AF, 0x0816E7B1), new(0x08161AE1, 0x08161AE3), new(0x0816F7C6, 0x0816F7C8), new(0x0816CC94, 0x0816CCD7),
                new(0x0816CC9F, 0x0816CCEC), new(0x0816CCB5, 0x0816CD16), new(0x0816CCAA, 0x0816CD01), new(0x0816CCC0, 0x0816CD2B),
                new(0x081688CA, 0), new(0x084642FC, 0), new(0x084642F4, 0), new(0x084642F8, 0),
            ],
        },
        new()
        {
            Family = GameFamily.FireRedLeafGreen,
            Title = "Pokemon FireRed",
            Code = "BPRE",
            Revisions = [1],
            SpeciesNames = 0x08245F50,
            EvolutionTable = 0x082597C4,
            AreaNames = 0x083F1D1C,
            Trainers = 0x0823EB38,
            MoveNames = 0x08247104,
            TypeNames = 0x0824F210,
            AbilityNames = 0x0824FCB0,
            AbilityDescriptions = 0x0824FB78,
            Moves = 0x08250C74,
            NatureStats = 0x08252BB8,
            NatureNames = 0x08463EC0,
            ExperienceTables = 0x08253B54,
            SpeciesInfo = 0x082547F4,
            LevelUpMoves = 0x0825D824,
            MoveDescriptions = 0x08488748,
            Items = 0x083DB098,
            InGameTrades = 0x0826CFFC,
            MapGroups = 0x08352718,
            WildEncounters = 0x083C9D28,
            Feebas = 0,
            FieldControlsLocked = 0x03000F9C,
            BattleTypeFlags = 0x02022B4C,
            BattleText = 0x0202298C,
            BattleOutcome = 0x02023E8A,
            PlayerParty = 0x02024284,
            PartyCount = 0x02024029,
            EnemyParty = 0x0202402C,
            MapHeader = 0x02036DFC,
            Main = 0x030030F0,
            QuestLogState = 0x0203ADFA,
            SaveBlock1 = 0x03005008,
            SaveBlock2 = 0x0300500C,
            PokemonStorage = 0x03005010,
            Overworld = 0x080565C8,
            GainExperience = new(0x08021A7C, 0x990),
            UseItem = [new(0x080413F8, 0xFC0), new(0x08042428, 0x7D4)],
            UsePokeBall = new(0x080A1E30, 0x48),
            IsStorageFull = 0x08040F80,
            UseBattleItem =
            [
                new(0x080A1E90, 0x78), // StatBooster
                new(0x080A1FD0, 0x1C), // Medicine
                new(0x080A1FEC, 0x1C), // SacredAsh
                new(0x080A2008, 0x1C), // Ether
                new(0x080A2024, 0x56), // PokeDoll
                new(0x080A1E78, 0x18), // PokeFlute
                new(0x080A18CC, 0x20), // BerryPouch
                new(0x080A21A8, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x084166A1,
            Gifts =
            [
                new(0x08169C2D, 0), new(0x08169DFA, 0), new(0x08169E30, 0), new(0x0816C4ED, 0x0816C4EF),
                new(0x0816EC8B, 0x0816ECFE), new(0x0816ECD1, 0x0816ECFE), new(0x081638B8, 0x081638BA), new(0x08163916, 0x08163918),
                new(0x08163844, 0x08163846), new(0x08163238, 0x0816323A), new(0x08163BBF, 0x08163BC1), new(0x08162596, 0x08162598),
                new(0x081680C1, 0x081680C3), new(0x081681CE, 0x081681D0), new(0x08163D3A, 0x08163D3C), new(0x0816536E, 0x08165373),
                new(0x081650E3, 0x081650E8), new(0x0816520D, 0x08165212), new(0x0816E86C, 0x0816E86E), new(0x0816E7E2, 0x0816E7E4),
                new(0x0816E827, 0x0816E829), new(0x08161B59, 0x08161B5B), new(0x0816F83E, 0x0816F840), new(0x0816CD0C, 0x0816CD4F),
                new(0x0816CD17, 0x0816CD64), new(0x0816CD2D, 0x0816CD8E), new(0x0816CD22, 0x0816CD79), new(0x0816CD38, 0x0816CDA3),
                new(0x08168942, 0), new(0x0846435C, 0), new(0x08464354, 0), new(0x08464358, 0),
            ],
        },
        new()
        {
            Family = GameFamily.FireRedLeafGreen,
            Title = "Pokemon LeafGreen",
            Code = "BPGE",
            Revisions = [0],
            SpeciesNames = 0x08245EBC,
            EvolutionTable = 0x08259734,
            AreaNames = 0x083F1AE8,
            Trainers = 0x0823EAA4,
            MoveNames = 0x08247070,
            TypeNames = 0x0824F17C,
            AbilityNames = 0x0824FC1C,
            AbilityDescriptions = 0x0824FAE4,
            Moves = 0x08250BE0,
            NatureStats = 0x08252B24,
            NatureNames = 0x08463880,
            ExperienceTables = 0x08253AC0,
            SpeciesInfo = 0x08254760,
            LevelUpMoves = 0x0825D794,
            MoveDescriptions = 0x08487FC4,
            Items = 0x083DAE64,
            InGameTrades = 0x0826CF6C,
            MapGroups = 0x08352688,
            WildEncounters = 0x083C9AF4,
            Feebas = 0,
            FieldControlsLocked = 0x03000F9C,
            BattleTypeFlags = 0x02022B4C,
            BattleText = 0x0202298C,
            BattleOutcome = 0x02023E8A,
            PlayerParty = 0x02024284,
            PartyCount = 0x02024029,
            EnemyParty = 0x0202402C,
            MapHeader = 0x02036DFC,
            Main = 0x030030F0,
            QuestLogState = 0x0203ADFA,
            SaveBlock1 = 0x03005008,
            SaveBlock2 = 0x0300500C,
            PokemonStorage = 0x03005010,
            Overworld = 0x080565B4,
            GainExperience = new(0x08021A68, 0x990),
            UseItem = [new(0x080413E4, 0xFC0), new(0x08042414, 0x7D4)],
            UsePokeBall = new(0x080A1DF0, 0x48),
            IsStorageFull = 0x08040F6C,
            UseBattleItem =
            [
                new(0x080A1E50, 0x78), // StatBooster
                new(0x080A1F90, 0x1C), // Medicine
                new(0x080A1FAC, 0x1C), // SacredAsh
                new(0x080A1FC8, 0x1C), // Ether
                new(0x080A1FE4, 0x56), // PokeDoll
                new(0x080A1E38, 0x18), // PokeFlute
                new(0x080A188C, 0x20), // BerryPouch
                new(0x080A2168, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x0841646D,
            Gifts =
            [
                new(0x08169B91, 0), new(0x08169D5E, 0), new(0x08169D94, 0), new(0x0816C451, 0x0816C453),
                new(0x0816EBEF, 0x0816EC62), new(0x0816EC35, 0x0816EC62), new(0x0816381C, 0x0816381E), new(0x0816387A, 0x0816387C),
                new(0x081637A8, 0x081637AA), new(0x0816319C, 0x0816319E), new(0x08163B23, 0x08163B25), new(0x081624FA, 0x081624FC),
                new(0x08168025, 0x08168027), new(0x08168132, 0x08168134), new(0x08163C9E, 0x08163CA0), new(0x081652D2, 0x081652D7),
                new(0x08165047, 0x0816504C), new(0x08165171, 0x08165176), new(0x0816E7D0, 0x0816E7D2), new(0x0816E746, 0x0816E748),
                new(0x0816E78B, 0x0816E78D), new(0x08161ABD, 0x08161ABF), new(0x0816F7A2, 0x0816F7A4), new(0x0816CC70, 0x0816CCB3),
                new(0x0816CC7B, 0x0816CCC8), new(0x0816CCA7, 0x0816CD1C), new(0x0816CC86, 0x0816CCDD), new(0x0816CC9C, 0x0816CD07),
                new(0x081688A6, 0), new(0x08463D1C, 0), new(0x08463D14, 0), new(0x08463D18, 0),
            ],
        },
        new()
        {
            Family = GameFamily.FireRedLeafGreen,
            Title = "Pokemon LeafGreen",
            Code = "BPGE",
            Revisions = [1],
            SpeciesNames = 0x08245F2C,
            EvolutionTable = 0x082597A4,
            AreaNames = 0x083F1B58,
            Trainers = 0x0823EB14,
            MoveNames = 0x082470E0,
            TypeNames = 0x0824F1EC,
            AbilityNames = 0x0824FC8C,
            AbilityDescriptions = 0x0824FB54,
            Moves = 0x08250C50,
            NatureStats = 0x08252B94,
            NatureNames = 0x084638F0,
            ExperienceTables = 0x08253B30,
            SpeciesInfo = 0x082547D0,
            LevelUpMoves = 0x0825D804,
            MoveDescriptions = 0x08488034,
            Items = 0x083DAED4,
            InGameTrades = 0x0826CFDC,
            MapGroups = 0x083526F8,
            WildEncounters = 0x083C9B64,
            Feebas = 0,
            FieldControlsLocked = 0x03000F9C,
            BattleTypeFlags = 0x02022B4C,
            BattleText = 0x0202298C,
            BattleOutcome = 0x02023E8A,
            PlayerParty = 0x02024284,
            PartyCount = 0x02024029,
            EnemyParty = 0x0202402C,
            MapHeader = 0x02036DFC,
            Main = 0x030030F0,
            QuestLogState = 0x0203ADFA,
            SaveBlock1 = 0x03005008,
            SaveBlock2 = 0x0300500C,
            PokemonStorage = 0x03005010,
            Overworld = 0x080565C8,
            GainExperience = new(0x08021A7C, 0x990),
            UseItem = [new(0x080413F8, 0xFC0), new(0x08042428, 0x7D4)],
            UsePokeBall = new(0x080A1E04, 0x48),
            IsStorageFull = 0x08040F80,
            UseBattleItem =
            [
                new(0x080A1E64, 0x78), // StatBooster
                new(0x080A1FA4, 0x1C), // Medicine
                new(0x080A1FC0, 0x1C), // SacredAsh
                new(0x080A1FDC, 0x1C), // Ether
                new(0x080A1FF8, 0x56), // PokeDoll
                new(0x080A1E4C, 0x18), // PokeFlute
                new(0x080A18A0, 0x20), // BerryPouch
                new(0x080A217C, 0xA4), // EnigmaBerry
            ],
            BoxFullMessage = 0x084164DD,
            Gifts =
            [
                new(0x08169C09, 0), new(0x08169DD6, 0), new(0x08169E0C, 0), new(0x0816C4C9, 0x0816C4CB),
                new(0x0816EC67, 0x0816ECDA), new(0x0816ECAD, 0x0816ECDA), new(0x08163894, 0x08163896), new(0x081638F2, 0x081638F4),
                new(0x08163820, 0x08163822), new(0x08163214, 0x08163216), new(0x08163B9B, 0x08163B9D), new(0x08162572, 0x08162574),
                new(0x0816809D, 0x0816809F), new(0x081681AA, 0x081681AC), new(0x08163D16, 0x08163D18), new(0x0816534A, 0x0816534F),
                new(0x081650BF, 0x081650C4), new(0x081651E9, 0x081651EE), new(0x0816E848, 0x0816E84A), new(0x0816E7BE, 0x0816E7C0),
                new(0x0816E803, 0x0816E805), new(0x08161B35, 0x08161B37), new(0x0816F81A, 0x0816F81C), new(0x0816CCE8, 0x0816CD2B),
                new(0x0816CCF3, 0x0816CD40), new(0x0816CD1F, 0x0816CD94), new(0x0816CCFE, 0x0816CD55), new(0x0816CD14, 0x0816CD7F),
                new(0x0816891E, 0), new(0x08463D8C, 0), new(0x08463D84, 0), new(0x08463D88, 0),
            ],
        },
    ];
}
