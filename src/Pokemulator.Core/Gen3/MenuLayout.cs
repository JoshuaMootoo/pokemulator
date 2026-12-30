namespace Pokemulator.Core.Gen3;

/// <summary>
/// Where one version of a game keeps its menus, for tapping them. The game runs each menu with a task or callback of its
/// own, and which of those is running tells which menu is open.
/// </summary>
internal sealed record MenuLayout
{
    // Working RAM
    public required uint Tasks { get; init; }
    public required uint Windows { get; init; }
    public required uint Sprites { get; init; }
    public required uint TextPrinters { get; init; }
    public required uint PaletteFade { get; init; }

    /// <summary>The cursor and size of the plain menu most others are made with.</summary>
    public required uint Menu { get; init; }
    public required uint StartMenuCallback { get; init; }
    public required uint SaveCallback { get; init; }
    public required uint ScriptStatus { get; init; }
    public required uint Script { get; init; }
    public required uint NamingScreen { get; init; }
    public required uint PartyMenu { get; init; }
    public required uint PartyMenuInternal { get; init; }
    public required uint BagMenu { get; init; }
    public required uint EggHatch { get; init; }
    public required uint Summary { get; init; }
    public required uint BattleControllers { get; init; }
    public required uint BattleControllersBusy { get; init; }
    public required uint BattlerPositions { get; init; }
    public required uint BattlersCount { get; init; }
    public required uint AbsentBattlers { get; init; }
    public required uint ActionCursor { get; init; }
    public required uint MoveCursor { get; init; }
    public required uint TargetCursor { get; init; }
    public required uint MoveCount { get; init; }
    public required uint BattleScript { get; init; }
    public required uint BattleCommunication { get; init; }
    public required uint BattleScripting { get; init; }

    // Tasks that are waiting for a choice on the plain menu, on a grid of the same, or on a list that scrolls.
    public required uint[] PlainMenus { get; init; }
    public required uint GridMenu { get; init; }
    public required uint[] Lists { get; init; }

    /// <summary>Tasks that wait for A after a message.</summary>
    public required uint[] Messages { get; init; }

    // Other tasks
    public required uint ShowStartMenu { get; init; }
    public required uint SaveGame { get; init; }
    public required uint PcMenu { get; init; }
    public required uint NamingTask { get; init; }
    public required uint NamingInput { get; init; }
    public required uint ChoosePartyMember { get; init; }
    public required uint List { get; init; }
    public required uint Bag { get; init; }
    public required uint BagItemGrid { get; init; }
    public required uint TitleMenu { get; init; }
    public required uint ChooseStarter { get; init; }
    public required uint ForgetMove { get; init; }

    // Callbacks
    public required uint StartMenuInput { get; init; }
    public required uint[] SaveQuestions { get; init; }
    public required uint WaitForButton { get; init; }
    public required uint HatchEgg { get; init; }
    public required uint[] ChooseAction { get; init; }
    public required uint ChooseMove { get; init; }
    public required uint ChooseTarget { get; init; }

