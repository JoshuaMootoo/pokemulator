using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Look;

namespace Pokemulator.Desktop;

/// <summary>
/// The game's picture, as big as fits. The DS's two screens go one above the other or side by side, whichever is bigger,
/// and the lower one takes the mouse as its pen. With one large, the other is small and beside it, and clicking it swaps them.
/// </summary>
internal sealed class GameView : Control
{
    private const double ScreenGap = 8;

    private readonly int _width, _height, _screens;
    private readonly WriteableBitmap _bitmap;
    private readonly Lock _gate = new();
    private readonly byte[] _pixels;
    private bool _waiting;
    private bool _penIsDown, _oneLarge, _isSwapped;

    public GameView(int width, int height, bool hasTwoScreens)
    {
        _width = width;
        _height = height;
        _screens = hasTwoScreens ? 2 : 1;
        _pixels = new byte[width * height * 4];
        _bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Opaque);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    /// <summary>Raised with the pen's place on the DS's lower screen, or null when it lifts.</summary>
    public event Action<ScreenPoint?>? Touched;

    /// <summary>Raised with a place on the picture of a game without a touch screen, when it is clicked.</summary>
    public event Action<ScreenPoint>? PictureClicked;

    /// <summary>Whether only one of a DS game's screens is large.</summary>
    public bool OneLarge
    {
        get => _oneLarge && _screens > 1;
        set
        {
            LiftPen();
            _oneLarge = value;
            InvalidateVisual();
        }
    }

    /// <summary>Whether the page shows around the picture, rather than black.</summary>
    public bool IsFramed { get; set; } = true;

    /// <summary>Puts the small screen in the large one's place.</summary>
    public void Swap()
    {
        if (!OneLarge)
            return;
        LiftPen();
        _isSwapped = !_isSwapped;
        InvalidateVisual();
    }

    /// <summary>Takes a finished picture. Call from the emulator's thread.</summary>
    public void Draw(nint pixels)
    {
        lock (_gate)
        {
            Marshal.Copy(pixels, _pixels, 0, _pixels.Length);
            if (_waiting)
                return; // The window is behind. It will draw this picture in place of the last.
            _waiting = true;
        }
        Dispatcher.UIThread.Post(Present, DispatcherPriority.Render);
    }

    public void LiftPen()
    {
        if (!_penIsDown)
            return;
        _penIsDown = false;
        Touched?.Invoke(null);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(IsFramed ? Brushes.Transparent : Brushes.Black, new Rect(Bounds.Size)); // Also lets the mouse reach the whole view.
        double screenHeight = (double)_height / _screens;
        for (int i = 0; i < _screens; i++)
            context.DrawImage(_bitmap, new Rect(0, i * screenHeight, _width, screenHeight), PlaceOf(i));
        if (!OneLarge)
            return;
        const double badge = 30, mark = 22;
        Rect small = PlaceOf(Small);
        var corner = new Rect(small.Right - badge, small.Bottom - badge, badge, badge);
        context.FillRectangle(Ui.BrushOf(Ui.Look.Slot), corner);
        PixelIcon.Draw(context, PixelArt.Swap, _ => Ui.BrushOf(Ui.Look.OnSlot), corner.Deflate((badge - mark) / 2));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        if (_screens < 2)
        {
            if (PlaceOf(0).Contains(e.GetPosition(this)))
                PictureClicked?.Invoke(PointOn(0, e.GetPosition(this)));
            return;
        }
        if (OneLarge && PlaceOf(Small).Contains(e.GetPosition(this)))
        {
            Swap();
            return;
        }
        if (!PlaceOf(1).Contains(e.GetPosition(this)))
            return;
        e.Pointer.Capture(this);
        _penIsDown = true;
        MovePen(e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_penIsDown)
            MovePen(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        LiftPen();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        LiftPen();
    }

    private void MovePen(Point point) => Touched?.Invoke(PointOn(1, point));

    /// <summary>The nearest place on a screen to a point in this view.</summary>
    private ScreenPoint PointOn(int screen, Point point)
    {
        Rect place = PlaceOf(screen);
        int screenHeight = _height / _screens;
        return new ScreenPoint(
            Math.Clamp((int)((point.X - place.X) * _width / place.Width), 0, _width - 1),
            Math.Clamp((int)((point.Y - place.Y) * screenHeight / place.Height), 0, screenHeight - 1));
    }

    private void Present()
    {
        lock (_gate)
        {
            _waiting = false;
            using ILockedFramebuffer frame = _bitmap.Lock();
            for (int y = 0; y < _height; y++)
                Marshal.Copy(_pixels, y * _width * 4, frame.Address + y * frame.RowBytes, _width * 4);
        }
        InvalidateVisual();
    }

    /// <summary>Which of the DS's screens is the small one.</summary>
    private int Small => _isSwapped ? 0 : 1;

    private Rect PlaceOf(int screen)
    {
        if (OneLarge)
            return PlaceOfOneLarge(isSmall: screen == Small);
        double height = (double)_height / _screens, gap = _screens > 1 ? ScreenGap : 0;
        double stacked = Math.Min(Bounds.Width / _width, (Bounds.Height - gap) / _height);
        double beside = Math.Min((Bounds.Width - gap) / (_width * _screens), Bounds.Height / height);
        bool isStacked = stacked >= beside;
        double scale = Math.Max(0.1, Math.Max(stacked, beside));
        var size = new Size(_width * scale, height * scale);
        double allWidth = isStacked ? size.Width : size.Width * _screens + gap, allHeight = isStacked ? size.Height * _screens + gap : size.Height;
        double left = (Bounds.Width - allWidth) / 2, top = (Bounds.Height - allHeight) / 2;
        return new Rect(new Point(isStacked ? left : left + screen * (size.Width + gap), isStacked ? top + screen * (size.Height + gap) : top), size);
    }

    /// <summary>The small screen goes to the right of the large one or under it, whichever leaves that bigger.</summary>
    private Rect PlaceOfOneLarge(bool isSmall)
    {
        const double share = 0.3; // Of the large one's size.
        double height = (double)_height / _screens;
        double beside = Math.Min((Bounds.Width - ScreenGap) / (_width * (1 + share)), Bounds.Height / height);
        double under = Math.Min(Bounds.Width / _width, (Bounds.Height - ScreenGap) / (height * (1 + share)));
        bool isBeside = beside >= under;
        double scale = Math.Max(0.1, Math.Max(beside, under));
        Size large = new Size(_width, height) * scale, small = large * share;
        double left = (Bounds.Width - large.Width - (isBeside ? small.Width + ScreenGap : 0)) / 2;
        double top = (Bounds.Height - large.Height - (isBeside ? 0 : small.Height + ScreenGap)) / 2;
        if (!isSmall)
            return new Rect(new Point(left, top), large);
        return new Rect(isBeside ? new Point(left + large.Width + ScreenGap, top + large.Height - small.Height)
            : new Point(left + large.Width - small.Width, top + large.Height + ScreenGap), small);
    }
}
