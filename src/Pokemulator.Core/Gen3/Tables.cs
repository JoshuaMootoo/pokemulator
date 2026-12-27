namespace Pokemulator.Core.Gen3;

/// <summary>The shapes of the ROM tables and save data that all the Gen 3 games share.</summary>
internal static class Tables
{
    // Cartridge header
    public const uint GameCode = 0x080000AC;
    public const uint Revision = 0x080000BC;

    public const int SpeciesCount = 412;
    public const int SpeciesNameLength = 11;
    public const int SpeciesInfoSize = 28;
    public const int EvolutionsPerSpecies = 5;
    public const int EvolutionSize = 8;
    public const int GrowthRates = 8;
    public const int LevelsPerGrowthRate = 101;
    public const int MoveCount = 355;
    public const int MoveNameLength = 13;
    public const int MoveSize = 12;
    public const int TypeCount = 18;
    public const int TypeNameLength = 7;
    public const int AbilityCount = 78;
    public const int AbilityNameLength = 13;
    public const int ItemSize = 44;
    public const int ItemNameLength = 14;
    public const int TrainerSize = 40;
    public const int TrainerNameLength = 12;
    public const int WildEncounterSize = 20;
    public const int InGameTradeSize = 60;
    public const int MapSectionOffset = 0x14;

    // Offsets inside save block 1
    public const uint MapGroup = 0x04;
    public const uint MapNumber = 0x05;

    // Offsets inside save block 2
    public const uint PlayerName = 0x00;
    public const int PlayerNameLength = 7;
    public const uint TrainerId = 0x0A;
    public const uint Options = 0x14;
    public const ushort SetModeOption = 1 << 9;

    // Offsets inside Pokemon storage
    public const uint Boxes = 0x04;
    public const int BoxSlots = 14 * 30;

    public static bool IsRom(uint address) => address is >= 0x08000000 and < 0x0A000000;

    public static bool IsWorkRam(uint address) => address is >= 0x02000000 and < 0x02040000;
}
