using Android.Content;
using Android.Views;
using Pokemulator.Core.Input;

namespace Pokemulator.Android;

/// <summary>Everything on screen while playing, put where <see cref="PlayLayout"/> says.</summary>
internal sealed class PlayView : ViewGroup
{
    private readonly PlayContents _contents;
    private readonly GameView _game;
    private readonly View _buttons, _toolbar, _tracker;
    private readonly View? _party, _status;

    public PlayView(Context context, PlayContents contents, GameView game, View buttons, View toolbar, View? party, View tracker, View? status) : base(context)
    {
        (_contents, _game, _buttons, _toolbar, _party, _tracker, _status) = (contents, game, buttons, toolbar, party, tracker, status);
        // From back to front.
        AddView(game);
        AddView(buttons);
        if (party is not null)
            AddView(party);
        if (status is not null)
            AddView(status);
        AddView(toolbar);
        AddView(tracker);
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        int width = MeasureSpec.GetSize(widthMeasureSpec), height = MeasureSpec.GetSize(heightMeasureSpec);
        SetMeasuredDimension(width, height);
        PlayLayout layout = PlayLayout.For(width, height, _contents);
        Measure(_game, width, height);
        Measure(_buttons, layout.Buttons.Width, layout.Buttons.Height);
        Measure(_status, layout.Status.Width, layout.Status.Height);
        Measure(_party, layout.Party.Width, layout.Party.Height);
        Measure(_tracker, layout.Tracker.Width, layout.Tracker.Height);
        _toolbar.Measure(
            MeasureSpec.MakeMeasureSpec(width, _contents.Shape == ScreenShape.Sideways ? MeasureSpecMode.AtMost : MeasureSpecMode.Exactly),
            MeasureSpec.MakeMeasureSpec((int)layout.Toolbar.Height, MeasureSpecMode.Exactly));

        static void Measure(View? view, float width, float height) => view?.Measure(
            MeasureSpec.MakeMeasureSpec((int)Math.Max(0, width), MeasureSpecMode.Exactly),
            MeasureSpec.MakeMeasureSpec((int)Math.Max(0, height), MeasureSpecMode.Exactly));
    }

    protected override void OnLayout(bool changed, int l, int t, int r, int b)
    {
        int width = r - l, height = b - t;
        PlayLayout layout = PlayLayout.For(width, height, _contents);
        _game.Layout(0, 0, width, height);
        _game.Arrange(layout.Screens);
        Place(_buttons, layout.Buttons);
        Place(_status, layout.Status);
        Place(_party, layout.Party);
        Place(_tracker, layout.Tracker);
        int top = (int)layout.Toolbar.Top;
        _toolbar.Layout(width - _toolbar.MeasuredWidth, top, width, top + _toolbar.MeasuredHeight); // Sideways it is only as wide as it needs to be.

        static void Place(View? view, Area area) =>
            view?.Layout((int)area.Left, (int)area.Top, (int)area.Left + view.MeasuredWidth, (int)area.Top + view.MeasuredHeight);
    }
}
