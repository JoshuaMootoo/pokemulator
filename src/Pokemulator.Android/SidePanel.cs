using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Android;

/// <summary>Beside the game on a large screen: where you are, how the run is going, and your party.</summary>
internal sealed class SidePanel : LinearLayout
{
    private readonly TextView _area, _encounter, _run;

    public SidePanel(Context context, PartyStrip party, Action openTracker) : base(context)
    {
        Orientation = Orientation.Vertical;
        var summary = new LinearLayout(context) { Orientation = Orientation.Vertical, Background = Ui.Rounded(context, Ui.Panel) };
        int pad = context.Dp(8);
        summary.SetPadding(pad, pad / 2, pad, pad / 2);
        summary.AddView(_area = Line(14, Ui.Text, bold: true));
        summary.AddView(_encounter = Line(12, Ui.Muted));
        summary.AddView(_run = Line(12, Ui.Muted));
        summary.Click += (_, _) => openTracker();
        AddView(summary, Ui.Linear(Ui.Fill, Ui.Wrap, 0, context.Dp(4)));
        AddView(party, Ui.Linear(Ui.Fill, 0, 1));

        TextView Line(float size, Color color, bool bold = false)
        {
            TextView line = Ui.Label(context, "", size, color, bold);
            line.SetSingleLine();
            line.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
            return line;
        }
    }

    public override bool DispatchTouchEvent(MotionEvent? e) => Enabled && base.DispatchTouchEvent(e);

    public void Show(GameSession session)
    {
        (string area, string encounter, Color color, string run) = ("Not started yet", "", Ui.Muted, "");
        session.Synchronized(() =>
        {
            if (session.Tracker is not { Run: { } record } tracker || session.Data is not { } data || session.Latest is not { } game)
                return;
            area = data.AreaName(game.Area);
            (encounter, color) = record.EncounterIn(game.Area) switch
            {
                { Status: EncounterStatus.Caught } used => ($"Caught {data.SpeciesName(used.Species)}", Ui.Good),
                { Status: EncounterStatus.Missed } used => ($"Missed {data.SpeciesName(used.Species)}", Ui.Warning),
                { } used => ($"In battle: {data.SpeciesName(used.Species)}", Ui.Text),
                null => ("No encounter yet", Ui.Muted),
            };
            run = $"{record.Badges} {(record.Badges == 1 ? "badge" : "badges")}  ·  {record.DeathCount} dead";
            if (tracker.CurrentCap(game) is { } cap)
                run += $"  ·  cap {cap.TopLevel}";
        });
        Set(_area, area);
        Set(_encounter, encounter);
        Set(_run, run);
        _encounter.SetTextColor(color);

        static void Set(TextView view, string text)
        {
            if (view.Text != text)
                view.Text = text;
        }
    }
}
