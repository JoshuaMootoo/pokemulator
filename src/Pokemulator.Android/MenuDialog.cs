using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;

namespace Pokemulator.Android;

/// <summary>A question or a menu over the screen, in the app's own look.</summary>
internal sealed class MenuDialog : Dialog
{
    private const float Widest = 480, Margin = 12;

    private readonly LinearLayout _frame, _buttons;
    private Button? _main;

    public MenuDialog(Context context, string? title = null) : base(context)
    {
        RequestWindowFeature((int)WindowFeatures.NoTitle);
        _frame = Ui.Framed(Ui.Column(context), 16);
        _frame.Clickable = true;
        _buttons = new LinearLayout(context);
        if (title is not null)
            _frame.AddView(Ui.Heading(context, title, 18), Ui.Linear(Ui.Fill, Ui.Wrap));
    }

    /// <summary>What the main button does instead of closing.</summary>
    public Action? MainClicked { get; set; }

    public MenuDialog Message(string text) => Content(Ui.Scrolling(Ui.Label(Context, text, 15)));

    /// <summary>Goes under what is there already, and shrinks if there is not enough room.</summary>
    public MenuDialog Content(View content)
    {
        LinearLayout.LayoutParams layout = Ui.Below(Context.Dp(8));
        layout.Weight = 1;
        _frame.AddView(content, layout);
        return this;
    }

    /// <summary>A button as wide as the dialog, under what is there already. It does not close the dialog.</summary>
    public MenuDialog Wide(string label, Action clicked)
    {
        _frame.AddView(Ui.Button(Context, label, clicked), Ui.Below(Context.Dp(12), Context.Dp(46)));
        return this;
    }

    /// <summary>Lines to pick one of, which also closes the dialog.</summary>
    /// <param name="chosen">The one that is picked now, or -1.</param>
    public MenuDialog Items(IEnumerable<string> labels, Action<int> picked, int chosen = -1)
    {
        LinearLayout list = Ui.Column(Context);
        foreach ((string label, int i) in labels.Select((l, i) => (l, i)))
            list.AddView(MenuRow.Create(Context, label, i == chosen, () => { Dismiss(); picked(i); }));
        return Content(Ui.Scrolling(list));
    }

    public MenuDialog Main(string label, Action? clicked = null)
    {
        _main = AddButton(label, ButtonKind.Main, () =>
        {
            if (MainClicked is { } instead)
            {
                instead();
                return;
            }
            Dismiss();
            clicked?.Invoke();
        });
        return this;
    }

    public MenuDialog Other(string label, Action? clicked = null)
    {
        AddButton(label, ButtonKind.Slot, () => { Dismiss(); clicked?.Invoke(); });
        return this;
    }

    public MenuDialog OrCancel() => Other("Cancel");

    /// <summary>Makes the player press a button.</summary>
    public MenuDialog Required()
    {
        SetCancelable(false);
        return this;
    }

    private Button AddButton(string label, ButtonKind kind, Action clicked)
    {
        Button button = Ui.Button(Context, label, clicked, kind);
        LinearLayout.LayoutParams layout = Ui.Linear(0, Context.Dp(46), 1);
        // The main button goes last, on the right.
        if (_buttons.ChildCount > 0)
            layout.RightMargin = Context.Dp(8);
        _buttons.AddView(button, 0, layout);
        return button;
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (_buttons.ChildCount > 0)
            _frame.AddView(_buttons, Ui.Below(Context.Dp(14)));
        SetContentView(_frame);
        Window!.SetBackgroundDrawable(new ColorDrawable(Color.Transparent)); // The frame has corners of its own.
        int width = Math.Min(Context.Resources!.DisplayMetrics!.WidthPixels - Context.Dp(Margin) * 2, Context.Dp(Widest));
        Window.SetLayout(width, Ui.Wrap);
        Window.SetSoftInputMode(SoftInput.AdjustResize);
    }
}

