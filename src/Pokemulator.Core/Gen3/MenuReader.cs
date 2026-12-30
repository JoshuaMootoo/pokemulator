using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen3;

/// <summary>Finds which menu a Gen 3 game has open, what is on it and where the cursor is, so that it can be tapped.</summary>
internal sealed class MenuReader(IGameMemory memory, GameLayout game, MenuLayout layout)
{
    private const int Tile = 8, ScreenWidth = 240, ScreenHeight = 160;
    private const int TaskCount = 16, TaskSize = 40, TaskIsActive = 4, TaskData = 8;
    private const int WindowSize = 12;
    private const int PrinterCount = 32, PrinterSize = 36, PrinterIsActive = 0x1B, PrinterState = 0x1C;

    private readonly byte[] _tasks = new byte[TaskCount * TaskSize];

    /// <summary>Returns null when the game is not waiting for a choice, or is on a menu that cannot be tapped.</summary>
    public OpenMenu? Read()
    {
        if ((memory.ReadU8(layout.PaletteFade + 7) & 0x80) != 0) // The screen is fading in or out.
            return null;
        memory.Read(layout.Tasks, _tasks);
        return ReadBattle() ?? ReadTasks() ?? ReadMessage();
    }

    // Tasks

    private OpenMenu? ReadTasks()
    {
        if (TaskRunning(layout.NamingTask) is not null)
            return ReadKeyboard();
        if (TaskRunning(layout.ChoosePartyMember) is not null)
            return ReadParty();
        if (TaskRunning(layout.BagItemGrid) is not null)
            return ReadBagItemGrid();
        if (TaskRunning(layout.TitleMenu) is { } title)
            return ReadTitleMenu(title);
        if (TaskRunning(layout.ChooseStarter) is { } starter)
            return ReadStarters(starter);
        if (TaskRunning(layout.ForgetMove) is not null)
            return ReadMoveToForget();
        if (TaskRunning(layout.GridMenu) is not null)
            return ReadGrid("Grid", _ => true);
        foreach (uint task in layout.PlainMenus)
        {
            if (TaskRunning(task) is not null)
                return ReadPlainMenu(task);
        }
        foreach (uint task in layout.Lists)
        {
            if (TaskRunning(task) is not null)
                return ReadList(task);
        }

        const int waitingForChoice = 2;
        if (TaskRunning(layout.PcMenu) is { } pc && Data(pc, 0) == waitingForChoice)
            return ReadPlainMenu(layout.PcMenu);

        bool startMenu = TaskRunning(layout.ShowStartMenu) is { } start && Data(start, 0) == 1;
        if (startMenu && IsAt(layout.StartMenuCallback, layout.StartMenuInput))
            return ReadPlainMenu(layout.StartMenuInput);
        if (startMenu || TaskRunning(layout.SaveGame) is not null)
        {
            foreach (uint question in layout.SaveQuestions)
            {
                if (IsAt(layout.SaveCallback, question))
                    return ReadPlainMenu(question);
            }
        }

        const uint hatchState = 2;
        const byte namingQuestion = 10;
        return IsAt(game.Main + 4, layout.HatchEgg) && memory.ReadU8(memory.ReadU32(layout.EggHatch) + hatchState) == namingQuestion
            ? ReadPlainMenu(layout.HatchEgg) : null;
    }

    /// <summary>One choice under another.</summary>
    private OpenMenu? ReadPlainMenu(uint name)
    {
        Span<byte> menu = stackalloc byte[WindowSize];
        memory.Read(layout.Menu, menu);
        int top = menu[1], cursor = (sbyte)menu[2], last = (sbyte)menu[4], height = menu[8];
        if (cursor < 0 || cursor > last || height == 0)
            return null;
        MenuArea window = Window(menu[5]);
        var choices = new MenuChoice[last + 1];
        for (int i = 0; i < choices.Length; i++)
            choices[i] = Choice(i, window with { Top = window.Top + top + i * height, Height = height }, OnLine(i, cursor));
        return new OpenMenu($"Menu {name:X}", choices);
    }

