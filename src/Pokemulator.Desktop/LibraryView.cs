using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Pokemulator.Core.Library;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;

namespace Pokemulator.Desktop;

/// <summary>The first screen: the player's games, with how the last one is going.</summary>
internal sealed class LibraryView : DockPanel
{
    private readonly UniformGrid _team = new() { Rows = 1 };
    private readonly GameSummary? _summary;
    private readonly Game? _last;
    private Sprites? _sprites;

    /// <param name="last">The game played most recently, or null when there are none.</param>
    public LibraryView(IReadOnlyList<Game> games, IReadOnlyList<Game> waiting, Game? last, GameOrder order)
    {
        _last = last;
        StackPanel buttons = Ui.Line(2,
            Ui.DrawnButton(PixelArt.Palette, "Theme and brightness", () => LookClicked?.Invoke(), ButtonKind.Bar),
            Ui.DrawnButton(PixelArt.Cog, "Default rules", () => RulesClicked?.Invoke(null), ButtonKind.Bar));
        TextBlock title = Ui.Label("Your games", 22, Ui.OnBar, title: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Border { Background = Ui.Bar, Padding = new Thickness(20, 9, 12, 9), Child = Ui.Beside(title, buttons) };
        SetDock(bar, Dock.Top);
        Children.Add(bar);

        StackPanel list = Ui.Column(10);
        if (games.Count == 0)
            list.Children.Add(new MenuFrame(Ui.Column(8, Ui.Heading("Add your first game", 16),
                Ui.Label("Use your own copy of a Pokemon game. The English versions of the main games are tracked, from Red and Blue to Black 2 and White 2. Randomised copies, Pokemon Unbound and Renegade Platinum work too.", 14)), 18));
        foreach (GameGroup group in games.Arrange(order))
        {
            if (group.Heading is { } heading)
                list.Children.Add(Ui.Heading(heading).With(l => l.Margin = new Thickness(4, 8, 0, 0)));
            list.Children.Add(new MenuFrame(Ui.Column(3, group.Games.Select(BuildGame))));
        }

        StackPanel side = Ui.Column(10);
        if (last is not null)
        {
            _summary = GameSummary.Read(last);
            if (_summary.Player is not null)
                side.Children.Add(new MenuFrame(Ui.Column(4, Ui.Heading("Your current run", 15),
                    Ui.Label($"{_summary.Player} in {last.Name}, played {GameSummary.Ago(last.LastPlayed, DateTime.Now)}", 14),
                    Ui.Label(_summary.Progress, 13, Ui.Muted), _team,
                    Ui.Button("Continue", () => Picked?.Invoke(last))), 18));
        }
        StackPanel add = Ui.Column(8, Ui.Button("Add a game", () => AddClicked?.Invoke(), ButtonKind.Main));
        if (games.Count > 1)
            add.Children.Add(BuildOrder(order));
        if (waiting.Count > 0)
            add.Children.Add(Ui.Label($"Restored and waiting for you to add the game again: {string.Join(", ", waiting.Select(g => g.Name))}", colour: Ui.Warning));
        side.Children.Add(new MenuFrame(add, 18));
        StackPanel backups = Ui.Column(8, Ui.Heading("Backups", 15), Ui.Label("Backups work between your phone and this PC, so you can carry a run from one to the other.", colour: Ui.Muted));
        if (games.Count + waiting.Count > 0)
            backups.Children.Add(Ui.Button("Back up everything", () => BackUpClicked?.Invoke()));
        backups.Children.Add(Ui.Button("Restore a backup", () => RestoreClicked?.Invoke()));
        side.Children.Add(new MenuFrame(backups, 18));
        side.Children.Add(Ui.Button($"What's new in {WhatsNew.ThisVersion}", () => NewsClicked?.Invoke()));

        var both = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*"), ColumnSpacing = 14, MaxWidth = 1080, Margin = new Thickness(18) };
        Grid.SetColumn(side, 1);
        both.Children.AddRange([list, side]);
        Children.Add(new ScrollViewer { Content = both, Background = Ui.Page });
    }

    public event Action<Game>? Picked;

    /// <summary>Raised with a game, or null for the rules new runs start with.</summary>
    public event Action<Game?>? RulesClicked;
    public event Action? LookClicked, AddClicked, BackUpClicked, RestoreClicked, NewsClicked;
    public event Action<GameOrder>? OrderPicked;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_summary?.Team.Count is null or 0)
            return;
        _team.Children.Clear();
        _sprites = new Sprites(_last!.RomPath);
        _sprites.Ready += () => _team.Children.AddRange(_summary.Team.Select(p => new SpriteImage(_sprites.Front(p), 56)));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _sprites?.Dispose();
    }

    private Control BuildGame(Game game)
    {
        AppTheme theme = LookChoice.ThemeOf(game);
        var cursor = new Panel { Width = 16 };
        if (game == _last)
            cursor.Children.Add(new PixelIcon(PixelArt.Cursor, _ => Ui.Accent, 14));
        var cartridge = new PixelIcon(PixelArt.Cartridge(game.Console), letter => Ui.BrushOf(PixelArt.CartridgeColour(letter, theme)), 40);
        StackPanel text = Ui.Column(2, Ui.Label(game.Name, 15, title: true), Ui.Label(GameSummary.Read(game).Progress, 13, Ui.Muted));
        text.VerticalAlignment = VerticalAlignment.Center;
        var pictures = Ui.Line(8, cursor, new Panel { Width = 44, Children = { cartridge } });
        Button play = Ui.ButtonAround(Ui.Beside(text, pictures, Dock.Left, gap: 12), () => Picked?.Invoke(game), ButtonKind.Row);
        play.Padding = new Thickness(8, 10);
        return game.IsTracked ? Ui.Beside(play, Ui.DrawnButton(PixelArt.Cog, $"Rules for {game.Name}", () => RulesClicked?.Invoke(game), ButtonKind.Row)
            .With(b => b.VerticalAlignment = VerticalAlignment.Stretch), gap: 4) : play;
    }

    private DockPanel BuildOrder(GameOrder order)
    {
        var picker = new ComboBox
        {
            ItemsSource = GameOrders.All.Select(o => o.Label).ToList(),
            SelectedIndex = GameOrders.All.ToList().FindIndex(o => o.Order == order),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        picker.SelectionChanged += (_, _) => OrderPicked?.Invoke(GameOrders.All[picker.SelectedIndex].Order);
        return Ui.Beside(picker, Ui.Label("Sort by", colour: Ui.Muted).With(l => l.VerticalAlignment = VerticalAlignment.Center), Dock.Left);
    }
}

