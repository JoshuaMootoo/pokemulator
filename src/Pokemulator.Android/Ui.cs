using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Pokemulator.Core.Input;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;

namespace Pokemulator.Android;

internal enum ButtonKind
{
    /// <summary>A line inside a frame.</summary>
    Row,

    /// <summary>An ordinary button.</summary>
    Slot,

    /// <summary>The one most people want.</summary>
    Main,

    /// <summary>On the bar at the top or bottom of the screen.</summary>
    Bar,
}

/// <summary>How everything looks, and small helpers shared by the screens. Views keep the look they were made with.</summary>
internal static class Ui
{
    private static Typeface? _titles, _text;

    public static MenuColours Look { get; private set; } = new LookChoice().For(null, deviceIsDark: true);

    public static Color Text => Shade(Look.Text);
    public static Color Muted => Shade(Look.Muted);
    public static Color Accent => Shade(Look.Accent);
    public static Color Good => Shade(Look.Good);
    public static Color Bad => Shade(Look.Bad);
    public static Color Warning => Shade(Look.Warning);
    public static Color Bar => Shade(Look.Bar);
    public static Color OnBar => Shade(Look.OnBar);

    public static Typeface Titles => _titles ?? Typeface.DefaultBold!;
    public static Typeface Plain => _text ?? Typeface.Default!;

    /// <summary>Changes the look of everything made from now on.</summary>
    public static void Wear(Context context, MenuColours look)
    {
        if (_text is null || look.Style != Look.Style)
        {
            (string titles, string text) = look.Style switch
            {
                MenuStyle.GameBoy => ("menu_pixel_title", "menu_pixel_text"),
                MenuStyle.Advance => ("menu_advance", "menu_advance"),
                _ => ("menu_touch_bold", "menu_touch_medium"),
            };
            _titles = Typeface.CreateFromAsset(context.Assets, $"fonts/{titles}.ttf");
            _text = Typeface.CreateFromAsset(context.Assets, $"fonts/{text}.ttf");
        }
        Look = look;
    }

    public static Color Shade(uint argb) => new(unchecked((int)argb));

    public static Color ColorOf(Tone tone) => tone switch
    {
        Tone.Muted => Muted,
        Tone.Good => Good,
        Tone.Warning => Warning,
        Tone.Bad => Bad,
        _ => Text,
    };

    /// <summary>The letters of the pixel fonts are small for their size, and those of the Game Boy's titles large.</summary>
    public static float FontScale(bool title) => Look.Style switch
    {
        MenuStyle.GameBoy => title ? 0.8f : 1.3f,
        MenuStyle.Advance => 1.27f,
        _ => 1,
    };

    /// <summary>How much bigger text and controls are than on an ordinary phone. A large screen is held further away.</summary>
    private static float Scale(Context context) =>
        context.Resources!.Configuration!.SmallestScreenWidthDp >= PlayLayout.LargeWidth ? 1.2f : 1;

    public static int Dp(this Context context, float dp) =>
        (int)MathF.Round(dp * Scale(context) * context.Resources!.DisplayMetrics!.Density);

    /// <summary>Sets a view's font.</summary>
    /// <param name="size">As it would be in an ordinary font.</param>
    public static T Styled<T>(T view, float size, Color color, bool title = false) where T : TextView
    {
        view.SetTypeface(title ? Titles : Plain, TypefaceStyle.Normal);
        view.TextSize = size * FontScale(title) * Scale(view.Context!);
        view.SetTextColor(color);
        view.SetIncludeFontPadding(Look.Style == MenuStyle.Ds);
        return view;
    }

    public static TextView Label(Context context, string text, float size = 14, Color? color = null, bool title = false) =>
        Styled(new TextView(context) { Text = text }, size, color ?? Text, title);

    /// <summary>A heading inside a frame.</summary>
    public static TextView Heading(Context context, string text, float size = 15)
    {
        TextView label = Label(context, text, size, Accent, title: true);
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            label.AccessibilityHeading = true;
        return label;
    }

    /// <summary>Keeps a label to one line.</summary>
    public static TextView OneLine(TextView label)
    {
        label.SetSingleLine();
        label.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
        return label;
    }

