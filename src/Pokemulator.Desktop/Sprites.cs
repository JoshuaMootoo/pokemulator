using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Pokemulator.Core.Sprites;

namespace Pokemulator.Desktop;

/// <summary>The Pokemon pictures of one game, ready to draw. They come a moment after the game is opened.</summary>
internal sealed class Sprites : IDisposable
{
    private readonly Dictionary<(SpriteKey, bool, bool), Bitmap?> _bitmaps = [];
    private SpriteBook? _book;
    private bool _closed;

    public Sprites(string romPath) => Task.Run(() => SpriteBook.Open(romPath)).ContinueWith(opened => Dispatcher.UIThread.Post(() =>
    {
        if (opened.IsFaulted)
            return;
        if (_closed)
        {
            opened.Result?.Dispose();
            return;
        }
        _book = opened.Result;
        if (_book is not null)
            Ready?.Invoke();
    }));

    /// <summary>Raised once there are pictures.</summary>
    public event Action? Ready;

    /// <param name="isDead">Without its colours.</param>
    public Bitmap? Front(SpriteKey key, bool isDead = false) => Find(key, isIcon: false, isDead);

    /// <summary>The small one from the party screen.</summary>
    public Bitmap? Icon(SpriteKey key, bool isDead = false) => Find(key, isIcon: true, isDead);

    public void Dispose()
    {
        _closed = true;
        _book?.Dispose();
        _book = null;
    }

    private Bitmap? Find(SpriteKey key, bool isIcon, bool isDead)
    {
        if (_book is null)
            return null;
        if (_bitmaps.TryGetValue((key, isIcon, isDead), out Bitmap? known))
            return known;
        Picture? picture = isIcon ? _book.Icon(key) : _book.Front(key);
        return _bitmaps[(key, isIcon, isDead)] = picture is null ? null
            : Ui.Bitmap(picture.Width, picture.Height, isDead ? [.. picture.Pixels.Select(Fade)] : picture.Pixels);
    }

    /// <summary>Grey, and half see-through.</summary>
    private static int Fade(int pixel)
    {
        if (pixel == 0)
            return 0;
        int grey = ((pixel >> 16 & 255) * 3 + (pixel >> 8 & 255) * 6 + (pixel & 255)) / 10;
        return 0x90 << 24 | grey << 16 | grey << 8 | grey;
    }
}
