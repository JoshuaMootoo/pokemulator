using Android.Content;
using Android.Views;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>Where you are and how the run is going, at the top of the screen on a phone held upright.</summary>
internal sealed class StatusBar : LinearLayout
{
    private readonly TextView _area, _encounter, _run;

    public StatusBar(Context context) : base(context)
    {
        Orientation = Orientation.Vertical;
        SetGravity(GravityFlags.CenterVertical);
        SetBackgroundColor(Ui.Bar);
        SetPadding(context.Dp(14), 0, context.Dp(14), 0);
        AddView(_area = Ui.OneLine(Ui.Label(context, "", 15, Ui.OnBar, title: true)));
        LinearLayout under = Ui.Row(context);
        under.AddView(_encounter = Ui.OneLine(Ui.Label(context, "", 12, Ui.OnBar)), Ui.Linear(0, Ui.Wrap, 1));
        under.AddView(_run = Ui.OneLine(Ui.Label(context, "", 12, Ui.OnBar)), Ui.Linear(Ui.Wrap, Ui.Wrap));
        AddView(under, Ui.Below(context.Dp(3)));
    }

    public void Show(GameSession session)
    {
        RunStatus status = RunStatus.Read(session);
        Set(_area, status.Area);
        Set(_encounter, status.Encounter.Text);
        Set(_run, status.Run);
    }

    /// <summary>Setting the same text again would lay out the screen for nothing.</summary>
    public static void Set(TextView view, string text)
    {
        if (view.Text != text)
            view.Text = text;
    }
}
