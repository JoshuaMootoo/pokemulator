using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Desktop;

/// <summary>
/// The game's picture, as big as fits. The DS's two screens go one above the other or side by side, whichever is bigger,
/// and the lower one takes the mouse as its pen.
/// </summary>
internal sealed class GameView : Control
{
    private const double ScreenGap = 8;

    private readonly int _width, _height, _screens;
    private readonly WriteableBitmap _bitmap;
    private readonly Lock _gate = new();
    private readonly byte[] _pixels;
    private bool _waiting;
    private bool _penIsDown;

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
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size)); // Also lets the mouse reach the whole view.
        double screenHeight = (double)_height / _screens;
        for (int i = 0; i < _screens; i++)
            context.DrawImage(_bitmap, new Rect(0, i * screenHeight, _width, screenHeight), PlaceOf(i));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_screens < 2 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !PlaceOf(1).Contains(e.GetPosition(this)))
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

    private void MovePen(Point point)
    {
        Rect lower = PlaceOf(1);
        int screenHeight = _height / _screens;
        Touched?.Invoke(new ScreenPoint(
            Math.Clamp((int)((point.X - lower.X) * _width / lower.Width), 0, _width - 1),
            Math.Clamp((int)((point.Y - lower.Y) * screenHeight / lower.Height), 0, screenHeight - 1)));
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

    private Rect PlaceOf(int screen)
    {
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
}
