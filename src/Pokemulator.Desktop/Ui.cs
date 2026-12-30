using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;

namespace Pokemulator.Desktop;

/// <summary>How everything looks, and small helpers shared by the screens. Controls keep the look they were made with.</summary>
internal static class Ui
{
    private static readonly Dictionary<uint, IBrush> Brushes = [];

    public static MenuColours Look { get; private set; } = new LookChoice().For(null, deviceIsDark: true);

    public static IBrush Text => BrushOf(Look.Text);
    public static IBrush Muted => BrushOf(Look.Muted);
    public static IBrush Accent => BrushOf(Look.Accent);
    public static IBrush Good => BrushOf(Look.Good);
    public static IBrush Warning => BrushOf(Look.Warning);
    public static IBrush Bad => BrushOf(Look.Bad);
    public static IBrush Row => BrushOf(Look.Row);
    public static IBrush Bar => BrushOf(Look.Bar);
    public static IBrush OnBar => BrushOf(Look.OnBar);

    /// <summary>The pattern behind everything else.</summary>
    public static IBrush Page { get; private set; } = BrushOf(Look.Page);

    public static FontFamily Titles { get; private set; } = FontFamily.Default;
    public static FontFamily Plain { get; private set; } = FontFamily.Default;

    /// <summary>How round buttons are.</summary>
    public static double Corner => Look.Style switch { MenuStyle.GameBoy => 0, MenuStyle.Advance => 4, _ => 10 };

    /// <summary>Changes the look of everything made from now on, and of the theme's own controls.</summary>
    public static void Wear(MenuColours look)
    {
        Look = look;
        (string titles, string text) = look.Style switch
        {
            MenuStyle.GameBoy => ("UPRZX Pixel Title", "UPRZX Pixel Text"),
            MenuStyle.Advance => ("UPRZX Advance", "UPRZX Advance"),
            _ => ("UPRZX Touch Bold", "UPRZX Touch Medium"),
        };
        (Titles, Plain) = (Font(titles), Font(text));
        Page = MakePage();

        ThemeVariant variant = look.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        Color text0 = ColourOf(look.Text), card = ColourOf(look.Card), row = ColourOf(look.Row), track = ColourOf(look.Track), muted = ColourOf(look.Muted);
        Application.Current!.RequestedThemeVariant = variant;
        Application.Current.Styles[0] = new FluentTheme
        {
            Palettes =
            {
                [variant] = new ColorPaletteResources
                {
                    Accent = ColourOf(look.Accent), RegionColor = card,
                    BaseHigh = text0, BaseMediumHigh = text0, BaseMedium = muted, BaseMediumLow = muted, BaseLow = track,
                    AltHigh = card, AltMediumHigh = card, AltMedium = card, AltMediumLow = card, AltLow = card,
                    ChromeHigh = track, ChromeMedium = row, ChromeMediumLow = card, ChromeLow = card, ChromeAltLow = text0,
                    ListLow = row, ListMedium = track,
                },
            },
        };

        static FontFamily Font(string name) => new($"avares://Pokemulator/Fonts#{name}, Inter, $Default");
    }

    public static Color ColourOf(uint argb) => Color.FromUInt32(argb);

    public static IBrush BrushOf(uint argb) =>
        Brushes.TryGetValue(argb, out IBrush? brush) ? brush : Brushes[argb] = new ImmutableSolidColorBrush(argb);

    public static IBrush BrushOf(Tone tone) => tone switch
    {
        Tone.Muted => Muted,
        Tone.Good => Good,
        Tone.Warning => Warning,
        Tone.Bad => Bad,
        _ => Text,
    };

    /// <summary>The letters of the pixel fonts are small for their size, and those of the Game Boy's titles large.</summary>
    public static double FontScale(bool title) => Look.Style switch
    {
        MenuStyle.GameBoy => title ? 0.8 : 1.35,
        MenuStyle.Advance => 1.32,
        _ => 1,
    };