    private OpenMenu? ReadGrid(string name, Func<int, bool> isUsed)
    {
        Span<byte> menu = stackalloc byte[WindowSize];
        memory.Read(layout.Menu, menu);
        int left = menu[0], top = menu[1], cursor = (sbyte)menu[2], last = (sbyte)menu[4], width = menu[7], height = menu[8], columns = menu[9];
        if (cursor < 0 || cursor > last || columns == 0 || width == 0 || height == 0)
            return null;
        MenuArea window = Window(menu[5]);
        var choices = new List<MenuChoice>();
        for (int i = 0; i <= last; i++)
        {
            if (!isUsed(i))
                continue;
            var area = new MenuArea(window.Left + left + i % columns * width, window.Top + top + i / columns * height, width, height);
            choices.Add(Choice(i, area, Towards(i)));
        }
        return new OpenMenu(name, choices);

        GameKeys Towards(int target)
        {
            int down = target / columns - cursor / columns, right = target % columns - cursor % columns;
            // Goes around places with nothing in them, where the cursor cannot stop.
            if (down != 0 && (right == 0 || isUsed(cursor + Math.Sign(down) * columns)))
                return down > 0 ? GameKeys.Down : GameKeys.Up;
            return right switch { > 0 => GameKeys.Right, < 0 => GameKeys.Left, _ => GameKeys.A };
        }
    }

    private OpenMenu? ReadBagItemGrid()
    {
        const uint itemsPointer = 0x820;
        const byte nothing = 14;
        uint items = memory.ReadU32(memory.ReadU32(layout.BagMenu) + itemsPointer);
        return ReadGrid("Bag item", i => memory.ReadU8(items + (uint)i) != nothing);
    }

    /// <summary>A list that can be longer than what is shown.</summary>
    private OpenMenu? ReadList(uint name)
    {
        if (TaskRunning(layout.List) is not { } task)
            return null;
        ReadOnlySpan<byte> list = _tasks.AsSpan(task * TaskSize + TaskData);
        uint items = BinaryPrimitives.ReadUInt32LittleEndian(list);
        int total = Data(task, 6), shown = Data(task, 7), scroll = Data(task, 12), row = Data(task, 13);
        int top = list[20] & 0xF, padding = list[22] >> 3 & 7, font = list[23] & 0x3F;
        int height = padding + font switch { 0 => 12, 1 or 7 => 16, >= 2 and <= 5 => 14, 6 => 16, _ => 8 };
        MenuArea window = Window(list[16]);
        var choices = new List<MenuChoice>();
        for (int i = 0; i < shown && scroll + i < total; i++)
        {
            const uint itemSize = 8;
            const int heading = -3;
            if ((int)memory.ReadU32(items + (uint)(scroll + i) * itemSize + 4) != heading)
                choices.Add(Choice(scroll + i, window with { Top = window.Top + top + i * height, Height = height }, OnLine(scroll + i, scroll + row)));
        }
        if (name == layout.Bag)
        {
            // The arrows beside the pocket's name.
            choices.Add(new MenuChoice(-1, new MenuArea(16, 4, 24, 24), GameKeys.Left, IsLast: true));
            choices.Add(new MenuChoice(-2, new MenuArea(88, 4, 24, 24), GameKeys.Right, IsLast: true));
        }
        return new OpenMenu($"List {name:X}", choices);
    }

    /// <summary>Continue, New Game and Options, before a game has begun.</summary>
    private OpenMenu ReadTitleMenu(int task)
    {
        const int scrolledBy = 32;
        int type = Data(task, 0), cursor = Data(task, 1), count = Data(task, 12);
        int firstWindow = type == 0 ? 0 : 2, up = Data(task, 14) != 0 ? scrolledBy : 0;
        var choices = new List<MenuChoice>();
        for (int i = 0; i < count; i++)
        {
            MenuArea window = Window(firstWindow + i);
            choices.Add(Choice(i, window with { Top = window.Top - up }, OnLine(i, cursor)));
        }
        return new OpenMenu("Title", choices);
    }

