using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Pokemulator.Core.Input;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

/// <summary>Colours and small helpers shared by the screens.</summary>
internal static class Ui
{
    public static readonly Color Background = Color.ParseColor("#12161C");
    public static readonly Color Panel = Color.ParseColor("#1C232C");
    public static readonly Color Raised = Color.ParseColor("#2A3440");
    public static readonly Color Text = Color.ParseColor("#E8EDF2");
    public static readonly Color Muted = Color.ParseColor("#9AA7B4");
    public static readonly Color Good = Color.ParseColor("#3FBF8F");
    public static readonly Color Warning = Color.ParseColor("#E5B454");
    public static readonly Color Bad = Color.ParseColor("#E5686B");

    public static Color ColorOf(Tone tone) => tone switch
    {
        Tone.Muted => Muted,
        Tone.Good => Good,
        Tone.Warning => Warning,
        Tone.Bad => Bad,
        _ => Text,
    };

    /// <summary>How much bigger text and controls are than on an ordinary phone. A large screen is held further away.</summary>
    private static float Scale(Context context) =>
        context.Resources!.Configuration!.SmallestScreenWidthDp >= PlayLayout.LargeWidth ? 1.2f : 1;

    public static int Dp(this Context context, float dp) =>
        (int)MathF.Round(dp * Scale(context) * context.Resources!.DisplayMetrics!.Density);

    public static TextView Label(Context context, string text, float size = 14, Color? color = null, bool bold = false)
    {
        var view = new TextView(context) { Text = text, TextSize = size * Scale(context) };
        view.SetTextColor(color ?? Text);
        if (bold)
            view.SetTypeface(null, TypefaceStyle.Bold);
        return view;
    }

    public static Button Button(Context context, string text, Action clicked)
    {
        var button = new Button(context) { Text = text, TextSize = 13 * Scale(context) };
        button.SetAllCaps(false);
        button.SetTextColor(Text);
        button.Background = new RippleDrawable(global::Android.Content.Res.ColorStateList.ValueOf(Muted), Rounded(context, Raised), null);
        button.SetMinWidth(0);
        button.SetMinimumWidth(0);
        button.SetPadding(context.Dp(12), 0, context.Dp(12), 0);
        button.StateListAnimator = null;
        button.Click += (_, _) => clicked();
        return button;
    }

    /// <summary>A square button with a cog.</summary>
    /// <param name="description">Read aloud by screen readers.</param>
    public static Button SettingsButton(Context context, string description, Action clicked)
    {
        Button button = Button(context, "\u2699\uFE0E", clicked); // The second character asks for a plain cog, not an emoji.
        button.TextSize = 22 * Scale(context);
        button.ContentDescription = description;
        button.SetPadding(0, 0, 0, 0);
        return button;
    }

    public static GradientDrawable Rounded(Context context, Color color, float radius = 8)
    {
        var drawable = new GradientDrawable();
        drawable.SetColor(color);
        drawable.SetCornerRadius(context.Dp(radius));
        return drawable;
    }

    public static LinearLayout.LayoutParams Linear(int width, int height, float weight = 0, int margin = 0)
    {
        var layout = new LinearLayout.LayoutParams(width, height, weight);
        layout.SetMargins(margin, margin, margin, margin);
        return layout;
    }

    public const int Fill = ViewGroup.LayoutParams.MatchParent;
    public const int Wrap = ViewGroup.LayoutParams.WrapContent;
}
