using System.Buffers.Binary;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;
using Pokemulator.Core.Input;

namespace Pokemulator.Tests;

public class TouchMenuTests
{
    private static readonly GameLayout Version = GameLayouts.All.First(g => g.Family == GameFamily.Emerald);

    [Fact]
    public void TapMovesTheCursorAndPressesA()
    {
        var game = new FakeMenu(rows: 5);

        game.Tapper.Tap(new ScreenPoint(10, 35));
        game.Run(60);

        Assert.Equal([3], game.Chosen);
    }

    [Fact]
    public void TapBesideTheMenuDoesNothing()
    {
        var game = new FakeMenu(rows: 5);

        game.Tapper.Tap(new ScreenPoint(200, 35));
        game.Run(60);

        Assert.Empty(game.Chosen);
        Assert.Equal(0, game.Cursor);
    }

    [Fact]
    public void ButtonsCallOffATap()
    {
        var game = new FakeMenu(rows: 5);

        game.Tapper.Tap(new ScreenPoint(10, 45));
        game.Run(3);
        game.Run(2, GameKeys.B);
        game.Run(60);

        Assert.Empty(game.Chosen);
    }

    [Fact]
    public void NothingIsPressedInAMenuThatOpensMeanwhile()
    {
        var game = new FakeMenu(rows: 5);

        game.Tapper.Tap(new ScreenPoint(10, 45));
        game.Run(6);
        game.Name = "Another";
        int cursor = game.Cursor;
        game.Run(60);

        Assert.Empty(game.Chosen);
        Assert.InRange(game.Cursor, cursor, cursor + 1);
    }

    [Fact]
    public void WaitsWhileTheMenuIsAwayForAMoment()
    {
        var game = new FakeMenu(rows: 5);

        game.Tapper.Tap(new ScreenPoint(10, 25));
        game.Run(5);
        game.IsOpen = false;
        game.Run(40);
        game.IsOpen = true;
        game.Run(40);

        Assert.Equal([2], game.Chosen);
    }

    [Fact]
    public void KeyboardTypesQuickTapsInOrder()
    {
        var game = new FakeMenu(rows: 5, keepsTaps: true);

        foreach (int row in (int[])[4, 0, 2, 2])
            game.Tapper.Tap(new ScreenPoint(10, row * 10 + 5));
        game.Run(200);

        Assert.Equal([4, 0, 2, 2], game.Chosen);
    }

    [Fact]
    public void OtherMenusOnlyKeepTheLastTap()
    {
        var game = new FakeMenu(rows: 5);

        game.Tapper.Tap(new ScreenPoint(10, 45));
        game.Tapper.Tap(new ScreenPoint(10, 15));
        game.Run(60);

        Assert.Equal([1], game.Chosen);
    }

    [Theory]
    [InlineData(4, 0, GameKeys.A)]
    [InlineData(4, 3, GameKeys.Right)]
    [InlineData(3, 2, GameKeys.Down)]
    public void ReadsTheMovesInABattle(int moves, int tapped, GameKeys expected)
    {
        Emerald game = InBattle(MenuLayout.Emerald.ChooseMove);
        game.Write8(MenuLayout.Emerald.MoveCount, (byte)moves);

        OpenMenu menu = game.Menu!;

        Assert.Equal(moves, menu.Choices.Count);
        Assert.Equal(expected, menu.Find(tapped)!.Value.Next);
        Assert.Equal(tapped, menu.At(new ScreenPoint(40 + (tapped & 1) * 72, 124 + (tapped >> 1) * 24))!.Value.Id);
    }

    [Fact]
    public void ThirdMoveIsReachedFromTheSecondWithoutTheEmptyPlace()
    {
        Emerald game = InBattle(MenuLayout.Emerald.ChooseMove);
        game.Write8(MenuLayout.Emerald.MoveCount, 3);
        game.Write8(MenuLayout.Emerald.MoveCursor, 1);

        Assert.Equal(GameKeys.Left, game.Menu!.Find(2)!.Value.Next);
    }

    [Fact]
    public void ReadsRunInABattle()
    {
        Emerald game = InBattle(MenuLayout.Emerald.ChooseAction[0]);

        Assert.Equal(3, game.Menu!.At(new ScreenPoint(210, 148))!.Value.Id);
    }

