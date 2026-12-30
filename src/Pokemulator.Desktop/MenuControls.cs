using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pokemulator.Core.Look;

namespace Pokemulator.Desktop;

internal enum ButtonKind
{
    /// <summary>A line inside a frame.</summary>
    Row,

    /// <summary>An ordinary button.</summary>
    Slot,

    /// <summary>The one most people want.</summary>
    Main,

    /// <summary>On the bar at the top of the window.</summary>
    Bar,
}

/// <summary>A button in the app's own look. It lights up under the mouse.</summary>
internal sealed class MenuButton : Button
{
    private readonly Border _light = new() { IsHitTestVisible = false };

    public MenuButton(ButtonKind kind)
    {
        MenuColours look = Ui.Look;
        (IBrush? upper, IBrush? lower) = kind switch
        {
            ButtonKind.Slot => (Ui.BrushOf(look.Slot), Ui.BrushOf(look.SlotLow)),
            ButtonKind.Main => (Ui.BrushOf(look.Action), null),
            ButtonKind.Row => (Ui.Row, null),
            _ => ((IBrush?)Brushes.Transparent, null),
        };
        var corner = new CornerRadius(Ui.Corner);
        _light.Background = kind switch { ButtonKind.Row => Ui.Accent, ButtonKind.Bar => Ui.OnBar, _ => Brushes.White };
        _light.CornerRadius = corner;
        Padding = new Thickness(12, 7);
        MinHeight = 34;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = kind == ButtonKind.Row ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;
        CornerRadius = corner; // For the mark around whatever has the keyboard.
        Template = new FuncControlTemplate<MenuButton>((button, _) =>
        {
            var panel = new Panel { Children = { new Border { Background = upper, CornerRadius = corner } } };
            if (lower is not null && lower != upper)
                panel.Children.Add(new Grid
                {
                    RowDefinitions = new RowDefinitions("*,*"),
                    Children = { new Border { Background = lower, CornerRadius = new CornerRadius(0, 0, corner.BottomRight, corner.BottomLeft) }.With(b => Grid.SetRow(b, 1)) },
                });
            (_light.Parent as Panel)?.Children.Remove(_light);
            panel.Children.Add(_light);
            panel.Children.Add(new ContentPresenter
            {
                [!ContentPresenter.ContentProperty] = button[!ContentProperty],
                [!ContentPresenter.PaddingProperty] = button[!PaddingProperty],
                [!ContentPresenter.HorizontalContentAlignmentProperty] = button[!HorizontalContentAlignmentProperty],
                [!ContentPresenter.VerticalContentAlignmentProperty] = button[!VerticalContentAlignmentProperty],
            });
            return panel;
        });
        ShowState();
    }

    protected override Type StyleKeyOverride => typeof(Button);

    public static IBrush TextOn(ButtonKind kind) => kind switch
    {
        ButtonKind.Slot => Ui.BrushOf(Ui.Look.OnSlot),
        ButtonKind.Main => Ui.BrushOf(Ui.Look.OnAction),
        ButtonKind.Bar => Ui.OnBar,
        _ => Ui.Text,
    };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsPressedProperty || change.Property == IsEffectivelyEnabledProperty)
            ShowState();
    }

    private void ShowState()
    {
        if (_light is null)
            return; // Still being made.
        _light.Opacity = IsPressed ? 0.28 : IsPointerOver ? 0.16 : 0;
    }
}

/// <summary>The box a console's menus are in.</summary>
internal sealed class MenuFrame : Decorator
{
    private readonly MenuColours _look = Ui.Look;

    public MenuFrame(Control child, double padding = 14)
    {
        Child = child;
        Padding = new Thickness(padding);
    }