    public static Button Button(Context context, string text, Action clicked, ButtonKind kind = ButtonKind.Slot)
    {
        Button button = Styled(new Button(context) { Text = text }, 14, kind switch
        {
            ButtonKind.Slot => Shade(Look.OnSlot),
            ButtonKind.Main => Shade(Look.OnAction),
            ButtonKind.Bar => OnBar,
            _ => Text,
        });
        button.SetAllCaps(false);
        button.Background = Pressable(context, kind);
        button.SetMinWidth(0);
        button.SetMinimumWidth(0);
        button.SetMinHeight(0);
        button.SetMinimumHeight(0);
        button.SetPadding(context.Dp(10), 0, context.Dp(10), 0);
        button.StateListAnimator = null;
        button.Click += (_, _) => clicked();
        return button;
    }

    /// <summary>A square button with a small drawing.</summary>
    /// <param name="description">Read aloud by screen readers.</param>
    public static ImageButton DrawnButton(Context context, IReadOnlyList<string> drawing, string description, Action clicked, ButtonKind kind)
    {
        var button = new ImageButton(context) { ContentDescription = description, Background = Pressable(context, kind) };
        button.SetScaleType(ImageView.ScaleType.Center);
        button.SetImageDrawable(new PixelDrawable(drawing, _ => kind == ButtonKind.Bar ? OnBar : Text, context.Dp(22)));
        button.Click += (_, _) => clicked();
        return button;
    }

    public static Drawable Pressable(Context context, ButtonKind kind)
    {
        Drawable? content = kind switch
        {
            ButtonKind.Slot => new SlotDrawable(context, Shade(Look.Slot), Shade(Look.SlotLow)),
            ButtonKind.Main => new SlotDrawable(context, Shade(Look.Action), Shade(Look.Action)),
            ButtonKind.Row => Rounded(context, Shade(Look.Row), Corner),
            _ => null,
        };
        Color touch = kind == ButtonKind.Row ? Accent : kind == ButtonKind.Bar ? OnBar : Color.White;
        return new RippleDrawable(ColorStateList.ValueOf(new Color(touch.R, touch.G, touch.B, (byte)90)), content, content is null ? new ColorDrawable(Color.White) : null);
    }

    /// <summary>How round buttons are, in dp.</summary>
    public static float Corner => Look.Style switch { MenuStyle.GameBoy => 0, MenuStyle.Advance => 4, _ => 12 };

    public static GradientDrawable Rounded(Context context, Color color, float radius)
    {
        var drawable = new GradientDrawable();
        drawable.SetColor(color);
        drawable.SetCornerRadius(context.Dp(radius));
        return drawable;
    }

    /// <summary>Draws a menu's frame around what is in a view.</summary>
    public static T Framed<T>(T view, float padding = 14) where T : View
    {
        view.Background = new FrameDrawable(view.Context!);
        int pad = view.Context!.Dp(padding);
        view.SetPadding(pad, pad, pad, pad);
        return view;
    }

    public static LinearLayout Column(Context context) => new(context) { Orientation = global::Android.Widget.Orientation.Vertical };

    /// <summary>One thing beside another, both in the middle.</summary>
    public static LinearLayout Row(Context context)
    {
        var row = new LinearLayout(context);
        row.SetGravity(GravityFlags.CenterVertical);
        return row;
    }

    /// <summary>A view's own padding, so that a list can go on under the edge when it scrolls.</summary>
    public static ScrollView Scrolling(View content)
    {
        var scroll = new ScrollView(content.Context);
        scroll.AddView(content);
        return scroll;
    }

    public static T Tinted<T>(T box) where T : CompoundButton
    {
        Styled(box, 15, Text);
        box.ButtonTintList = ColorStateList.ValueOf(Accent);
        box.SetMinHeight(box.Context!.Dp(44));
        return box;
    }

    public static CheckBox Check(Context context, string text, bool on) => Tinted(new CheckBox(context) { Text = text, Checked = on });

    public static EditText Field(Context context, string? text, string? hint)
    {
        EditText field = Styled(new EditText(context) { Text = text, Hint = hint }, 16, Text);
        field.SetHintTextColor(Muted);
        field.BackgroundTintList = ColorStateList.ValueOf(Accent);
        return field;
    }

    public static LinearLayout.LayoutParams Linear(int width, int height, float weight = 0, int margin = 0)
    {
        var layout = new LinearLayout.LayoutParams(width, height, weight);
        layout.SetMargins(margin, margin, margin, margin);
        return layout;
    }

    /// <summary>As wide as there is room for, with space above.</summary>
    public static LinearLayout.LayoutParams Below(int above, int height = Wrap)
    {
        LinearLayout.LayoutParams layout = Linear(Fill, height);
        layout.TopMargin = above;
        return layout;
    }

    public const int Fill = ViewGroup.LayoutParams.MatchParent;
    public const int Wrap = ViewGroup.LayoutParams.WrapContent;
}
