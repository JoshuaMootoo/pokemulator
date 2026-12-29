using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Pokemulator.Core.Input;

namespace Pokemulator.Android;

/// <summary>Lists what each controller button does, and lets the player change it.</summary>
internal sealed class ControllerView : ScrollView
{
    private PressDialog? _press;
    private readonly LinearLayout _rows;
    private readonly CheckBox _hide;

    public ControllerView(Context context, ControllerBindings bindings, bool hideButtons) : base(context)
    {
        Bindings = bindings;
        var content = new LinearLayout(context) { Orientation = Orientation.Vertical };
        int pad = context.Dp(16);
        content.SetPadding(pad, context.Dp(8), pad, context.Dp(8));
        AddView(content);

        string? name = ControllerButtons.ConnectedName();
        content.AddView(Ui.Label(context, name is null ? "No controller connected. Pair one in your phone's Bluetooth settings, or plug it in."
            : $"Connected: {name}", 13, name is null ? Ui.Muted : Ui.Good));
        _hide = new CheckBox(context) { Text = "Hide the on-screen buttons while I use a controller", Checked = hideButtons };
        _hide.SetTextColor(Ui.Text);
        content.AddView(_hide);
        content.AddView(Ui.Label(context, "Tap one to change it", 14, Ui.Good, bold: true), Ui.Linear(Ui.Wrap, Ui.Wrap, 0, context.Dp(6)));
        _rows = new LinearLayout(context) { Orientation = Orientation.Vertical };
        content.AddView(_rows);
        content.AddView(Ui.Button(context, "Reset all", () => { Bindings = ControllerButtons.Defaults; Refresh(); }),
            Ui.Linear(Ui.Fill, context.Dp(40), 0, context.Dp(6)));
        Refresh();
    }

    public ControllerBindings Bindings { get; private set; }

    public bool HideButtons => _hide.Checked;

    private void Refresh()
    {
        _rows.RemoveAllViews();
        foreach (InputAction action in Enum.GetValues<InputAction>())
        {
            string buttons = string.Join(", ", Bindings.CodesFor(action).Select(ControllerButtons.NameOf));
            Button row = Ui.Button(Context!, $"{action.Describe()}:  {(buttons.Length == 0 ? "not set" : buttons)}", () => Change(action));
            row.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
            _rows.AddView(row, Ui.Linear(Ui.Fill, Context!.Dp(42), 0, Context!.Dp(2)));
        }
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        _press?.Dismiss();
    }

    private void Change(InputAction action)
    {
        _press = new PressDialog(Context!, action, code =>
        {
            if (code is { } pressed)
                Bindings.Bind(pressed, action);
            else
                Bindings.Clear(action);
            Refresh();
        });
        _press.Show();
    }

    /// <summary>Waits for the player to press something. Gives null if they choose to leave the action without a button.</summary>
    private sealed class PressDialog : Dialog
    {
        private readonly Action<int?> _chosen;

        public PressDialog(Context context, InputAction action, Action<int?> chosen) : base(context)
        {
            _chosen = chosen;
            RequestWindowFeature((int)WindowFeatures.NoTitle);
            var content = new LinearLayout(context) { Orientation = Orientation.Vertical, Background = Ui.Rounded(context, Ui.Panel) };
            int pad = context.Dp(20);
            content.SetPadding(pad, pad, pad, pad);
            content.AddView(Ui.Label(context, $"Press a controller button for: {action.Describe()}", 16));
            var buttons = new LinearLayout(context);
            buttons.AddView(Ui.Button(context, "Leave unset", () => Choose(null)), Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
            buttons.AddView(Ui.Button(context, "Cancel", Dismiss), Ui.Linear(0, context.Dp(40), 1, context.Dp(3)));
            content.AddView(buttons, Ui.Linear(Ui.Fill, Ui.Wrap, 0, context.Dp(8)));
            SetContentView(content);
            Window!.SetBackgroundDrawable(new ColorDrawable(Color.Transparent)); // Lets the rounded corners show.
        }

        public override bool DispatchKeyEvent(KeyEvent e)
        {
            if (!ControllerButtons.CanBind(e.KeyCode))
                return base.DispatchKeyEvent(e);
            // Acts on release, so that the release does not press something in the screen behind.
            if (e.Action == KeyEventActions.Up)
                Choose((int)e.KeyCode);
            return true;
        }

        public override bool DispatchGenericMotionEvent(MotionEvent e)
        {
            if (!ControllerButtons.IsStickMove(e))
                return base.DispatchGenericMotionEvent(e);
            int code = ControllerButtons.Held(e).FirstOrDefault();
            if (code != 0)
                Choose(code);
            return true;
        }

        private void Choose(int? code)
        {
            if (!IsShowing)
                return;
            Dismiss();
            _chosen(code);
        }
    }
}
