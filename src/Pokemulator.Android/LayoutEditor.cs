using Android.Content;
using Android.Views;
using Pokemulator.Core.Input;

namespace Pokemulator.Android;

/// <summary>The panel shown while the on-screen buttons are being moved around.</summary>
internal sealed class LayoutEditor : LinearLayout
{
    private const int Steps = 100;

    public LayoutEditor(Context context, GamepadView gamepad, Action save, Action cancel) : base(context)
    {
        Orientation = Orientation.Vertical;
        Clickable = true; // Keeps touches from reaching what is behind.
        Background = Ui.Rounded(context, Ui.Panel);
        int pad = context.Dp(12);
        SetPadding(pad, pad, pad, pad);

        AddView(Ui.Label(context, "Drag a button to move it, or tap one to change its size.", 13, Ui.Muted));
        (TextView sizeLabel, SeekBar size) = AddSlider();
        (TextView opacityLabel, SeekBar opacity) = AddSlider();
        opacityLabel.Text = "Opacity of all buttons";
        ShowValues();
        gamepad.SelectionChanged += ShowValues;

        size.ProgressChanged += (_, e) =>
        {
            if (e.FromUser)
                gamepad.SelectedScale = FromStep(e.Progress, ButtonLayout.SmallestScale, ButtonLayout.LargestScale);
        };
        opacity.ProgressChanged += (_, e) =>
        {
            if (e.FromUser)
                gamepad.Opacity = FromStep(e.Progress, ButtonLayout.FaintestOpacity, 1);
        };

        var buttons = new LinearLayout(context);
        AddButton("Reset", () => { gamepad.ResetLayout(); ShowValues(); });
        AddButton("Cancel", cancel);
        AddButton("Save", save).SetTextColor(Ui.Good);
        AddView(buttons, Ui.Linear(Ui.Fill, Ui.Wrap));

        void ShowValues()
        {
            sizeLabel.Text = gamepad.SelectedName is { } name ? $"Size of {name}" : "Size (tap a button first)";
            size.Enabled = gamepad.SelectedName is not null;
            size.Progress = ToStep(gamepad.SelectedScale, ButtonLayout.SmallestScale, ButtonLayout.LargestScale);
            opacity.Progress = ToStep(gamepad.Opacity, ButtonLayout.FaintestOpacity, 1);
        }

        Button AddButton(string text, Action clicked)
        {
            Button button = Ui.Button(context, text, clicked);
            buttons.AddView(button, Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
            return button;
        }
    }

    private (TextView Label, SeekBar Bar) AddSlider()
    {
        TextView label = Ui.Label(Context!, "", 13);
        var bar = new SeekBar(Context) { Max = Steps };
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
