using Android.Content;
using Android.Views;
using Pokemulator.Core.Input;

namespace Pokemulator.Android;

/// <summary>The panel shown while the on-screen buttons are being moved around.</summary>
internal sealed class LayoutEditor : LinearLayout
{
    private const int Steps = 100;

    private float _grabY;

    public LayoutEditor(Context context, GamepadView gamepad, GameView game, Action save, Action cancel) : base(context)
    {
        Orientation = Orientation.Vertical;
        Clickable = true; // Keeps touches from reaching what is behind.
        Ui.Framed(this);

        TextView help = Ui.Label(context, "Drag a button or the game's picture to move it, or tap one to change its size. Drag this text to move this panel.", 13, Ui.Muted);
        help.Touch += MovePanel;
        AddView(help);
        (TextView sizeLabel, SeekBar size) = AddSlider();
        (TextView opacityLabel, SeekBar opacity) = AddSlider();
        opacityLabel.Text = "Opacity of all buttons";
        ShowValues();
        gamepad.SelectionChanged += () => { game.ClearSelection(); ShowValues(); };
        game.SelectionChanged += ShowValues;

        size.ProgressChanged += (_, e) =>
        {
            if (e.FromUser)
                gamepad.SelectedScale = game.SelectedScale = FromStep(e.Progress, ButtonLayout.SmallestScale, ButtonLayout.LargestScale);
        };
        opacity.ProgressChanged += (_, e) =>
        {
            if (e.FromUser)
                gamepad.Opacity = FromStep(e.Progress, ButtonLayout.FaintestOpacity, 1);
        };

        var buttons = new LinearLayout(context);
        AddButton("Reset", () => { gamepad.ResetLayout(); game.ClearSelection(); ShowValues(); });
        AddButton("Cancel", cancel);
        AddButton("Save", save, ButtonKind.Main);
        AddView(buttons, Ui.Linear(Ui.Fill, Ui.Wrap));

        void ShowValues()
        {
            sizeLabel.Text = (gamepad.SelectedName ?? game.SelectedName) is { } name ? $"Size of {name}" : "Size (tap something first)";
            size.Enabled = (gamepad.SelectedName ?? game.SelectedName) is not null;
            size.Progress = ToStep(gamepad.SelectedName is null ? game.SelectedScale : gamepad.SelectedScale, ButtonLayout.SmallestScale, ButtonLayout.LargestScale);
            opacity.Progress = ToStep(gamepad.Opacity, ButtonLayout.FaintestOpacity, 1);
        }

        void AddButton(string text, Action clicked, ButtonKind kind = ButtonKind.Slot) =>
            buttons.AddView(Ui.Button(context, text, clicked, kind), Ui.Linear(0, context.Dp(42), 1, context.Dp(3)));
    }

    /// <summary>The panel covers part of what is being arranged, so it can be moved out of the way.</summary>
    private void MovePanel(object? sender, TouchEventArgs touch)
    {
        MotionEvent e = touch.Event!;
        if (e.ActionMasked == MotionEventActions.Down)
            _grabY = e.RawY - TranslationY;
        else if (e.ActionMasked == MotionEventActions.Move)
            TranslationY = Math.Clamp(e.RawY - _grabY, -Top, Math.Max(-Top, ((View)Parent!).Height - Bottom));
    }

    private (TextView Label, SeekBar Bar) AddSlider()
    {
        TextView label = Ui.Label(Context!, "", 13);
        var tint = global::Android.Content.Res.ColorStateList.ValueOf(Ui.Accent);
        var bar = new SeekBar(Context) { Max = Steps, ProgressTintList = tint, ThumbTintList = tint, ProgressBackgroundTintList = tint };
        LinearLayout.LayoutParams layout = Ui.Linear(Ui.Fill, Ui.Wrap);
        layout.TopMargin = Context!.Dp(8);
        AddView(label, layout);
        AddView(bar, Ui.Linear(Ui.Fill, Ui.Wrap));
        return (label, bar);
    }

    private static float FromStep(int step, float smallest, float largest) => smallest + (largest - smallest) * step / Steps;

    private static int ToStep(float value, float smallest, float largest) =>
        (int)MathF.Round((value - smallest) / (largest - smallest) * Steps);
}
