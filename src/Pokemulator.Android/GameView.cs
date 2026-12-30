using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;
using Java.Nio;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Input;

namespace Pokemulator.Android;

/// <summary>
/// Shows the game picture, or a DS game's two screens, of which the lower one can be touched. With one large, the other is
/// small and beside the buttons, and tapping it swaps them. It lies behind everything else
/// and is as big as all of it, so that the player can put the picture anywhere.
/// </summary>
internal sealed class GameView : SurfaceView, ISurfaceHolderCallback
{
    private readonly int _gameWidth;
    private readonly int _gameHeight;
    private readonly Bitmap _bitmap;
    private readonly Paint _paint = new() { FilterBitmap = false };
    private readonly Paint _outline = new() { Color = Ui.Accent };
    private readonly Lock _gate = new();
    private readonly List<Rect> _screens = [];
    private readonly bool _hasTouchScreen, _oneLarge;
    private readonly ButtonLayout _layout;
    private readonly Paint _page;
    private readonly PixelDrawable _swapMark;
    private readonly Paint _swapBadge = new(PaintFlags.AntiAlias);
    private readonly TapFinder _taps;
    private bool _isSwapped;
    private IReadOnlyList<Area> _places = [];
    private bool _editing;
    private int? _selected;
    private float _grabX, _grabY;
    private ByteBuffer? _pixels;
    private nint _pixelsAddress;
    private bool _ready;

    /// <param name="layout">Holds the player's own places for the picture, next to those of the buttons.</param>
    /// <param name="oneLarge">Whether only one of a DS game's screens is large.</param>
    /// <param name="page">Paints what is behind the picture.</param>
    public GameView(Context context, int gameWidth, int gameHeight, bool hasTouchScreen, bool oneLarge, ButtonLayout layout, Paint page) : base(context)
    {
        _hasTouchScreen = hasTouchScreen;
        _oneLarge = oneLarge && hasTouchScreen;
        _layout = layout;
        _taps = new TapFinder(context.Dp(12));
        _page = page;
        _swapBadge.Color = Ui.Shade(Ui.Look.Slot);
        _swapMark = new PixelDrawable(Core.Look.PixelArt.Swap, _ => Ui.Shade(Ui.Look.OnSlot), context.Dp(18));
        _gameWidth = gameWidth;
        _gameHeight = gameHeight;
        _bitmap = Bitmap.CreateBitmap(gameWidth, gameHeight, Bitmap.Config.Argb8888!);
        _outline.SetStyle(Paint.Style.Stroke);
        _outline.StrokeWidth = context.Dp(3);
        Holder!.AddCallback(this);
    }

    /// <summary>Raised with the pen's place on the DS's lower screen, or null when it lifts.</summary>
    public event Action<ScreenPoint?>? Touched;

    /// <summary>Raised with a place on the picture of a game without a touch screen, when it is tapped.</summary>
    public event Action<ScreenPoint>? Tapped;

    /// <summary>Raised while editing when a screen is touched, or an empty place.</summary>
    public event Action? SelectionChanged;

    /// <summary>Whether the DS's lower screen is the large one.</summary>
    public bool IsSwapped
    {
        get => _isSwapped;
        set
        {
            MovePen(null);
            lock (_gate)
            {
                _isSwapped = value;
                Present();
            }
        }
    }

    /// <summary>While on, the picture is dragged instead of played.</summary>
    public bool Editing
    {
        get => _editing;
        set
        {
            _editing = value;
            ClearSelection();
        }
    }

    public string? SelectedName => _selected switch
    {
        null => null,
        _ when !_hasTouchScreen => "the game",
        0 when _oneLarge => "the large screen",
        _ when _oneLarge => "the small screen",
        0 => "the top screen",
        _ => "the touch screen",
    };

    public float SelectedScale
    {
        get => _selected is { } screen ? _layout[NameOf(screen)]?.Scale ?? 1 : 1;
        set
        {
            if (_selected is { } screen)
                Move(screen, _screens[screen].ExactCenterX(), _screens[screen].ExactCenterY(), value);
        }
    }