    private OpenMenu ReadStarters(int task)
    {
        const int size = 40;
        (int X, int Y)[] balls = [(60, 64), (120, 88), (180, 64)];
        int cursor = Data(task, 0);
        return new OpenMenu("Starters", [.. balls.Select((b, i) => Choice(i, Around(b.X, b.Y, size, size), OnLine(i, cursor, GameKeys.Left, GameKeys.Right)))]);
    }

    /// <summary>The moves a Pokemon knows and the one it wants to learn, to pick which to leave out.</summary>
    private OpenMenu ReadMoveToForget()
    {
        const int moves = 5;
        const uint cursorOffset = 0x40C6;
        int cursor = memory.ReadU8(memory.ReadU32(layout.Summary) + cursorOffset);
        return new OpenMenu("Move to forget", [.. Enumerable.Range(0, moves)
            .Select(i => Choice(i, new MenuArea(80, 32 + i * 16, 160, 16), OnLine(i, cursor)))]);
    }

    // The keyboard

    private OpenMenu? ReadKeyboard()
    {
        const uint stateOffset = 0x1E10, pageOffset = 0x1E22, cursorSpriteOffset = 0x1E23;
        const int waiting = 2, enabled = 1;
        uint screen = memory.ReadU32(layout.NamingScreen);
        if (memory.ReadU8(screen + stateOffset) != waiting || TaskRunning(layout.NamingInput) is not { } input || Data(input, 0) != enabled)
            return null;

        const uint spriteSize = 0x44, spriteData = 0x2E;
        const int rows = 4, keySize = 16, firstX = 38, firstY = 88;
        uint sprite = layout.Sprites + memory.ReadU8(screen + cursorSpriteOffset) * spriteSize + spriteData;
        int x = (short)memory.ReadU16(sprite), y = (short)memory.ReadU16(sprite + 2);
        int[] columns = memory.ReadU8(screen + pageOffset) == 0 ? [0, 22, 44, 66, 88, 110] : [0, 12, 24, 56, 68, 80, 92, 123];

        var choices = new List<MenuChoice>();
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns.Length; column++)
                choices.Add(Choice(row * keySize + column, Around(firstX + columns[column], firstY + row * keySize, 12, keySize), Towards(column, row)));
        }
        // The buttons on the right have keys of their own, which save going there.
        const int page = 100, back = 101, ok = 102, buttonX = 204;
        choices.Add(new MenuChoice(page, Around(buttonX, 86, 48, 24), GameKeys.Select, IsLast: true));
        choices.Add(new MenuChoice(back, Around(buttonX, 116, 48, 24), GameKeys.B, IsLast: true));
        choices.Add(Choice(ok, Around(buttonX, 140, 48, 24), (x, y) == (columns.Length, 2) ? GameKeys.A : GameKeys.Start));
        return new OpenMenu("Keyboard", choices, KeepsTaps: true);

        GameKeys Towards(int column, int row)
        {
            // Sideways first, because passing the buttons on the right can change the row.
            if (x != column)
                return IsShorterBack(x, column, columns.Length + 1) ? GameKeys.Left : GameKeys.Right;
            return y == row ? GameKeys.A : IsShorterBack(y, row, rows) ? GameKeys.Up : GameKeys.Down;
        }
    }

    // The party

    private OpenMenu? ReadParty()
    {
        const int confirm = 6, cancel = 7, slots = 6;
        const byte switching = 8, sharingHp = 10;
        uint menu = layout.PartyMenu;
        bool isSecond = memory.ReadU8(menu + 11) is switching or sharingHp;
        int cursor = (sbyte)memory.ReadU8(menu + (isSecond ? 10u : 9u));
        bool canConfirm = (memory.ReadU8(memory.ReadU32(layout.PartyMenuInternal) + 8) & 1) != 0;

        List<int> order = [];
        for (int i = 0; i < slots; i++)
        {
            const uint flagsOffset = 0x13;
            const byte hasSpecies = 2;
            if ((memory.ReadU8(game.PlayerParty + (uint)(i * Gen3Pokemon.PartySize) + flagsOffset) & hasSpecies) != 0)
                order.Add(i);
        }
        if (canConfirm)
            order.Add(confirm);
        order.Add(cancel);
        int at = order.IndexOf(cursor);
        if (at < 0)
            return null;
        return new OpenMenu(isSecond ? "Party, second" : "Party", [.. order.Select((slot, i) => Choice(slot, AreaOf(slot),
            i == at ? GameKeys.A : IsShorterBack(at, i, order.Count) ? GameKeys.Up : GameKeys.Down))]);

        MenuArea AreaOf(int slot) => slot switch
        {
            cancel => new MenuArea(184, canConfirm ? 144 : 134, 56, canConfirm ? 16 : 26),
            confirm => new MenuArea(184, 128, 56, 16),
            _ => Window(slot),
        };
    }

    // Battles

    private OpenMenu? ReadBattle()
    {
        const byte inBattle = 2;
        if ((memory.ReadU8(game.Main + game.Family.InBattle) & inBattle) == 0)
            return null;

        uint busy = memory.ReadU32(layout.BattleControllersBusy);
        for (int battler = 0; battler < 4; battler++)
        {
            if ((busy >> battler & 1) == 0)
                continue;
            uint controller = memory.ReadU32(layout.BattleControllers + (uint)battler * 4) & ~1u;
            if (layout.ChooseAction.Contains(controller))
                return ReadBattleGrid($"Action {battler}", memory.ReadU8(layout.ActionCursor + (uint)battler), 4, new MenuArea(128, 112, 56, 24));
            if (controller == layout.ChooseMove)
                return ReadBattleGrid($"Move {battler}", memory.ReadU8(layout.MoveCursor + (uint)battler), memory.ReadU8(layout.MoveCount), new MenuArea(8, 112, 72, 24));
            if (controller == layout.ChooseTarget)
                return ReadTargets(battler);
        }
        return busy == 0 ? ReadBattleQuestion() : null;
    }

    private static OpenMenu ReadBattleGrid(string name, int cursor, int count, MenuArea first)
    {
        var choices = new List<MenuChoice>();
        for (int i = 0; i < count; i++)
        {
            var area = first with { Left = first.Left + (i & 1) * first.Width, Top = first.Top + (i >> 1) * first.Height };
            // With three moves the cursor cannot stop at the fourth place, so it goes left or up first.
            GameKeys next = (cursor & ~i & 1) != 0 ? GameKeys.Left : (cursor & ~i & 2) != 0 ? GameKeys.Up
                : (i & ~cursor & 1) != 0 ? GameKeys.Right : (i & ~cursor & 2) != 0 ? GameKeys.Down : GameKeys.A;
            choices.Add(Choice(i, area, next));
        }
        return new OpenMenu(name, choices);
    }

    /// <summary>Which Pokemon to use a move on, in a double battle.</summary>
    private OpenMenu ReadTargets(int battler)
    {
        (int X, int Y)[] places = [(32, 80), (200, 40), (90, 88), (152, 32)]; // By position: ours are even, theirs are odd.
        int cursor = memory.ReadU8(layout.TargetCursor), count = memory.ReadU8(layout.BattlersCount), absent = memory.ReadU8(layout.AbsentBattlers);
        var choices = new List<MenuChoice>();
        for (int i = 0; i < count; i++)
        {
            int position = memory.ReadU8(layout.BattlerPositions + (uint)i);
            if ((absent >> i & 1) == 0 && position < places.Length)
                choices.Add(Choice(i, Around(places[position].X, places[position].Y, 48, 56), i == cursor ? GameKeys.A : GameKeys.Right));
        }
        return new OpenMenu($"Target {battler}", choices);
    }

    private OpenMenu? ReadBattleQuestion()
    {
        const byte askLearn = 0x5A, askStopLearning = 0x5B, ask = 0x67, showLevelUp = 0x6C, askNickname = 0xF3;
        const uint levelUpState = 30, learnState = 31;
        uint script = memory.ReadU32(layout.BattleScript);
        if (script == 0)
            return null;
        byte command = memory.ReadU8(script);
        if (command == showLevelUp)
            return memory.ReadU8(layout.BattleScripting + levelUpState) is 6 or 8 ? Anywhere("Level up") : null;
        uint? state = command switch
        {
            ask or askNickname => layout.BattleCommunication,
            askLearn or askStopLearning => layout.BattleScripting + learnState,
            _ => null,
        };
        if (state is null || memory.ReadU8(state.Value) != 1)
            return null;
        int cursor = memory.ReadU8(layout.BattleCommunication + 1);
        return new OpenMenu($"Question {script:X}", [
            Choice(0, new MenuArea(192, 68, 48, 20), OnLine(0, cursor)),
            Choice(1, new MenuArea(192, 88, 48, 20), OnLine(1, cursor))]);
    }

    // Messages

    private OpenMenu? ReadMessage()
    {
        foreach (uint task in layout.Messages)
        {
            if (TaskRunning(task) is not null)
                return Anywhere("Message");
        }
        Span<byte> printers = stackalloc byte[PrinterCount * PrinterSize];
        memory.Read(layout.TextPrinters, printers);
        for (int i = 0; i < PrinterCount; i++)
        {
            ReadOnlySpan<byte> printer = printers.Slice(i * PrinterSize, PrinterSize);
            const byte waiting = 1, waitingToClear = 2, waitingToScroll = 3;
            if (printer[PrinterIsActive] != 0 && printer[PrinterState] is waiting or waitingToClear or waitingToScroll)
                return Anywhere("Message");
        }
        const byte running = 0, waitingForGame = 2;
        return memory.ReadU8(layout.ScriptStatus) == running && memory.ReadU8(layout.Script + 1) == waitingForGame
            && IsAt(layout.Script + 4, layout.WaitForButton) ? Anywhere("Message") : null;
    }

    private static OpenMenu Anywhere(string name) => new(name, [Choice(0, new MenuArea(0, 0, ScreenWidth, ScreenHeight), GameKeys.A)]);

    // Shared

    private static MenuChoice Choice(int id, MenuArea area, GameKeys next) => new(id, area, next, next == GameKeys.A);

    private static MenuArea Around(int x, int y, int width, int height) => new(x - width / 2, y - height / 2, width, height);

    private static GameKeys OnLine(int target, int cursor, GameKeys back = GameKeys.Up, GameKeys on = GameKeys.Down) =>
        target == cursor ? GameKeys.A : target < cursor ? back : on;

    /// <summary>Whether going back is the shorter way to a place on a line whose ends join up.</summary>
    private static bool IsShorterBack(int from, int to, int count) => (from - to + count) % count < (to - from + count) % count;

    private bool IsAt(uint pointer, uint function) => memory.ReadU32(pointer) == (function | 1);

    /// <summary>The number of the running task with a function, or null.</summary>
    private int? TaskRunning(uint function)
    {
        for (int i = 0; i < TaskCount; i++)
        {
            ReadOnlySpan<byte> task = _tasks.AsSpan(i * TaskSize, TaskSize);
            if (task[TaskIsActive] != 0 && BinaryPrimitives.ReadUInt32LittleEndian(task) == (function | 1))
                return i;
        }
        return null;
    }

    private int Data(int task, int index) => BinaryPrimitives.ReadInt16LittleEndian(_tasks.AsSpan(task * TaskSize + TaskData + index * 2));

    private MenuArea Window(int id)
    {
        Span<byte> window = stackalloc byte[5]; // Background, left, top, width and height, in tiles.
        memory.Read(layout.Windows + (uint)(id * WindowSize), window);
        return new MenuArea(window[1] * Tile, window[2] * Tile, window[3] * Tile, window[4] * Tile);
    }
}
