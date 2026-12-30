using Android.App;
using Android.Content;
using Android.Graphics;
using Pokemulator.Core.Sprites;

namespace Pokemulator.Android;

/// <summary>The Pokemon pictures of one game, ready to draw. They come a moment after the game is opened.</summary>
internal sealed class Sprites : IDisposable
{
    private readonly Dictionary<(SpriteKey, bool), Bitmap?> _bitmaps = [];
    private SpriteBook? _book;
    private bool _closed;

    /// <param name="ready">Called on the main thread once there are pictures.</param>
    public Sprites(Activity owner, string romPath, Action ready) => Task.Run(() => SpriteBook.Open(romPath)).ContinueWith(opened => owner.RunOnUiThread(() =>
    {
        if (_closed || opened.IsFaulted)
        {
            if (!opened.IsFaulted)
                opened.Result?.Dispose();
            return;
        }
        _book = opened.Result;
        if (_book is not null)
            ready();
    }));

    /// <summary>The small one from the party screen.</summary>
    public Bitmap? Icon(SpriteKey key) => Find(key, isIcon: true);

    public Bitmap? Front(SpriteKey key) => Find(key, isIcon: false);

    public void Dispose()
    {
        _closed = true;
        _book?.Dispose();
        _book = null;
    }

    private Bitmap? Find(SpriteKey key, bool isIcon)
    {
        if (_book is null)
            return null;
        if (_bitmaps.TryGetValue((key, isIcon), out Bitmap? known))
            return known;
        Core.Sprites.Picture? picture = isIcon ? _book.Icon(key) : _book.Front(key);
        return _bitmaps[(key, isIcon)] = picture is null ? null
            : Bitmap.CreateBitmap(picture.Pixels, picture.Width, picture.Height, Bitmap.Config.Argb8888!);
    }
}

/// <summary>Draws the games' small pictures with sharp edges.</summary>
internal static class SpriteDrawing
{
    private static readonly Paint Plain = new() { FilterBitmap = false };
    private static readonly Paint Faded = new() { FilterBitmap = false, Alpha = 150 };

    static SpriteDrawing()
    {
        var grey = new ColorMatrix();
        grey.SetSaturation(0);
        Faded.SetColorFilter(new ColorMatrixColorFilter(grey));
    }

    /// <summary>As large as fits in a square, in the middle.</summary>
    /// <param name="isDead">Drawn without colour.</param>
    public static void Draw(Canvas canvas, Bitmap? sprite, float left, float top, float size, bool isDead = false)
    {
        if (sprite is null)
            return;
        float scale = size / Math.Max(sprite.Width, sprite.Height);
        if (scale >= 3)
            scale = MathF.Floor(scale); // Keeps every pixel the same size.
        float width = sprite.Width * scale, height = sprite.Height * scale, x = left + (size - width) / 2, y = top + (size - height) / 2;
        using var place = new RectF(x, y, x + width, y + height);
        canvas.DrawBitmap(sprite, null, place, isDead ? Faded : Plain);
    }
}

/// <summary>A Pokemon in a list or on its own.</summary>
internal sealed class SpriteView(Context context, Bitmap? sprite, bool isDead = false) : global::Android.Views.View(context)
{
    protected override void OnDraw(Canvas canvas)
    {
        float size = Math.Min(Width, Height);
        SpriteDrawing.Draw(canvas, sprite, (Width - size) / 2, (Height - size) / 2, size, isDead);
    }
}
