using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;
using Java.Nio;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Android;

/// <summary>Shows the game picture as large as fits, keeping its 3:2 shape.</summary>
internal sealed class GameView : SurfaceView, ISurfaceHolderCallback
{
    private readonly Bitmap _bitmap = Bitmap.CreateBitmap(GbaEmulator.Width, GbaEmulator.Height, Bitmap.Config.Argb8888!);
    private readonly Paint _paint = new() { FilterBitmap = false };
    private readonly Lock _gate = new();
    private readonly Rect _target = new();
    private ByteBuffer? _pixels;
    private nint _pixelsAddress;
    private bool _ready;

    public GameView(Context context) : base(context) => Holder!.AddCallback(this);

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
            float scale = Math.Min((float)width / GbaEmulator.Width, (float)height / GbaEmulator.Height);
            int w = (int)(GbaEmulator.Width * scale), h = (int)(GbaEmulator.Height * scale);
            _target.Set((width - w) / 2, (height - h) / 2, (width + w) / 2, (height + h) / 2);
            _ready = true;
            Present(); // Repaints the last frame while paused.
        }
    }

    public void SurfaceDestroyed(ISurfaceHolder holder)
    {
        lock (_gate)
            _ready = false;
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        int width = MeasureSpec.GetSize(widthMeasureSpec);
        int height = MeasureSpec.GetSize(heightMeasureSpec);
        if (MeasureSpec.GetMode(heightMeasureSpec) != MeasureSpecMode.Exactly)
        {
            int wanted = width * GbaEmulator.Height / GbaEmulator.Width;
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
            canvas.DrawBitmap(_bitmap, null, _target, _paint);
        }
        finally
        {
            Holder.UnlockCanvasAndPost(canvas);
        }
    }

    private static ByteBuffer Wrap(nint address)
    {
        nint buffer = JNIEnv.NewDirectByteBuffer(address, GbaEmulator.Width * GbaEmulator.Height * 4);
        return Java.Lang.Object.GetObject<ByteBuffer>(buffer, JniHandleOwnership.TransferLocalRef)!;
    }
}
