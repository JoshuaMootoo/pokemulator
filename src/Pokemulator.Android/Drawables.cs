using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Pokemulator.Core.Look;

namespace Pokemulator.Android;

/// <summary>Something the app draws itself, in colours fixed when it is made.</summary>
internal abstract class MenuDrawable : Drawable
{
    protected Paint Paint { get; } = new(PaintFlags.AntiAlias);

    public override int Opacity => (int)Format.Translucent;
    public override void SetAlpha(int alpha) => Paint.Alpha = alpha;
    public override void SetColorFilter(ColorFilter? colorFilter) => Paint.SetColorFilter(colorFilter);
}

/// <summary>The box a console's menus are in.</summary>
internal sealed class FrameDrawable(Context context) : MenuDrawable
{
    private readonly MenuColours _look = Ui.Look;
    private readonly float _unit = context.Dp(10) / 10f;

    public override void Draw(Canvas canvas)
    {
        switch (_look.Style)
        {
            case MenuStyle.GameBoy:
                // A thick line with its corners missing, then a thin one.
                Fill(canvas, _look.FrameDark, 0, 0, insetX: 3);
                Fill(canvas, _look.FrameDark, 3, 0, insetX: -3);
                Fill(canvas, _look.Card, 3, 0);
                Fill(canvas, _look.Frame, 6, 0);
                Fill(canvas, _look.Card, 8, 0);
                break;
            case MenuStyle.Advance:
                Fill(canvas, _look.FrameDark, 0, 14);
                Fill(canvas, _look.Frame, 2, 12);
                Fill(canvas, _look.Card, 5, 9);
                Fill(canvas, _look.FrameLight, 7, 7);
                Fill(canvas, _look.Card, 9, 5);
                break;
            default:
                Fill(canvas, _look.Frame, 0, 18);
                Fill(canvas, _look.Card, 0, 18, above: 3);
                break;
        }
    }

    /// <param name="insetX">More from the sides, and less from the top.</param>
    /// <param name="above">Left out at the bottom.</param>
    private void Fill(Canvas canvas, uint color, float inset, float radius, float insetX = 0, float above = 0)
    {
        Rect at = Bounds;
        Paint.Color = Ui.Shade(color);
        float x = (inset + insetX) * _unit, y = inset * _unit;
        canvas.DrawRoundRect(at.Left + x, at.Top + y, at.Right - x, at.Bottom - y - above * _unit, radius * _unit, radius * _unit, Paint);
    }
}

/// <summary>A filled button, whose lower half can be darker.</summary>
internal sealed class SlotDrawable(Context context, Color upper, Color lower) : MenuDrawable
{
    private readonly float _corner = context.Dp(Ui.Corner);

    public override void Draw(Canvas canvas)
    {
        Rect at = Bounds;
        Paint.Color = upper;
        canvas.DrawRoundRect(at.Left, at.Top, at.Right, at.Bottom, _corner, _corner, Paint);
        if (upper == lower)
            return;
        canvas.Save();
        canvas.ClipRect(at.Left, at.CenterY(), at.Right, at.Bottom);
        Paint.Color = lower;
        canvas.DrawRoundRect(at.Left, at.Top, at.Right, at.Bottom, _corner, _corner, Paint);
        canvas.Restore();
    }

    public override void GetOutline(Outline outline) => outline.SetRoundRect(Bounds, _corner); // The shape a press lights up.
}

/// <summary>Behind everything else.</summary>
internal sealed class PageDrawable(Context context) : MenuDrawable
{
    private readonly Paint _page = PaintFor(context);

    public override void Draw(Canvas canvas) => canvas.DrawRect(Bounds, _page);

    /// <summary>Paints the page's pattern over any area.</summary>
    public static Paint PaintFor(Context context)
    {
        MenuColours look = Ui.Look;
        var paint = new Paint { Color = Ui.Shade(look.Page) };
        if (look.Page == look.PageStripe)
            return paint;
        int band = context.Dp(look.Style == MenuStyle.Advance ? 8 : 20), size = band * 2;
        using Bitmap tile = Bitmap.CreateBitmap(size, size, Bitmap.Config.Argb8888!)!;
        var pixels = new int[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            int along = look.Style == MenuStyle.Advance ? i / size : (i / size + i % size) % size;
            pixels[i] = unchecked((int)(along < band ? look.Page : look.PageStripe));
        }
        tile.SetPixels(pixels, 0, size, 0, 0, size, size);
        paint.SetShader(new BitmapShader(tile, Shader.TileMode.Repeat!, Shader.TileMode.Repeat!));
        return paint;
    }
}

/// <summary>A small drawing made of squares.</summary>
/// <param name="colorOf">For each letter. Dots are left empty.</param>
/// <param name="size">Of its longest side, in pixels.</param>
internal sealed class PixelDrawable(IReadOnlyList<string> rows, Func<char, Color> colorOf, int size) : MenuDrawable
{
    // Whole pixels, so that every square is the same.
    private readonly int _square = Math.Max(1, size / Math.Max(rows.Count, rows[0].Length));

    public override int IntrinsicWidth => _square * rows[0].Length;
    public override int IntrinsicHeight => _square * rows.Count;

    public override void Draw(Canvas canvas)
    {
        int left = Bounds.Left + (Bounds.Width() - IntrinsicWidth) / 2, top = Bounds.Top + (Bounds.Height() - IntrinsicHeight) / 2;
        for (int y = 0; y < rows.Count; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == '.')
                    continue;
                Paint.Color = colorOf(rows[y][x]);
                canvas.DrawRect(left + x * _square, top + y * _square, left + (x + 1) * _square, top + (y + 1) * _square, Paint);
            }
        }
    }
}

/// <summary>How much of something there is.</summary>
/// <param name="share">From 0 to 1.</param>
internal sealed class BarDrawable(float share, uint color) : MenuDrawable
{
    private readonly Color _track = Ui.Shade(Ui.Look.Track), _filled = Ui.Shade(color);

    public override void Draw(Canvas canvas)
    {
        Paint.Color = _track;
        canvas.DrawRect(Bounds, Paint);
        Paint.Color = _filled;
        canvas.DrawRect(Bounds.Left, Bounds.Top, Bounds.Left + Bounds.Width() * share, Bounds.Bottom, Paint);
    }
}

/// <summary>A theme's colours in a small square.</summary>
internal sealed class ThemeDrawable(Context context, AppTheme theme) : MenuDrawable
{
    private readonly MenuColours _colours = new(MenuStyle.Advance, theme, isDark: theme.IsDark(Brightness.Automatic, deviceIsDark: false));
    private readonly int _size = context.Dp(22);

    public override int IntrinsicWidth => _size;
    public override int IntrinsicHeight => _size;

    public override void Draw(Canvas canvas)
    {
        float edge = _size * 0.12f, middle = Bounds.Top + Bounds.Height() * 0.55f;
        Paint.Color = Ui.Shade(_colours.FrameDark);
        canvas.DrawRect(Bounds, Paint);
        Paint.Color = Ui.Shade(_colours.Page);
        canvas.DrawRect(Bounds.Left + edge, Bounds.Top + edge, Bounds.Right - edge, middle, Paint);
        Paint.Color = Ui.Shade(_colours.Frame);
        canvas.DrawRect(Bounds.Left + edge, middle, Bounds.Right - edge, Bounds.Bottom - edge, Paint);
    }
}