    /// <param name="size">As it would be in an ordinary font.</param>
    public static TextBlock Label(string text, double size = 13, IBrush? colour = null, bool title = false) => new()
    {
        Text = text,
        FontSize = size * FontScale(title),
        FontFamily = title ? Titles : Plain,
        Foreground = colour ?? Text,
        TextWrapping = TextWrapping.Wrap,
    };

    public static TextBlock Label(ReportLine line) =>
        Label(line.Text, line.IsSmall ? 12 : 13, BrushOf(line.Tone)).With(l => l.Margin = new Thickness(0, line.StartsGroup ? 10 : 1, 0, 0));

    public static TextBlock Heading(string text, double size = 14) => Label(text, size, Accent, title: true);

    public static TextBlock OneLine(TextBlock label) => label.With(l => (l.TextWrapping, l.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis));

    public static MenuButton Button(string text, Action clicked, ButtonKind kind = ButtonKind.Slot) =>
        ButtonAround(OneLine(Label(text, 14, MenuButton.TextOn(kind))), clicked, kind);

    /// <summary>A button with a small drawing.</summary>
    /// <param name="description">Shown when the mouse rests on it.</param>
    public static MenuButton DrawnButton(IReadOnlyList<string> drawing, string description, Action clicked, ButtonKind kind)
    {
        MenuButton button = ButtonAround(new PixelIcon(drawing, _ => MenuButton.TextOn(kind), 22), clicked, kind);
        ToolTip.SetTip(button, description);
        AutomationProperties.SetName(button, description);
        return button;
    }

    public static MenuButton ButtonAround(Control content, Action clicked, ButtonKind kind = ButtonKind.Slot)
    {
        var button = new MenuButton(kind) { Content = content };
        button.Click += (_, _) => clicked();
        return button;
    }

    public static StackPanel Column(double spacing, params IEnumerable<Control> children) => Stack(Orientation.Vertical, spacing, children);

    public static StackPanel Line(double spacing, params IEnumerable<Control> children) => Stack(Orientation.Horizontal, spacing, children);

    /// <summary>One wide thing with a narrow one beside it.</summary>
    public static DockPanel Beside(Control wide, Control narrow, Dock side = Dock.Right, double gap = 8)
    {
        narrow.Margin = side == Dock.Right ? new Thickness(gap, 0, 0, 0) : new Thickness(0, 0, gap, 0);
        DockPanel.SetDock(narrow, side);
        return new DockPanel { Children = { narrow, wide } };
    }

    public static CheckBox Check(string text, bool ticked) => new() { Content = Label(text), IsChecked = ticked, MinHeight = 0 };

    public static T With<T>(this T item, Action<T> change)
    {
        change(item);
        return item;
    }

    private static StackPanel Stack(Orientation orientation, double spacing, IEnumerable<Control> children)
    {
        var stack = new StackPanel { Orientation = orientation, Spacing = spacing };
        stack.Children.AddRange(children);
        return stack;
    }

    /// <summary>Makes a picture that is drawn with sharp edges.</summary>
    /// <param name="pixels">Each 0xAARRGGBB.</param>
    public static WriteableBitmap Bitmap(int width, int height, int[] pixels)
    {
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using ILockedFramebuffer frame = bitmap.Lock();
        for (int y = 0; y < height; y++)
            Marshal.Copy(pixels, y * width, frame.Address + y * frame.RowBytes, width);
        return bitmap;
    }

    private static IBrush MakePage()
    {
        if (Look.Page == Look.PageStripe)
            return BrushOf(Look.Page);
        int band = Look.Style == MenuStyle.Advance ? 8 : 20, size = band * 2;
        var pixels = new int[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            int along = Look.Style == MenuStyle.Advance ? i / size : (i / size + i % size) % size;
            pixels[i] = unchecked((int)(along < band ? Look.Page : Look.PageStripe));
        }
        return new ImageBrush(Bitmap(size, size, pixels)) { TileMode = TileMode.Tile, DestinationRect = new RelativeRect(0, 0, size, size, RelativeUnit.Absolute) };
    }
}
