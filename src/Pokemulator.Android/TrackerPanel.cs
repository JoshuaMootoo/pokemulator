using Android.Content;
using Android.Views;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Sprites;

namespace Pokemulator.Android;

/// <summary>The full Nuzlocke record: Pokemon, encounters and history.</summary>
internal sealed class TrackerPanel : LinearLayout
{
    private static readonly string[] Closed = ["k...", "kk..", "kkk.", "kkkk", "kkk.", "kk..", "k..."], Opened = ["kkkkkkk", ".kkkkk.", "..kkk..", "...k..."];

    private readonly GameSession _session;
    private readonly Preferences _preferences;
    private readonly Sprites _sprites;
    private readonly LinearLayout _tabs, _rows;
    private readonly TextView _summary;
    private readonly HashSet<int> _open = [];
    private MenuDialog? _question;
    private TrackerTab _tab;

    /// <param name="close">For a pop-up: what its Close button does. Without it, the panel fills the space it is given.</param>
    public TrackerPanel(Context context, GameSession session, Preferences preferences, Sprites sprites, Action? close = null) : base(context)
    {
        (_session, _preferences, _sprites) = (session, preferences, sprites);
        Orientation = Orientation.Vertical;
        Clickable = true; // Keeps touches from falling through to the buttons underneath.

        LinearLayout top = Ui.Column(context);
        top.AddView(_summary = Ui.Label(context, "", 14, title: true));
        top.AddView(_tabs = new LinearLayout(context), Ui.Below(context.Dp(8)));
        AddView(top);
        _rows = Ui.Column(context);
        LayoutParams rest = Ui.Below(context.Dp(8), 0);
        rest.Weight = 1;
        ScrollView list = Ui.Scrolling(_rows);
        AddView(list, rest);
        if (close is not null)
        {
            Ui.Framed(this, 16);
            AddView(Ui.Button(context, "Close", close), Ui.Below(context.Dp(14), context.Dp(46)));
        }
        else
        {
            Background = new PageDrawable(context);
            int pad = context.Dp(10);
            SetPadding(pad, pad, pad, pad);
            Ui.Framed(top, 13);
            Ui.Framed(list, 11);
        }
        Refresh();
    }

    /// <summary>Raised with the key of a Pokemon the player tapped.</summary>
    public event Action<string>? PokemonTapped;

    public void Refresh()
    {
        _tabs.RemoveAllViews();
        foreach (TrackerTab tab in Enum.GetValues<TrackerTab>())
        {
            Button button = Ui.Button(Context!, tab.ToString(), () => { _tab = tab; Refresh(); }, tab == _tab ? ButtonKind.Slot : ButtonKind.Row);
            button.Selected = tab == _tab;
            button.SetPadding(0, 0, 0, 0);
            LayoutParams layout = Ui.Linear(0, Context!.Dp(42), 1);
            layout.LeftMargin = _tabs.ChildCount == 0 ? 0 : Context!.Dp(6);
            _tabs.AddView(button, layout);
        }

        TrackerReport report = TrackerReport.Read(_session, _tab, _preferences.Encounters, _preferences.ShowSpecial, _preferences.HideGifts);
        _summary.Text = report.Summary.Text;
        _summary.SetTextColor(Ui.ColorOf(report.Summary.Tone));
        _rows.RemoveAllViews();
        if (report.Note is { } note)
            Add(Ui.Label(Context!, note, 14, Ui.Muted));
        foreach (ReportRow row in report.Rows)
        {
            if (row.Area is { } area)
                AddArea(row, area);
            else
                AddRow(row, row.PokemonKey is { } key ? () => PokemonTapped?.Invoke(key) : null);
        }
    }

    private void Add(View view) => _rows.AddView(view, Ui.Below(_rows.ChildCount == 0 ? 0 : Context!.Dp(5)));

