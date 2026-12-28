using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;
using Java.Nio;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Android;

/// <summary>
/// Shows the game picture as large as fits, keeping its shape. A DS game's two screens go one above the other or side by
/// side, whichever makes them bigger, and the lower one can be touched.
/// </summary>
internal sealed class GameView : SurfaceView, ISurfaceHolderCallback
{
    private readonly int _gameWidth;
    private readonly int _gameHeight;
    private readonly Bitmap _bitmap;
    private readonly Paint _paint = new() { FilterBitmap = false };
    private readonly Lock _gate = new();
    private readonly List<(Rect Source, Rect Target)> _screens = [];
    private readonly bool _hasTouchScreen;
    private readonly bool _buttonsOnTop;
    private ByteBuffer? _pixels;
    private nint _pixelsAddress;
    private bool _ready;

    /// <param name="buttonsOnTop">Whether the on-screen buttons are drawn over this view. The touch screen keeps clear of them.</param>
    public GameView(Context context, int gameWidth, int gameHeight, bool hasTouchScreen, bool buttonsOnTop) : base(context)
    {
        _hasTouchScreen = hasTouchScreen;
        _buttonsOnTop = buttonsOnTop;
        _gameWidth = gameWidth;
        _gameHeight = gameHeight;
        _bitmap = Bitmap.CreateBitmap(gameWidth, gameHeight, Bitmap.Config.Argb8888!);
        Holder!.AddCallback(this);
    }

    /// <summary>Raised with the pen's place on the DS's lower screen, or null when it lifts.</summary>
    public event Action<ScreenPoint?>? Touched;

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
            PlaceScreens(width, height);
            _ready = true;
            Present(); // Repaints the last frame while paused.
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
            if (point is not null && _screens.Count > 1)
            {
                Rect lower = _screens[1].Target;
                int screenHeight = _gameHeight / 2;
                pen = new ScreenPoint(
                    Math.Clamp((int)((point.X - lower.Left) * _gameWidth / lower.Width()), 0, _gameWidth - 1),
                    Math.Clamp((int)((point.Y - lower.Top) * screenHeight / lower.Height()), 0, screenHeight - 1));
            }
        }
        Touched?.Invoke(pen);
    }

    /// <summary>Whether a point in this view is on the DS's lower screen.</summary>
    public bool IsOnTouchScreen(PointF point)
    {
        lock (_gate)
            return _screens.Count > 1 && _screens[1].Target.Contains((int)point.X, (int)point.Y);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || !_hasTouchScreen)
            return false;
        var point = new PointF(e.GetX(), e.GetY());
        switch (e.ActionMasked)
        {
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

    private void PlaceScreens(int width, int height)
    {
        _screens.Clear();
        if (!_hasTouchScreen)
        {
            float scale = Math.Min((float)width / _gameWidth, (float)height / _gameHeight);
            _screens.Add((new Rect(0, 0, _gameWidth, _gameHeight), Centred(width / 2f, height / 2f, _gameWidth * scale, _gameHeight * scale)));
            return;
        }

        int screenHeight = _gameHeight / 2;
        float room = _buttonsOnTop ? width - 2 * GamepadView.DsSideWidth(Context!, width, height) : width;
        float bar = _buttonsOnTop ? Context!.Dp(MainActivity.ToolbarHeight) : 0;
        float stacked = Math.Min(room / _gameWidth, (height - bar) / _gameHeight);
        float beside = Math.Min(room / (_gameWidth * 2), (height - bar) / screenHeight);
        float size = Math.Max(stacked, beside), w = _gameWidth * size, h = screenHeight * size;
        // In the middle, but never under the bar at the top.
        float total = beside > stacked ? h : h * 2, middle = Math.Max(height / 2f, bar + total / 2);
        for (int i = 0; i < 2; i++)
        {
            float x = width / 2f + (beside > stacked ? (i - 0.5f) * w : 0);
            float y = middle + (beside > stacked ? 0 : (i - 0.5f) * h);
            _screens.Add((new Rect(0, i * screenHeight, _gameWidth, (i + 1) * screenHeight), Centred(x, y, w, h)));
        }

        static Rect Centred(float x, float y, float w, float h) =>
            new((int)(x - w / 2), (int)(y - h / 2), (int)(x + w / 2), (int)(y + h / 2));
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        int width = MeasureSpec.GetSize(widthMeasureSpec);
        int height = MeasureSpec.GetSize(heightMeasureSpec);
        if (MeasureSpec.GetMode(heightMeasureSpec) != MeasureSpecMode.Exactly)
        {
            // Taller pictures than the Game Boy Advance's give way on wide screens, so there is still room for the buttons.
            int most = _hasTouchScreen ? height * 11 / 20 : Math.Max(width * 2 / 3, height / 2);
            int wanted = Math.Min(width * _gameHeight / _gameWidth, height == 0 ? int.MaxValue : most);
            height = height == 0 ? wanted : Math.Min(height, wanted);
        }
        SetMeasuredDimension(width, height);
    }

    private void Present()
    {
        if (!_ready || Holder?.LockHardwareCanvas() is not { } canvas)
            return;
        try
        {
            canvas.DrawColor(Color.Black);
            foreach ((Rect source, Rect target) in _screens)
                canvas.DrawBitmap(_bitmap, source, target, _paint);
        }
        finally
        {
            Holder.UnlockCanvasAndPost(canvas);
        }
    }

    private ByteBuffer Wrap(nint address)
    {
        nint buffer = JNIEnv.NewDirectByteBuffer(address, _gameWidth * _gameHeight * 4);
        return Java.Lang.Object.GetObject<ByteBuffer>(buffer, JniHandleOwnership.TransferLocalRef)!;
    }
}