/// <summary>A line of a menu, with a mark beside the one that is picked.</summary>
internal static class MenuRow
{
    /// <param name="picture">Something to show before the text.</param>
    public static View Create(Context context, string label, bool isChosen, Action clicked, Drawable? picture = null)
    {
        LinearLayout row = Ui.Row(context);
        row.Background = Ui.Pressable(context, ButtonKind.Row);
        (row.Background as RippleDrawable)?.SetDrawable(0, new ColorDrawable(Color.Transparent));
        row.SetMinimumHeight(context.Dp(46));
        var mark = new ImageView(context);
        if (isChosen)
            mark.SetImageDrawable(new PixelDrawable(Core.Look.PixelArt.Cursor, _ => Ui.Accent, context.Dp(14)));
        mark.SetScaleType(ImageView.ScaleType.Center);
        row.AddView(mark, Ui.Linear(context.Dp(20), context.Dp(20)));
        if (picture is not null)
        {
            var image = new ImageView(context);
            image.SetImageDrawable(picture);
            LinearLayout.LayoutParams beside = Ui.Linear(context.Dp(22), context.Dp(22));
            beside.RightMargin = context.Dp(8);
            row.AddView(image, beside);
        }
        row.AddView(Ui.Label(context, label, 16), Ui.Linear(0, Ui.Wrap, 1));
        row.ContentDescription = isChosen ? $"{label}, chosen" : label;
        row.Click += (_, _) => clicked();
        return row;
    }
}

/// <summary>A button that opens a list to pick from, right under it.</summary>
internal sealed class DropDown : Button
{
    private readonly Func<int, Drawable?>? _pictureOf;
    private readonly string _name;
    private readonly IReadOnlyList<string> _labels;
    private readonly Action<int> _picked;
    private PopupWindow? _open;
    private int _chosen;

    /// <param name="name">What is being picked, for screen readers.</param>
    /// <param name="pictureOf">Something to show beside each line.</param>
    public DropDown(Context context, string name, IReadOnlyList<string> labels, Action<int> picked, Func<int, Drawable?>? pictureOf = null) : base(context)
    {
        (_name, _labels, _picked, _pictureOf) = (name, labels, picked, pictureOf);
        Ui.Styled(this, 15, Ui.Shade(Ui.Look.OnSlot));
        SetAllCaps(false);
        Background = Ui.Pressable(context, ButtonKind.Slot);
        Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
        SetMinHeight(0);
        SetMinimumHeight(0);
        SetPadding(context.Dp(12), 0, context.Dp(12), 0);
        StateListAnimator = null;
        var arrow = new PixelDrawable(["kkkkkkk", ".kkkkk.", "..kkk..", "...k..."], _ => Ui.Shade(Ui.Look.OnSlot), context.Dp(14));
        SetCompoundDrawablesWithIntrinsicBounds(null, null, arrow, null);
        CompoundDrawablePadding = context.Dp(6);
        Ui.OneLine(this);
        Click += (_, _) => Open();
    }

    public int Chosen
    {
        get => _chosen;
        set
        {
            _chosen = value;
            Text = value >= 0 && value < _labels.Count ? _labels[value] : "Other";
            ContentDescription = $"{_name}: {Text}";
        }
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        _open?.Dismiss();
    }

    private void Open()
    {
        Context context = Context!;
        LinearLayout list = Ui.Column(context);
        for (int i = 0; i < _labels.Count; i++)
        {
            int choice = i;
            list.AddView(MenuRow.Create(context, _labels[i], i == _chosen, () =>
            {
                _open?.Dismiss();
                Chosen = choice;
                _picked(choice);
            }, _pictureOf?.Invoke(i)));
        }
        ScrollView scroll = Ui.Framed(Ui.Scrolling(list), 10);
        scroll.Elevation = context.Dp(6);
        int width = Math.Max(Width, context.Dp(200));
        scroll.Measure(MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly), MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
        _open = new PopupWindow(scroll, width, scroll.MeasuredHeight, focusable: true) { OutsideTouchable = true };
        _open.Height = Math.Min(scroll.MeasuredHeight, _open.GetMaxAvailableHeight(this));
        _open.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));
        _open.ShowAsDropDown(this, 0, 0, GravityFlags.End);
    }
}