    private void AddArea(ReportRow row, int area)
    {
        bool open = _open.Contains(area);
        LinearLayout view = AddRow(row, () =>
        {
            if (!_open.Remove(area))
                _open.Add(area);
            Refresh();
        }, open ? Opened : Closed);
        view.GetChildAt(0)!.ContentDescription = $"{row.Title.Text}, {row.Detail}{(row.IsHere ? ", you are here" : "")}{(open ? ", open" : "")}";
        if (!open)
            return;

        foreach (ReportLine line in row.Lines)
        {
            LinearLayout text = Ui.Row(Context!);
            if (line.Sprite is { } sprite && _sprites.Icon(sprite) is { } picture)
            {
                LayoutParams beside = Ui.Linear(Context!.Dp(28), Context!.Dp(28));
                beside.RightMargin = Context!.Dp(8);
                text.AddView(new SpriteView(Context!, picture), beside);
            }
            text.AddView(Ui.Label(Context!, line.Text, 13, Ui.ColorOf(line.Tone)), Ui.Linear(0, Ui.Wrap, 1));
            view.AddView(text, Ui.Below(Context!.Dp(line.StartsGroup ? 8 : line.IsSmall ? 0 : 2)));
        }
        if (row.HasEncounter)
        {
            view.AddView(Ui.Button(Context!, "Clear this encounter", () => Confirm(
                $"Clear the encounter for {row.AreaName}? The next wild Pokemon there will count as the first.",
                "Clear",
                () => _session.Synchronized(() => _session.Tracker!.ClearEncounter(area)))), Ui.Below(Context!.Dp(8), Context!.Dp(42)));
        }
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        _question?.Dismiss(); // The game it is about may have been closed.
    }

    private void Confirm(string question, string action, Action confirmed)
    {
        _question = new MenuDialog(Context!).Message(question).Main(action, () => { confirmed(); Refresh(); }).OrCancel();
        _question.Show();
    }

    /// <param name="mark">Drawn in front.</param>
    private LinearLayout AddRow(ReportRow report, Action? clicked, string[]? mark = null)
    {
        Context context = Context!;
        LinearLayout whole = Ui.Column(context), row = Ui.Row(context);
        whole.Background = Ui.Pressable(context, ButtonKind.Row);
        int pad = context.Dp(8);
        whole.SetPadding(pad, pad, pad, pad);
        if (mark is not null)
        {
            var arrow = new ImageView(context);
            arrow.SetImageDrawable(new PixelDrawable(mark, _ => Ui.Accent, context.Dp(14)));
            arrow.SetScaleType(ImageView.ScaleType.Center);
            row.AddView(arrow, Ui.Linear(context.Dp(22), context.Dp(22)));
        }
        else if (report.Sprite is { } pokemon)
        {
            AddPicture(pokemon, isDead: report.Title.Tone == Tone.Bad);
        }
        LinearLayout text = Ui.Column(context);
        text.AddView(Ui.Label(context, report.Title.Text, 14, Ui.ColorOf(report.Title.Tone)));
        if (report.Detail.Length > 0)
            text.AddView(Ui.Label(context, report.Detail, 12, Ui.Muted));
        LayoutParams beside = Ui.Linear(0, Ui.Wrap, 1);
        beside.LeftMargin = context.Dp(4);
        row.AddView(text, beside);
        if (report.IsHere)
        {
            TextView here = Ui.Label(context, "Here", 12, Ui.Shade(Ui.Look.OnSlot));
            here.Background = new SlotDrawable(context, Ui.Shade(Ui.Look.Slot), Ui.Shade(Ui.Look.Slot));
            here.SetPadding(pad, pad / 2, pad, pad / 2);
            row.AddView(here);
        }
        if (mark is not null && report.Sprite is { } met)
            AddPicture(met, isDead: false);
        whole.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap));
        if (clicked is not null)
            whole.Click += (_, _) => clicked();
        Add(whole);
        return whole;

        void AddPicture(SpriteKey key, bool isDead)
        {
            if (_sprites.Icon(key) is not { } picture)
                return;
            LayoutParams layout = Ui.Linear(context.Dp(38), context.Dp(38));
            layout.LeftMargin = layout.RightMargin = context.Dp(4);
            row.AddView(new SpriteView(context, picture, isDead), layout);
        }
    }
}