    public void ClearSelection()
    {
        _selected = null;
        Refresh();
    }

    /// <summary>Sets where the screens go unless the player has moved them.</summary>
    public void Arrange(IReadOnlyList<Area> places)
    {
        _places = places;
        Refresh();
    }

    /// <summary>Places the screens again after the layout has changed.</summary>
    public void Refresh()
    {
        lock (_gate)
        {
            PlaceScreens();
            Present(); // Repaints the last frame while paused.
        }
    }

    /// <summary>Called on the emulator thread.</summary>
    public void Draw(nint pixels)
    {
        lock (_gate)
        {
            if (_pixels is null || _pixelsAddress != pixels)
            {
                _pixels = Wrap(pixels);
                _pixelsAddress = pixels;
            }
            _pixels.Rewind();
            _bitmap.CopyPixelsFromBuffer(_pixels);
            Present();
        }
    }

    /// <summary>Forgets the emulator's memory. Call before closing the emulator.</summary>
    public void Detach()
    {
        lock (_gate)
        {
            _pixels?.Dispose();
            _pixels = null;
        }
    }

    public void SurfaceCreated(ISurfaceHolder holder) { }

    public void SurfaceChanged(ISurfaceHolder holder, [GeneratedEnum] Format format, int width, int height)
    {
        lock (_gate)
        {
            _ready = true;
            Present();
        }
    }

    public void SurfaceDestroyed(ISurfaceHolder holder)
    {
        lock (_gate)
            _ready = false;
    }

    /// <summary>Puts the pen down at a point in this view. Away from the lower screen it goes to the nearest edge.</summary>
    public void MovePen(PointF? point)
    {
        ScreenPoint? pen = null;
        lock (_gate)
        {
            if (point is not null && TouchScreen is { } lower)
            {
                int screenHeight = _gameHeight / 2;
                pen = new ScreenPoint(
                    Math.Clamp((int)((point.X - lower.Left) * _gameWidth / lower.Width()), 0, _gameWidth - 1),
                    Math.Clamp((int)((point.Y - lower.Top) * screenHeight / lower.Height()), 0, screenHeight - 1));
            }
        }
        Touched?.Invoke(pen);
    }

    /// <summary>Taps the picture at a point in this view. Does nothing beside it.</summary>
    public void Tap(PointF point)
    {
        ScreenPoint tapped;
        lock (_gate)
        {
            if (_hasTouchScreen || _screens.Count == 0 || !_screens[0].Contains((int)point.X, (int)point.Y))
                return;
            Rect picture = _screens[0];
            tapped = new ScreenPoint((int)((point.X - picture.Left) * _gameWidth / picture.Width()),
                (int)((point.Y - picture.Top) * _gameHeight / picture.Height()));
        }
        Tapped?.Invoke(tapped);
    }

    /// <summary>Whether a point in this view is on the DS's lower screen.</summary>
    public bool IsOnTouchScreen(PointF point)
    {
        lock (_gate)
            return TouchScreen is { } lower && lower.Contains((int)point.X, (int)point.Y);
    }

    /// <summary>Whether a point in this view is on the small screen, which swaps the two.</summary>
    public bool IsOnSwap(PointF point)
    {
        lock (_gate)
            return _oneLarge && _screens.Count > 1 && _screens[1].Contains((int)point.X, (int)point.Y);
    }

