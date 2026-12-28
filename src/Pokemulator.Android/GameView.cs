using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;
using Java.Nio;

namespace Pokemulator.Android;

/// <summary>Shows the game picture as large as fits, keeping its shape.</summary>
internal sealed class GameView : SurfaceView, ISurfaceHolderCallback
{
    private readonly int _gameWidth;
    private readonly int _gameHeight;
    private readonly Bitmap _bitmap;
    private readonly Paint _paint = new() { FilterBitmap = false };
    private readonly Lock _gate = new();
    private readonly Rect _target = new();
    private ByteBuffer? _pixels;
    private nint _pixelsAddress;
    private bool _ready;

    public GameView(Context context, int gameWidth, int gameHeight) : base(context)
    {
        _gameWidth = gameWidth;
        _gameHeight = gameHeight;
        _bitmap = Bitmap.CreateBitmap(gameWidth, gameHeight, Bitmap.Config.Argb8888!);
        Holder!.AddCallback(this);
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
            float scale = Math.Min((float)width / _gameWidth, (float)height / _gameHeight);
            int w = (int)(_gameWidth * scale), h = (int)(_gameHeight * scale);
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
            // The Game Boy's squarer picture gives way on wide screens, so there is still room for the buttons.
            int most = Math.Max(width * 2 / 3, height / 2);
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
            canvas.DrawBitmap(_bitmap, null, _target, _paint);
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
