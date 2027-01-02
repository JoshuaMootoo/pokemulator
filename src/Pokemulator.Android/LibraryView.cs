using Android.App;
using Android.Content;
using Android.Views;
using Pokemulator.Core.Library;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>The first screen: the player's games, with how the last one is going.</summary>
internal sealed class LibraryView : LinearLayout
{
    private readonly LinearLayout _list;
    private readonly Game? _last;
    private readonly GameSummary? _summary;
    private Sprites? _sprites;
    private LinearLayout? _team;

    /// <param name="last">The game played most recently, or null when there are none.</param>
    public LibraryView(Context context, IReadOnlyList<Game> games, IReadOnlyList<Game> waiting, Game? last, GameOrder order) : base(context)
    {
        Orientation = Orientation.Vertical;
        _last = last;
        LinearLayout header = Ui.Row(context);
        header.SetBackgroundColor(Ui.Bar);
        header.SetPadding(context.Dp(16), context.Dp(6), context.Dp(8), context.Dp(6));
        header.AddView(Ui.Label(context, "Your games", 20, Ui.OnBar, title: true), Ui.Linear(0, Ui.Wrap, 1));
        header.AddView(Ui.DrawnButton(context, PixelArt.Palette, "Theme and brightness", () => LookClicked?.Invoke(), ButtonKind.Bar), Ui.Linear(context.Dp(48), context.Dp(48)));
        header.AddView(Ui.DrawnButton(context, PixelArt.Cog, "Default rules", () => RulesClicked?.Invoke(null), ButtonKind.Bar), Ui.Linear(context.Dp(48), context.Dp(48)));
        AddView(header, Ui.Linear(Ui.Fill, Ui.Wrap));

        _list = Ui.Column(context);
        int pad = context.Dp(12);
        _list.SetPadding(pad, pad, pad, pad);
        ScrollView scroll = Ui.Scrolling(_list);
        scroll.Background = new PageDrawable(context);
        AddView(scroll, Ui.Linear(Ui.Fill, 0, 1));

        if (games.Count == 0)
        {
            LinearLayout welcome = AddFrame();
            welcome.AddView(Ui.Heading(context, "Add your first game"));
            welcome.AddView(Ui.Label(context, "Use your own copy of a Pokemon game. The English versions of the main games are tracked, from Red and Blue to Black 2 and White 2. Randomised copies, Pokemon Unbound and Renegade Platinum work too.", 15),
                Ui.Below(context.Dp(6)));
        }
        foreach (GameGroup group in games.Arrange(order))
        {
            if (group.Heading is { } heading)
                _list.AddView(Ui.Heading(context, heading), Ui.Below(_list.ChildCount == 0 ? 0 : context.Dp(14)));
            LinearLayout frame = AddFrame();
            foreach (Game game in group.Games)
                AddGame(frame, game);
        }
        if (last is not null)
        {
            _summary = GameSummary.Read(last);
            if (_summary.Player is not null)
                AddSummary(last, _summary);
        }
        if (waiting.Count > 0)
            AddFrame().AddView(Ui.Label(context, $"Restored and waiting for you to add the game again: {string.Join(", ", waiting.Select(g => g.Name))}", 14, Ui.Warning));

        _list.AddView(Ui.Button(context, $"What's new in {WhatsNew.ThisVersion}", () => NewsClicked?.Invoke()), Ui.Below(context.Dp(12), context.Dp(44)));

        var footer = new LinearLayout(context);
        footer.SetBackgroundColor(Ui.Bar);
        footer.SetPadding(context.Dp(8), context.Dp(8), context.Dp(8), context.Dp(8));
        AddFooter("Backups", ButtonKind.Bar, () => BackupsClicked?.Invoke());
        if (games.Count > 1)
            AddFooter("Sort", ButtonKind.Bar, () => SortClicked?.Invoke());
        AddFooter("Add a game", ButtonKind.Main, () => AddClicked?.Invoke());
        AddView(footer, Ui.Linear(Ui.Fill, Ui.Wrap));

        void AddFooter(string text, ButtonKind kind, Action clicked) =>
            footer.AddView(Ui.Button(context, text, clicked, kind), Ui.Linear(0, context.Dp(46), 1, context.Dp(3)));
    }