    /// <summary>Where the lower screen is, or null when it is too small to touch.</summary>
    private Rect? TouchScreen => _screens.Count < 2 ? null : !_oneLarge ? _screens[1] : _isSwapped ? _screens[0] : null;

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
            return false;
        if (_editing)
        {
            Edit(e);
            return true;
        }
        var point = new PointF(e.GetX(), e.GetY());
        if (!_hasTouchScreen)
        {
            if (e.ActionMasked == MotionEventActions.Down)
                _taps.Down(e.GetPointerId(0), point.X, point.Y, e.EventTime);
            else if (e.ActionMasked == MotionEventActions.Up && _taps.Up(e.GetPointerId(0), point.X, point.Y, e.EventTime))
                Tap(point);
            return true;
        }
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down when IsOnSwap(point):
                IsSwapped = !IsSwapped;
                return false;
            case MotionEventActions.Down when !IsOnTouchScreen(point):
                return false;
            case MotionEventActions.Up or MotionEventActions.Cancel:
                MovePen(null);
                break;
            default:
                MovePen(point);
                break;
        }
        return true;
    }

    private void Edit(MotionEvent e)
    {
        float x = e.GetX(), y = e.GetY();
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                int touched = _screens.FindLastIndex(s => s.Contains((int)x, (int)y));
                _selected = touched < 0 ? null : touched;
                if (_selected is { } screen)
                    (_grabX, _grabY) = (_screens[screen].ExactCenterX() - x, _screens[screen].ExactCenterY() - y);
                Refresh();
                SelectionChanged?.Invoke();
                break;
            case MotionEventActions.Move when _selected is { } held:
                Move(held, x + _grabX, y + _grabY, SelectedScale);
                break;
        }
    }

    private void Move(int screen, float x, float y, float scale)
    {
        ButtonPlace place = ButtonPlace.Fit(x, y, scale, _places[screen].Width, _places[screen].Height, Width, Height);
        _layout[NameOf(screen)] = place with { X = place.X / Width, Y = place.Y / Height };
        Refresh();
    }

    private string NameOf(int screen) => _oneLarge ? screen == 0 ? "Large" : "Small" : screen == 0 ? "Screen" : "TouchScreen";

    private void PlaceScreens()
    {
        _screens.Clear();
        if (Width == 0 || Height == 0)
            return;
        for (int i = 0; i < _places.Count; i++)
        {
            Area place = _places[i];
            if (_layout[NameOf(i)] is { } own)
            {
                own = ButtonPlace.Fit(own.X * Width, own.Y * Height, own.Scale, place.Width, place.Height, Width, Height);
                float w = place.Width * own.Scale, h = place.Height * own.Scale;
                place = new Area(own.X - w / 2, own.Y - h / 2, w, h);
            }
            _screens.Add(new Rect((int)place.Left, (int)place.Top, (int)place.Right, (int)place.Bottom));
        }
    }

    private void Present()
    {
        if (!_ready || Holder?.LockHardwareCanvas() is not { } canvas)
            return;
        try
        {
            canvas.DrawPaint(_page);
            int screenHeight = _gameHeight / Math.Max(1, _screens.Count);
            for (int i = 0; i < _screens.Count; i++)
            {
                int half = _oneLarge && _isSwapped ? 1 - i : i;
                canvas.DrawBitmap(_bitmap, new Rect(0, half * screenHeight, _gameWidth, (half + 1) * screenHeight), _screens[i], _paint);
            }
            if (_oneLarge && _screens.Count > 1)
                DrawSwapMark(canvas, _screens[1]);
            if (_selected is { } selected && selected < _screens.Count)
                canvas.DrawRect(_screens[selected], _outline);
        }
        finally
        {
            Holder.UnlockCanvasAndPost(canvas);
        }
    }

    private void DrawSwapMark(Canvas canvas, Rect small)
    {
        int size = Context!.Dp(26);
        var corner = new Rect(small.Right - size, small.Bottom - size, small.Right, small.Bottom);
        canvas.DrawRect(corner, _swapBadge);
        _swapMark.Bounds = corner;
        _swapMark.Draw(canvas);
    }

    private ByteBuffer Wrap(nint address)
    {
        nint buffer = JNIEnv.NewDirectByteBuffer(address, _gameWidth * _gameHeight * 4);
        return Java.Lang.Object.GetObject<ByteBuffer>(buffer, JniHandleOwnership.TransferLocalRef)!;
    }
}