    public override void Render(DrawingContext context)
    {
        switch (_look.Style)
        {
            case MenuStyle.GameBoy:
                // A thick line with its corners missing, then a thin one.
                Fill(_look.FrameDark, new Thickness(3, 0), 0);
                Fill(_look.FrameDark, new Thickness(0, 3), 0);
                Fill(_look.Card, new Thickness(3), 0);
                Fill(_look.Frame, new Thickness(6), 0);
                Fill(_look.Card, new Thickness(8), 0);
                break;
            case MenuStyle.Advance:
                Fill(_look.FrameDark, default, 14);
                Fill(_look.Frame, new Thickness(2), 12);
                Fill(_look.Card, new Thickness(5), 9);
                Fill(_look.FrameLight, new Thickness(7), 7);
                Fill(_look.Card, new Thickness(9), 5);
                break;
            default:
                Fill(_look.Frame, default, 18);
                Fill(_look.Card, new Thickness(0, 0, 0, 3), 18);
                break;
        }

        void Fill(uint colour, Thickness inset, double radius) =>
            context.DrawRectangle(Ui.BrushOf(colour), null, new Rect(Bounds.Size).Deflate(inset), radius, radius);
    }
}

/// <summary>A small drawing made of squares.</summary>
internal sealed class PixelIcon : Control
{
    private readonly IReadOnlyList<string> _rows;
    private readonly Func<char, IBrush> _colourOf;

    /// <param name="colourOf">For each letter. Dots are left empty.</param>
    public PixelIcon(IReadOnlyList<string> rows, Func<char, IBrush> colourOf, double size)
    {
        (_rows, _colourOf) = (rows, colourOf);
        double square = Math.Max(1, Math.Floor(size / Math.Max(rows.Count, rows[0].Length)));
        (Width, Height) = (rows[0].Length * square, rows.Count * square);
        UseLayoutRounding = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); // Leaves no lines between the squares.
    }

    public override void Render(DrawingContext context) => Draw(context, _rows, _colourOf, new Rect(Bounds.Size));

    public static void Draw(DrawingContext context, IReadOnlyList<string> rows, Func<char, IBrush> colourOf, Rect place)
    {
        double width = place.Width / rows[0].Length, height = place.Height / rows.Count;
        for (int y = 0; y < rows.Count; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] != '.')
                    context.FillRectangle(colourOf(rows[y][x]), new Rect(place.X + x * width, place.Y + y * height, width, height));
            }
        }
    }
}

/// <summary>How much of something there is.</summary>
/// <param name="share">From 0 to 1.</param>
internal sealed class ShareBar(double share, uint colour) : Control
{
    private readonly IBrush _track = Ui.BrushOf(Ui.Look.Track), _filled = Ui.BrushOf(colour);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(_track, new Rect(Bounds.Size));
        context.FillRectangle(_filled, new Rect(0, 0, Bounds.Width * Math.Clamp(share, 0, 1), Bounds.Height));
    }
}

/// <summary>A Pokemon, with sharp edges.</summary>
internal sealed class SpriteImage : Control
{
    private readonly Bitmap? _sprite;

    public SpriteImage(Bitmap? sprite, double size)
    {
        _sprite = sprite;
        (Width, Height) = (size, size);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    public override void Render(DrawingContext context) => Draw(context, _sprite, new Rect(Bounds.Size));

    /// <summary>As large as fits, in the middle.</summary>
    public static void Draw(DrawingContext context, Bitmap? sprite, Rect place)
    {
        if (sprite is null)
            return;
        double scale = Math.Min(place.Width / sprite.PixelSize.Width, place.Height / sprite.PixelSize.Height);
        if (scale >= 2)
            scale = Math.Floor(scale); // Keeps every pixel the same size.
        var size = new Size(sprite.PixelSize.Width * scale, sprite.PixelSize.Height * scale);
        context.DrawImage(sprite, new Rect(sprite.Size), new Rect(
            new Point(Math.Round(place.X + (place.Width - size.Width) / 2), Math.Round(place.Y + (place.Height - size.Height) / 2)), size));
    }
}
