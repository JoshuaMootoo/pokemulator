using Android.Content;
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
        LinearLayout summary = Ui.Framed(Ui.Column(context), 13);
        summary.AddView(_area = Ui.OneLine(Ui.Label(context, "", 14, title: true)));
        summary.AddView(_encounter = Ui.OneLine(Ui.Label(context, "", 12)), Ui.Below(context.Dp(3)));
        summary.AddView(_run = Ui.OneLine(Ui.Label(context, "", 12, Ui.Muted)));
        summary.Click += (_, _) => openTracker();
        int gap = context.Dp(6);
        SetPadding(0, gap, gap, gap);
        AddView(summary, Ui.Linear(Ui.Fill, Ui.Wrap));
        LayoutParams rest = Ui.Below(gap, 0);
        rest.Weight = 1;
        AddView(party, rest);
    }

    public override bool DispatchTouchEvent(MotionEvent? e) => Enabled && base.DispatchTouchEvent(e);

    public void Show(GameSession session)
    {
        RunStatus status = RunStatus.Read(session);
        StatusBar.Set(_area, status.Area);
        StatusBar.Set(_encounter, status.Encounter.Text);
        StatusBar.Set(_run, status.Run);
        _encounter.SetTextColor(Ui.ColorOf(status.Encounter.Tone));
    }
}
