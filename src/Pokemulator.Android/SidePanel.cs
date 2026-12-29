using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Reports;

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
        RunStatus status = RunStatus.Read(session);
        Set(_area, status.Area);
        Set(_encounter, status.Encounter.Text);
        Set(_run, status.Run);
        _encounter.SetTextColor(Ui.ColorOf(status.Encounter.Tone));

        static void Set(TextView view, string text)
        {
            if (view.Text != text)
                view.Text = text;
        }
    }
}
