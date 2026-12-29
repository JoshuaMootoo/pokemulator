using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Pokemulator.Core.Reports;

namespace Pokemulator.Desktop;

/// <summary>Colours and small helpers shared by the screens. The colours match the phone app's.</summary>
internal static class Ui
{
    public static readonly IBrush Background = Brush("#12161C");
    public static readonly IBrush Panel = Brush("#1C232C");
    public static readonly IBrush Raised = Brush("#2A3440");
    public static readonly IBrush Text = Brush("#E8EDF2");
    public static readonly IBrush Muted = Brush("#9AA7B4");
    public static readonly IBrush Good = Brush("#3FBF8F");
    public static readonly IBrush Warning = Brush("#E5B454");
    public static readonly IBrush Bad = Brush("#E5686B");

    public static IBrush BrushOf(Tone tone) => tone switch
    {
        Tone.Muted => Muted,
        Tone.Good => Good,
        Tone.Warning => Warning,
        Tone.Bad => Bad,
        _ => Text,
    };

    public static TextBlock Label(string text, double size = 13, IBrush? colour = null, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = colour ?? Text,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        TextWrapping = TextWrapping.Wrap,
    };

    public static TextBlock Label(ReportLine line) =>
        Label(line.Text, line.IsSmall ? 12 : 13, BrushOf(line.Tone)).With(l => l.Margin = new Thickness(0, line.StartsGroup ? 10 : 1, 0, 0));

    public static Button Button(string text, Action clicked, IBrush? colour = null) => ButtonAround(new TextBlock
    {
        Text = text,
        FontSize = 13,
        Foreground = colour ?? Text,
        TextTrimming = TextTrimming.CharacterEllipsis,
    }, clicked);

    /// <summary>A button with a cog.</summary>
    /// <param name="description">Shown when the mouse rests on it.</param>
    public static Button SettingsButton(string description, Action clicked)
    {
        Button button = ButtonAround(new TextBlock { Text = "\u2699\uFE0E", FontSize = 18, Foreground = Text }, clicked);
        ToolTip.SetTip(button, description);
        AutomationProperties.SetName(button, description);
        return button;
    }

    public static Button ButtonAround(Control content, Action clicked)
    {
        var button = new Button
        {
            Content = content,
            Background = Raised,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 7),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        button.Click += (_, _) => clicked();
        return button;
    }

    public static StackPanel Column(double spacing, params IEnumerable<Control> children) => Stack(Orientation.Vertical, spacing, children);

    public static StackPanel Row(double spacing, params IEnumerable<Control> children) => Stack(Orientation.Horizontal, spacing, children);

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

    private static ImmutableSolidColorBrush Brush(string colour) => new(Color.Parse(colour));
}