/// <summary>How the app looks, as three lists to pick from.</summary>
internal sealed class LookForm : StackPanel
{
    private readonly LookChoice _look;

    public LookForm(LookChoice look)
    {
        _look = look;
        Spacing = 5;
        MinWidth = 330;
        AddPicker("Theme", [.. LookChoice.Themes.Select(t => t.Label)], LookChoice.Themes.ToList().FindIndex(t => t.Theme == look.Theme),
            i => _look with { Theme = LookChoice.Themes[i].Theme }, i => LookChoice.Themes[i].Theme);
        AddPicker("Brightness", [.. LookChoice.Brightnesses.Select(b => b.Label)], LookChoice.Brightnesses.ToList().FindIndex(b => b.Brightness == look.Brightness),
            i => _look with { Brightness = LookChoice.Brightnesses[i].Brightness });
        AddPicker("Menu style", [.. LookChoice.Styles.Select(s => s.Label)], LookChoice.Styles.ToList().FindIndex(s => s.Style == look.Style),
            i => _look with { Style = LookChoice.Styles[i].Style });
    }

    public event Action<LookChoice>? Picked;

    /// <param name="themeOf">The theme to show the colours of beside a line.</param>
    private void AddPicker(string name, string[] labels, int chosen, Func<int, LookChoice> with, Func<int, AppTheme?>? themeOf = null)
    {
        var picker = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, MaxDropDownHeight = 380 };
        for (int i = 0; i < labels.Length; i++)
        {
            StackPanel line = Ui.Line(9);
            if (themeOf?.Invoke(i) is { } theme)
                line.Children.Add(SwatchOf(theme));
            line.Children.Add(Ui.Label(labels[i], 14).With(l => l.VerticalAlignment = VerticalAlignment.Center));
            picker.Items.Add(new ComboBoxItem { Content = line });
        }
        picker.SelectedIndex = chosen;
        picker.SelectionChanged += (_, _) => Picked?.Invoke(with(picker.SelectedIndex));
        Avalonia.Automation.AutomationProperties.SetName(picker, name);
        Children.Add(Ui.Label(name, colour: Ui.Muted).With(l => l.Margin = new Thickness(0, Children.Count == 0 ? 0 : 8, 0, 0)));
        Children.Add(picker);
    }

    private static Border SwatchOf(AppTheme theme)
    {
        var colours = new MenuColours(MenuStyle.Advance, theme, theme.IsDark(Brightness.Automatic, deviceIsDark: false));
        return new Border
        {
            Width = 20,
            Height = 20,
            Background = Ui.BrushOf(colours.Frame),
            BorderBrush = Ui.BrushOf(colours.FrameDark),
            BorderThickness = new Thickness(2),
            Child = new Border { Background = Ui.BrushOf(colours.Page), Height = 9, VerticalAlignment = VerticalAlignment.Top },
        };
    }
}
