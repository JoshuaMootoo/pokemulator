using Pokemulator.Core.Games;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

/// <summary>
/// Pokemon Unbound, a ROM hack of FireRed built on the public Complete Fire Red Upgrade engine. The working RAM is
/// FireRed's, but Pokemon are not encrypted, the PC is packed and most tables have moved. The engine leaves a pointer to
/// each moved table in the place FireRed's code looks for it, so those are followed when the ROM loads.
/// </summary>
internal static class UnboundLayout
{
    private const string Code = "BPRE";
    private const int FrozenHeights = 88;

    // Variables the engine adds to FireRed's.
    private const uint ExtraVariables = 0x0203B374;
    private const int FirstExtraVariable = 0x5000;

    // The names of the boxes that the engine adds come before the original fourteen, in reverse.
    private const uint FirstBoxName = 0x02031658;
    private const int OriginalBoxes = 14;

    private const uint NightEncountersPointer = 0x08A15668;

    private static readonly GameFamily Family = new()
    {
        RegionName = "Borrius",
        Sizes = new TableSizes
        {
            Species = 1294,
            EvolutionsPerSpecies = 16,
            LevelsPerGrowthRate = 256,
            Moves = 923,
            Types = 24,
            Abilities = 256,
            AbilityNameLength = 17,
            WideLevelUpMoves = true,
        },
        PokemonFormat = new PokemonFormat(Encrypted: false, SpeciesCount: 1294, ShinyValues: 16),
        MovesHaveCategories = true,
        HasHiddenAbilities = true,
        FirstArea = 88,
        EndOfAreas = 197,
        AreaEntrySize = 4,
        AreaNamePointer = 0,
        ItemCount = 729,
        SaveMoves = true,
        PokeBallsPocketSlots = 50,
        Flags = 0xEE0,
        FirstBadgeFlag = 0x820,
        GameClearFlag = 0x82C,
        RaidBattleFlag = 0x2FE,
        InBattle = 0x439,
        BattleTypes = ReadBattleTypes,
        // The Battle Frontier, Battle Mine, Battle Tower and Battle Circus.
        LendsPokemon = (area, _, _) => area is 167 or 178 or 179 or 180,

        // Mirskle, Vega, Alice, Mel, Galavan, Big Mo, Tessy, Benjamin and Jax. The game's own level cap treats the
        // League as one, so the Champion stands in for the Elite Four too. These are the Difficult teams, the game's
        // first setting. The others are Vanilla, Expert and Insane.
        Bosses = [[6], [415], [20], [416], [418], [419], [417], [420], [414], [414]],
        BossesOnOtherDifficulties =
        [
            [[719], [722], [725], [728], [731], [737], [734], [740], [716], [716]],
            [[720], [723], [726], [729], [732], [738], [735], [741], [717], [717]],
            [[721], [724], [727], [730], [733], [739], [736], [742], [718], [718]],
        ],
        Gifts = [],
        TradeAreas = [],
    };

    /// <summary>Returns null when the loaded game is something else.</summary>
    public static GameLayout? TryCreate(IGameMemory memory)
    {
        GameLayout original = GameLayouts.All.Single(l => l.Code == Code && l.Revisions.Contains((byte)0));
        GameLayout layout = original with
        {
            Family = Family,
            Title = "Pokemon Unbound",
            SpeciesNames = memory.ReadU32(0x08000144),
            MoveNames = memory.ReadU32(0x08000148),
            SpeciesInfo = memory.ReadU32(0x080001BC),
            AbilityNames = memory.ReadU32(0x080001C0),
            AbilityDescriptions = memory.ReadU32(0x080001C4),
            Items = memory.ReadU32(0x080001C8),
            Moves = memory.ReadU32(0x080001CC),
            EvolutionTable = memory.ReadU32(0x08042F6C),
            LevelUpMoves = memory.ReadU32(0x0803EA7C),
            ExperienceTables = memory.ReadU32(0x0803E828),
            WildEncounters = memory.ReadU32(0x08082990),
            TypeNames = memory.ReadU32(0x080D8510),
            MoveDescriptions = memory.ReadU32(0x080E5440),
            MapGroups = memory.ReadU32(0x0805524C),
            MapGroupKey = 0x00B749DE,
            NightEncounters = memory.ReadU32(NightEncountersPointer) is var night && Tables.IsRom(night) ? night : 0,
            Difficulty = Variable(0x50DF),
            OwnRules = new OwnRules(
                LevelCap: new(0x08A10474, [0xB5F7, 0x20B7]),
                CapIsOff: [new(0x089E15CC, [0xD00C]), new(0x08A0461E, [0xD003])], // Experience, then Rare Candies
                CatchingIsBlocked: new(0x089C9494, [0xB510, 0x4807]),
                ItemsInTrainerBattles: Variable(0x50E6)),
            PokeBalls = 0x0203C354,
            PackedBoxes =
            [
                .. Enumerable.Range(0, 19).Select(box => 0x02029318 + (uint)(box * 30 * Gen3Pokemon.PackedSize)),
                0x0203CB44, 0x0203D210, 0x0203D8DC, 0x02027434, 0x02027B00, 0x02024638,
            ],
            PackedBoxNames =
            [
                .. Enumerable.Range(0, OriginalBoxes).Select(box => FirstBoxName + (uint)(box * Tables.BoxNameLength)),
                .. Enumerable.Range(1, 11).Select(box => FirstBoxName - (uint)(box * Tables.BoxNameLength)),
            ],
            QuestLogState = 0,
            Gifts = [],

            // The engine replaces the functions that the enforcer knows how to change.
            GainExperience = default,
            UseItem = [],
            UsePokeBall = default,
            UseBattleItem = [],
        };
        return Tables.IsRom(layout.SpeciesNames) && layout.HasSpeciesNames(memory) && IsBorrius(memory, layout) ? layout : null;
    }

    /// <summary>Other hacks use the same engine, but not the same region.</summary>
    private static bool IsBorrius(IGameMemory memory, GameLayout layout)
    {
        uint address = memory.ReadU32(layout.AreaNames + (uint)((FrozenHeights - Family.FirstArea) * Family.AreaEntrySize));
        Span<byte> name = stackalloc byte[16];
        if (!Tables.IsRom(address))
            return false;
        memory.Read(address, name);
        return Gen3Text.Decode(name) == "Frozen Heights";
    }

    private static uint Variable(int id) => ExtraVariables + (uint)(id - FirstExtraVariable) * 2;

    private static BattleTypes ReadBattleTypes(uint raw)
    {
        const uint sharedFlags = 0x1FFF, ghost = 1 << 15;
        const uint lessons = 1 << 16, trainerTower = 1 << 19, ringChallenge = 1 << 23, mockBattle = 1 << 24, sands = 1 << 25, circus = 1 << 26;
        var types = (BattleTypes)(raw & sharedFlags);
        if ((raw & ghost) != 0)
            types |= BattleTypes.Ghost;
        if ((raw & (lessons | trainerTower | ringChallenge | mockBattle | sands | circus)) != 0)
            types |= BattleTypes.OtherExhibition;
        return types;
    }
}
