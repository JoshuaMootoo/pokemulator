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

    // Working RAM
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

    // Offsets inside save block 2
    public const uint PlayerName = 0x00;
    public const int PlayerNameLength = 7;
    public const uint TrainerId = 0x0A;

    // Offsets inside Pokemon storage
    public const uint Boxes = 0x04;
    public const int BoxSlots = 14 * 30;

    // Table shapes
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
}
