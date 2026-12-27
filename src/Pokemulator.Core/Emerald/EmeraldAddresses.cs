namespace Pokemulator.Core.Emerald;

/// <summary>
/// Where Pokemon Emerald (USA, BPEE revision 0) keeps the data the tracker needs.
/// Other languages, revisions and games lay memory out differently and need their own table.
/// </summary>
internal static class EmeraldAddresses
{
    // Cartridge header
    public const uint GameCode = 0x080000AC;
    public const uint Revision = 0x080000BC;

    // Fixed tables in the ROM
    public const uint SpeciesNames = 0x083185C8;
    public const uint EvolutionTable = 0x0832531C;
    public const uint RegionMapEntries = 0x085A147C;
    public const uint OverworldCallback = 0x08085E5C | 1; // Thumb function pointers have bit 0 set.

    public const uint Trainers = 0x08310030;
    public const uint MoveNames = 0x0831977C;
    public const uint TypeNames = 0x0831AE38;
    public const uint AbilityNames = 0x0831B6DB;
    public const uint AbilityDescriptions = 0x0831BAD4;
    public const uint Moves = 0x0831C898;
    public const uint NatureStats = 0x0831E818;
    public const uint ExperienceTables = 0x0831F72C;
    public const uint SpeciesInfo = 0x083203CC;
    public const uint LevelUpMoves = 0x0832937C;
    public const uint InGameTrades = 0x08338ED0;
    public const uint MapGroups = 0x08486578;
    public const uint WildEncounters = 0x08552D48;
    public const uint Feebas = 0x08553A78;
    public const uint Items = 0x085839A0;
    public const uint Starters = 0x085B1DF8;
    public const uint MoveDescriptions = 0x0861C524;
    public const uint NatureNames = 0x0861CB50;

    // Working RAM
    public const uint FieldControlsLocked = 0x03000F2C;
    public const uint BattleTypeFlags = 0x02022FEC;
    public const uint BattleOutcome = 0x0202433A;
    public const uint PlayerParty = 0x020244EC;
    public const uint EnemyParty = 0x02024744;
    public const uint MapHeaderSection = 0x02037318 + 0x14;
    public const uint MainCallback2 = 0x030022C0 + 0x004;
    public const uint MainInBattle = 0x030022C0 + 0x439; // Bit 1

    // The game moves its save blocks around, so these hold pointers to them.
    public const uint SaveBlock1Pointer = 0x03005D8C;
    public const uint SaveBlock2Pointer = 0x03005D90;
    public const uint PokemonStoragePointer = 0x03005D94;

    // Offsets inside save block 1
    public const uint MapGroup = 0x04;
    public const uint MapNumber = 0x05;
    public const uint PokeBallsPocket = 0x650;
    public const int PokeBallsPocketSlots = 16;
    public const uint Flags = 0x1270;
    public const int FirstBadgeFlag = 0x867;
    public const int GameClearFlag = 0x864;
    public const int FirstEliteFourFlag = 0x4FB;

    // Offsets inside save block 2
    public const uint PlayerName = 0x00;
    public const int PlayerNameLength = 7;
    public const uint TrainerId = 0x0A;
    public const uint Options = 0x14;
    public const ushort SetModeOption = 1 << 9;

    // Offsets inside Pokemon storage
    public const uint Boxes = 0x04;
    public const int BoxSlots = 14 * 30;

    // Table shapes
    public const int TrainerSize = 40;
    public const int TrainerNameLength = 12;
    public const int MoveCount = 355;
    public const int MoveNameLength = 13;
    public const int MoveSize = 12;
    public const int TypeCount = 18;
    public const int TypeNameLength = 7;
    public const int AbilityCount = 78;
    public const int AbilityNameLength = 13;
    public const int SpeciesInfoSize = 28;
    public const int GrowthRates = 8;
    public const int LevelsPerGrowthRate = 101;
    public const int ItemCount = 377;
    public const int ItemSize = 44;
    public const int ItemNameLength = 14;
    public const int WildEncounterSize = 20;
    public const int InGameTradeSize = 60;
    public const int MapSectionOffset = 0x14;
    public const int SpeciesCount = 412;
    public const int SpeciesNameLength = 11;
    public const int EvolutionsPerSpecies = 5;
    public const int EvolutionSize = 8;
    public const int AreaCount = 213;
    public const int AreaEntrySize = 8;
    public const int BattleFrontierArea = 0x3A;

    /// <summary>Battle Tents, which lend you Pokemon. Pairs of map group and map number.</summary>
    public static bool IsBattleTent(int group, int number) => (group, number) switch
    {
        (5, >= 1 and <= 3) => true, // Fallarbor
        (6, >= 0 and <= 2) => true, // Verdanturf
        (9, >= 2 and <= 4) => true, // Slateport
        _ => false,
    };

    /// <summary>The game calls every dive spot "Underwater". This is the route above each one.</summary>
    public static int? RouteAbove(int area) => area switch
    {
        50 => 124,
        51 => 126,
        52 => 127,
        53 => 128,
        206 => 105,
        207 => 125,
        208 => 129,
        _ => null,
    };
}
