namespace Pokemulator.Core.Gen3;

/// <summary>The shapes of the ROM tables and save data that all the Gen 3 games and their hacks share.</summary>
internal static class Tables
{
    // Cartridge header
    public const uint GameCode = 0x080000AC;
    public const uint Revision = 0x080000BC;

    public const int SpeciesNameLength = 11;
    public const int SpeciesInfoSize = 28;
    public const int EvolutionSize = 8;
    public const int GrowthRates = 8;
    public const int MoveNameLength = 13;
    public const int MoveSize = 12;
    public const int TypeNameLength = 7;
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
    public const uint SavedParty = 0x238; // In Ruby, Sapphire and Emerald.

    // Offsets inside save block 2
    public const uint PlayerName = 0x00;
    public const int PlayerNameLength = 7;
    public const uint TrainerId = 0x0A;
    public const uint Options = 0x14;
    public const ushort SetModeOption = 1 << 9;

    // Offsets inside Pokemon storage
    public const uint Boxes = 0x04;
    public const int BoxCount = 14;
    public const int SlotsPerBox = 30;
    public const uint BoxNames = Boxes + BoxCount * SlotsPerBox * Gen3Pokemon.BoxSize;
    public const int BoxNameLength = 9;

    // The items that are mail. The letter itself is kept elsewhere, so the PC does not take a Pokemon holding one.
    public const int FirstMail = 121;
    public const int LastMail = 132;

    public static bool IsRom(uint address) => address is >= 0x08000000 and < 0x0A000000;

    public static bool IsWorkRam(uint address) => address is >= 0x02000000 and < 0x02040000;
}

/// <summary>The sizes that ROM hacks change to fit more in. The defaults are the original games'.</summary>
internal sealed record TableSizes
{
    public int Species { get; init; } = 412;
    public int EvolutionsPerSpecies { get; init; } = 5;
    public int LevelsPerGrowthRate { get; init; } = 101;
    public int Moves { get; init; } = 355;
    public int Types { get; init; } = 18;
    public int Abilities { get; init; } = 78;
    public int AbilityNameLength { get; init; } = 13;

    /// <summary>Level-up moves take three bytes instead of two, to allow more than 511 moves.</summary>
    public bool WideLevelUpMoves { get; init; }
}
