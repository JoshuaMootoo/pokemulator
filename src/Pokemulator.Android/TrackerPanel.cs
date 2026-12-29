using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>The full Nuzlocke record: Pokemon, encounters and history.</summary>
internal sealed class TrackerPanel : LinearLayout
{
    private readonly GameSession _session;
    private AlertDialog? _question;
    private readonly LinearLayout _tabs;
    private readonly LinearLayout _rows;
    private readonly TextView _summary;
    private readonly Preferences _preferences;
    private readonly HashSet<int> _open = [];
    private TrackerTab _tab;

    public TrackerPanel(Context context, GameSession session, Preferences preferences) : base(context)
    {
        _session = session;
        _preferences = preferences;
        Orientation = Orientation.Vertical;
        SetBackgroundColor(Ui.Panel);
        int pad = context.Dp(12);
        SetPadding(pad, pad, pad, 0);
        Clickable = true; // Keeps touches from falling through to the buttons underneath.

        _summary = Ui.Label(context, "", 15, bold: true);
        AddView(_summary);
        _tabs = new LinearLayout(context);
        AddView(_tabs, Ui.Linear(Ui.Fill, Ui.Wrap));
        _rows = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var scroll = new ScrollView(context);
        scroll.AddView(_rows);
        AddView(scroll, Ui.Linear(Ui.Fill, 0, 1));
        Refresh();
    }

    /// <summary>Raised with the key of a Pokemon the player tapped.</summary>
    public event Action<string>? PokemonTapped;

    public void Refresh()
    {
        _tabs.RemoveAllViews();
        foreach (TrackerTab tab in Enum.GetValues<TrackerTab>())
        {
            Button button = Ui.Button(Context!, tab.ToString(), () => { _tab = tab; Refresh(); });
            button.SetTextColor(tab == _tab ? Ui.Good : Ui.Muted);
            _tabs.AddView(button, Ui.Linear(0, Context!.Dp(40), 1, Context!.Dp(4)));
        }

        TrackerReport report = TrackerReport.Read(_session, _tab, _preferences.Encounters, _preferences.ShowSpecial, _preferences.HideGifts);
        _summary.Text = report.Summary.Text;
        _summary.SetTextColor(Ui.ColorOf(report.Summary.Tone));
        _rows.RemoveAllViews();
        if (report.Note is { } note)
            AddNote(note);
        foreach (ReportRow row in report.Rows)
            AddRow(row);
    }

    private void AddRow(ReportRow row)
    {
        if (row.Area is { } area)
            AddArea(row, area);
        else
            AddRow(row.Title.Text, row, row.PokemonKey is { } key ? () => PokemonTapped?.Invoke(key) : null);
    }

    private void AddArea(ReportRow row, int area)
    {
        bool open = _open.Contains(area);
        LinearLayout view = AddRow($"{(open ? "▾" : "▸")} {row.Title.Text}", row, () =>
        {
            if (!_open.Remove(area))
                _open.Add(area);
            Refresh();
        });
        if (!open)
            return;

        foreach (ReportLine line in row.Lines)
            AddDetail(view, line.Text, Ui.ColorOf(line.Tone), line.StartsGroup ? 8 : line.IsSmall ? 0 : 2);
        if (row.HasEncounter)
        {
            Button clear = Ui.Button(Context!, "Clear this encounter", () => Confirm(
                $"Clear the encounter for {row.AreaName}? The next wild Pokemon there will count as the first.",
                "Clear",
                () => _session.Synchronized(() => _session.Tracker!.ClearEncounter(area))));
            clear.Background = Ui.Rounded(Context!, Ui.Panel);
            view.AddView(clear, Ui.Linear(Ui.Fill, Context!.Dp(40), 0, Context!.Dp(6)));
        }
    }

    private void AddDetail(LinearLayout row, string text, Color color, int above)
    {
        LinearLayout.LayoutParams layout = Ui.Linear(Ui.Fill, Ui.Wrap);
        layout.TopMargin = Context!.Dp(above);
        row.AddView(Ui.Label(Context!, text, 13, color), layout);
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        _question?.Dismiss(); // The game it is about may have been closed.
    }

    private void Confirm(string question, string action, Action confirmed) => _question = new AlertDialog.Builder(Context!)
        .SetMessage(question)!
        .SetPositiveButton(action, (_, _) => { confirmed(); Refresh(); })!
        .SetNegativeButton("Cancel", (_, _) => { })!
        .Show();

    private void AddNote(string text)
    {
        TextView note = Ui.Label(Context!, text, 14, Ui.Muted);
        _rows.AddView(note, Ui.Linear(Ui.Fill, Ui.Wrap, 0, Context!.Dp(8)));
    }

    private LinearLayout AddRow(string title, ReportRow report, Action? clicked)
    {
        var row = new LinearLayout(Context!) { Orientation = Orientation.Vertical, Background = Ui.Rounded(Context!, Ui.Raised) };
        int pad = Context!.Dp(10);
        row.SetPadding(pad, pad, pad, pad);
        row.AddView(Ui.Label(Context!, title, 14, Ui.ColorOf(report.Title.Tone)));
        row.AddView(Ui.Label(Context!, report.Detail, 12, Ui.Muted));
        if (clicked is not null)
            row.Click += (_, _) => clicked();
        _rows.AddView(row, Ui.Linear(Ui.Fill, Ui.Wrap, 0, Context!.Dp(3)));
        return row;
    }
}