    public static readonly MenuLayout Emerald = new()
    {
        Tasks = 0x03005E00,
        Windows = 0x02020004,
        Sprites = 0x02020630,
        TextPrinters = 0x020201B0,
        PaletteFade = 0x02037FD4,
        Menu = 0x0203CD90,
        StartMenuCallback = 0x03005DF4,
        SaveCallback = 0x0203761C,
        ScriptStatus = 0x03000E38,
        Script = 0x03000E40,
        NamingScreen = 0x02039F94,
        PartyMenu = 0x0203CEC8,
        PartyMenuInternal = 0x0203CEC4,
        BagMenu = 0x0203CE54,
        EggHatch = 0x03000DE0,
        BattleControllers = 0x03005D60,
        BattleControllersBusy = 0x02024068,
        BattlerPositions = 0x02024076,
        BattlersCount = 0x0202406C,
        AbsentBattlers = 0x02024210,
        ActionCursor = 0x020244AC,
        MoveCursor = 0x020244B0,
        TargetCursor = 0x03005D74,
        MoveCount = 0x03005D78,
        BattleScript = 0x02024214,
        BattleCommunication = 0x02024332,
        BattleScripting = 0x02024474,
        PlainMenus =
        [
            0x080E2058, // Task_HandleMultichoiceInput
            0x080E215C, // Task_HandleYesNoInput
            0x08121FDC, // Task_CallYesOrNoCallback
            0x081B3730, // Task_HandleSelectionMenuInput
            0x081B1708, // Task_HandleCancelChooseMonYesNoInput
            0x081B227C, // Task_HandleCancelParticipationYesNoInput
            0x081B43DC, // Task_HandleSwitchItemsYesNoInput
            0x081B48DC, // Task_HandleTossHeldItemYesNoInput
            0x081B4BA0, // Task_HandleSendMailToPCYesNoInput
            0x081B4C94, // Task_HandleLoseMailMessageYesNoInput
            0x081B56D8, // Task_HandleFieldMoveExitAreaYesNoInput
            0x081B6AB4, // Task_HandleWhichMoveInput
            0x081B7028, // Task_HandleReplaceMoveYesNoInput
            0x081B72C8, // Task_HandleStopLearningMoveYesNoInput
            0x081B82D4, // Task_HandleSwitchItemsFromBagYesNoInput
            0x081ACC04, // Task_ItemContext_SingleRow
            0x0816AF98, // PlayerPCProcessMenuInput
            0x0816B248, // ItemStorageMenuProcessInput
            0x0816B82C, // Mailbox_MailOptionsProcessInput
            0x0816B9D8, // Mailbox_HandleConfirmMoveToBag
            0x080DFB88, // Task_ShopMenu
            0x08030E38, // Task_NewGameBirchSpeech_ChooseGender
            0x08031188, // Task_NewGameBirchSpeech_ProcessNameYesNoMenu
            0x08134400, // Task_HandleConfirmStarterInput
            0x08134E30, // Task_SetClock_HandleConfirmInput
            0x081369E0, // Task_HandlePokeblockActionsInput
        ],
        GridMenu = 0x080E2308,
        Lists =
        [
            0x081ABD28, // Task_BagMenu_HandleInput
            0x081AC3C0, // Task_HandleSwappingItemsInput
            0x080E0AC8, // Task_BuyMenu
            0x0816B674, // Mailbox_ProcessInput
            0x0816C30C, // ItemStorage_ProcessInput
            0x0816C4FC, // ItemStorage_ProcessItemSwapInput
            0x0813A4EC, // ScrollableMultichoice_ProcessInput
            0x08071204, // Task_HandleDaycareLevelMenuInput
            0x081365C8, // Task_HandlePokeblockMenuInput
        ],
        Messages =
        [
            0x08031040, // Task_NewGameBirchSpeech_WaitPressBeforeNameChoice
            0x081B57B4, // Task_CancelAfterAorBPress
            0x081B6F98, // Task_LearnNextMoveOrClosePartyMenu
            0x081B75D4, // Task_DisplayLevelUpStatsPg1
            0x081B7634, // Task_DisplayLevelUpStatsPg2
            0x081B7704, // Task_TryLearnNewMoves
            0x081B87E8, // Task_ContinueChoosingHalfParty
            0x081AD150, // Task_RemoveItemFromBag
            0x081AD350, // HandleErrorMessage
            0x081AD9C0, // WaitAfterItemSell
            0x081ADC0C, // WaitDepositErrorMessage
            0x080E100C, // Task_ReturnToItemListAfterItemPurchase
            0x080E1078, // Task_ReturnToItemListAfterDecorationPurchase
            0x0816CB04, // ItemStorage_HandleRemoveItem
            0x0816CB74, // ItemStorage_HandleErrorMessageInput
            0x080C0088, // Task_HandleCaughtMonPageInput
        ],
        ShowStartMenu = 0x0809FA34,
        SaveGame = 0x0809FFD0,
        PcMenu = 0x080C7268,
        NamingTask = 0x080E31B0,
        NamingInput = 0x080E465C,
        ChoosePartyMember = 0x081B1370,
        List = 0x081AE458,
        Bag = 0x081ABD28,
        BagItemGrid = 0x081ACC78,
        TitleMenu = 0x0803024C,
        ChooseStarter = 0x0813425C,
        ForgetMove = 0x081C174C,
        Summary = 0x0203CF1C,
        StartMenuInput = 0x0809FAC4,
        SaveQuestions = [0x080A0108, 0x080A01EC, 0x080A03A4],
        WaitForButton = 0x0809AC98,
        HatchEgg = 0x08071A94,
        ChooseAction = [0x08057588, 0x081593D8], // The second is the Safari Zone's.
        ChooseMove = 0x08057BFC,
        ChooseTarget = 0x08057824,
    };
}