    public event Action<Game>? Picked;

    /// <summary>Raised with a game, or null for the rules new runs start with.</summary>
    public event Action<Game?>? RulesClicked;
    public event Action? LookClicked, AddClicked, SortClicked, BackupsClicked, NewsClicked;

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        if (_team is not null && _last is not null)
            _sprites = new Sprites((Activity)Context!, _last.RomPath, ShowTeam);
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        _sprites?.Dispose();
        _sprites = null;
    }

    private LinearLayout AddFrame()
    {
        LinearLayout frame = Ui.Framed(Ui.Column(Context!));
        _list.AddView(frame, Ui.Below(_list.ChildCount == 0 ? 0 : Context!.Dp(8)));
        return frame;
    }

    private void AddGame(LinearLayout frame, Game game)
    {
        Context context = Context!;
        LinearLayout whole = Ui.Row(context), row = Ui.Row(context);
        AppTheme theme = LookChoice.ThemeOf(game);
        AddDrawing(PixelArt.Cursor, _ => Ui.Accent, 18, isShown: game == _last);
        AddDrawing(PixelArt.Cartridge(game.Console), letter => Ui.Shade(PixelArt.CartridgeColour(letter, theme)), 44, isShown: true);
        LinearLayout text = Ui.Column(context);
        text.AddView(Ui.Label(context, game.Name, 15, title: true));
        text.AddView(Ui.Label(context, GameSummary.Read(game).Progress, 13, Ui.Muted), Ui.Below(context.Dp(2)));
        LayoutParams beside = Ui.Linear(0, Ui.Wrap, 1);
        beside.LeftMargin = context.Dp(10);
        row.AddView(text, beside);
        row.SetMinimumHeight(context.Dp(62));
        row.Background = Ui.Pressable(context, ButtonKind.Bar);
        row.Click += (_, _) => Picked?.Invoke(game);
        whole.AddView(row, Ui.Linear(0, Ui.Wrap, 1));
        if (game.IsTracked)
            whole.AddView(Ui.DrawnButton(context, PixelArt.Cog, $"Rules for {game.Name}", () => RulesClicked?.Invoke(game), ButtonKind.Row),
                Ui.Linear(context.Dp(48), context.Dp(48)));
        if (frame.ChildCount > 0)
            frame.AddView(new View(context) { Background = new global::Android.Graphics.Drawables.ColorDrawable(Ui.Shade(Ui.Look.Row)) }, Ui.Linear(Ui.Fill, context.Dp(2)));
        frame.AddView(whole, Ui.Linear(Ui.Fill, Ui.Wrap));

        void AddDrawing(IReadOnlyList<string> drawing, Func<char, global::Android.Graphics.Color> colorOf, int size, bool isShown)
        {
            var image = new ImageView(context);
            image.SetScaleType(ImageView.ScaleType.Center);
            if (isShown)
                image.SetImageDrawable(new PixelDrawable(drawing, colorOf, context.Dp(size - 4)));
            row.AddView(image, Ui.Linear(context.Dp(size), context.Dp(44)));
        }
    }

    private void AddSummary(Game game, GameSummary summary)
    {
        Context context = Context!;
        LinearLayout frame = AddFrame();
        frame.AddView(Ui.Heading(context, "Your current run"));
        frame.AddView(Ui.Label(context, $"{summary.Player} in {game.Name}, played {GameSummary.Ago(game.LastPlayed, DateTime.Now)}", 14), Ui.Below(context.Dp(6)));
        frame.AddView(Ui.Label(context, summary.Progress, 14, Ui.Muted));
        frame.AddView(_team = new LinearLayout(context), Ui.Below(context.Dp(4)));
        frame.AddView(Ui.Button(context, "Continue", () => Picked?.Invoke(game)), Ui.Below(context.Dp(10), context.Dp(46)));
    }

    private void ShowTeam()
    {
        _team!.RemoveAllViews();
        foreach (var pokemon in _summary!.Team)
            _team.AddView(new SpriteView(Context!, _sprites!.Icon(pokemon)), Ui.Linear(0, Context!.Dp(48), 1));
    }
}