    [Fact]
    public void ReadsYesAndNo()
    {
        const uint yesNo = 0x080E215C;
        var game = new Emerald();
        game.RunTask(yesNo);
        game.Write(MenuLayout.Emerald.Menu, [8, 1, 0, 0, 1, 2, 0, 8, 16]);
        game.Write(MenuLayout.Emerald.Windows + 2 * 12, [0, 21, 9, 5, 4]);

        OpenMenu menu = game.Menu!;

        Assert.Equal(2, menu.Choices.Count);
        Assert.Equal(GameKeys.A, menu.At(new ScreenPoint(180, 80))!.Value.Next);
        Assert.Equal(GameKeys.Down, menu.At(new ScreenPoint(180, 96))!.Value.Next);
    }

    [Fact]
    public void NothingIsOpenWhenTheGameIsNotWaiting()
    {
        var game = new Emerald();
        game.Write8(MenuLayout.Emerald.ScriptStatus, 2);
        Assert.Null(game.Menu);
    }

    [Theory]
    [InlineData(5, 100, true)]
    [InlineData(20, 100, false)]
    [InlineData(5, 900, false)]
    public void TellsATapFromASlideOrARest(float moved, long lasted, bool isTap)
    {
        var taps = new TapFinder(reach: 12);
        taps.Down(1, 50, 50, 1000);

        Assert.False(taps.Up(2, 50, 50, 1010));
        Assert.Equal(isTap, taps.Up(1, 50 + moved, 50, 1000 + lasted));
    }

    private static Emerald InBattle(uint controller)
    {
        var game = new Emerald();
        GameLayout layout = Version;
        game.Write8(layout.Main + layout.Family.InBattle, 2);
        game.Write8(MenuLayout.Emerald.BattleControllersBusy, 1);
        game.Write32(MenuLayout.Emerald.BattleControllers, controller | 1);
        return game;
    }

    /// <summary>A list of rows, 10 pixels each, that listens to fresh presses as the games do.</summary>
    private sealed class FakeMenu
    {
        private readonly int _rows;
        private readonly bool _keepsTaps;
        private GameKeys _before;

        public FakeMenu(int rows, bool keepsTaps = false)
        {
            (_rows, _keepsTaps) = (rows, keepsTaps);
            Tapper = new MenuTapper(Read);
        }

        public MenuTapper Tapper { get; }
        public string Name { get; set; } = "Menu";
        public bool IsOpen { get; set; } = true;
        public int Cursor { get; private set; }
        public List<int> Chosen { get; } = [];

        public void Run(int frames, GameKeys player = GameKeys.None)
        {
            for (int i = 0; i < frames; i++)
            {
                GameKeys keys = Tapper.Next(player), fresh = keys & ~_before;
                _before = keys;
                if (!IsOpen)
                    continue;
                if ((fresh & GameKeys.Down) != 0)
                    Cursor = Math.Min(Cursor + 1, _rows - 1);
                if ((fresh & GameKeys.Up) != 0)
                    Cursor = Math.Max(Cursor - 1, 0);
                if ((fresh & GameKeys.A) != 0)
                    Chosen.Add(Cursor);
            }
        }

        private OpenMenu? Read() => !IsOpen ? null : new OpenMenu(Name, [.. Enumerable.Range(0, _rows).Select(i =>
        {
            GameKeys next = i == Cursor ? GameKeys.A : i < Cursor ? GameKeys.Up : GameKeys.Down;
            return new MenuChoice(i, new MenuArea(0, i * 10, 100, 10), next, next == GameKeys.A);
        })], _keepsTaps);
    }

    /// <summary>Emerald's memory, empty but for what a test puts there.</summary>
    private sealed class Emerald : IGameMemory
    {
        private readonly Dictionary<uint, byte> _bytes = [];

        public OpenMenu? Menu => new MenuReader(this, Version, MenuLayout.Emerald).Read();

        public void RunTask(uint function)
        {
            Write32(MenuLayout.Emerald.Tasks, function | 1);
            Write8(MenuLayout.Emerald.Tasks + 4, 1);
        }

        public void Write8(uint address, byte value) => _bytes[address] = value;

        public void Write32(uint address, uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            Write(address, bytes);
        }

        public void Write(uint address, ReadOnlySpan<byte> bytes)
        {
            for (int i = 0; i < bytes.Length; i++)
                _bytes[address + (uint)i] = bytes[i];
        }

        public void Read(uint address, Span<byte> buffer)
        {
            for (int i = 0; i < buffer.Length; i++)
                buffer[i] = _bytes.GetValueOrDefault(address + (uint)i);
        }
    }
}
