using Android.Content;
using Android.Graphics;
using Android.Views;
using Path = Android.Graphics.Path;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Input;
using Pokemulator.Core.Look;

namespace Pokemulator.Android;

/// <summary>On-screen buttons. Every finger is tracked, so sliding and pressing several at once both work.</summary>
/// <param name="isTouchScreen">Whether a point in this view is over a DS game's lower screen.</param>
/// <param name="isSwap">Whether it is over the small screen, which swaps the two.</param>
internal sealed class GamepadView(Context context, ScreenShape shape, GameConsole console, bool hasShoulderButtons, ButtonLayout layout,
    Func<PointF, bool> isTouchScreen, Func<PointF, bool> isSwap) : View(context)
{
    private readonly bool _overlay = shape == ScreenShape.Sideways;
    private const string Pad = "Pad";
    private readonly MenuColours _look = Ui.Look;

    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private readonly List<Control> _controls = [];
    private readonly TapFinder _taps = new(context.Dp(12));
    private GameKeys _pressed;
    private bool _editing;
    private Control? _selected;
    private float _grabX, _grabY;
    private int? _pen;

    public event Action<GameKeys>? KeysChanged;

    /// <summary>
    /// Raised with a finger that is on the DS's lower screen and none of the buttons, or null when it lifts. The screen can be
    /// underneath, and the buttons would otherwise keep every finger that comes after the first.
    /// </summary>
    public event Action<PointF?>? PenMoved;

    /// <summary>Raised when the small one of the DS's screens is tapped.</summary>
    public event Action? SwapTapped;

    /// <summary>Raised when a place with no button is tapped. The game's picture can be underneath.</summary>
    public event Action<PointF>? Tapped;

    /// <summary>Raised while editing when a different button is touched.</summary>
    public event Action? SelectionChanged;

    public ButtonLayout Arrangement => layout;

    /// <summary>While on, buttons are dragged instead of pressed.</summary>
    public bool Editing
    {
        get => _editing;
        set
        {
            Release();
            _editing = value;
            _selected = null;
            Invalidate();
        }
    }

    public string? SelectedName => _selected?.Name switch { null => null, Pad => "D-pad", { } name => name };

    public float SelectedScale
    {
        get => _selected?.Scale ?? 1;
        set
        {
            if (_selected is { } control)
                Place(control, control.X, control.Y, value);
        }
    }

    public float Opacity
    {
        get => layout.Opacity ?? (_overlay ? 0.6f : 1);
        set
        {
            layout.Opacity = value;
            Invalidate();
        }
    }

    public void ResetLayout()
    {
        layout.Reset();
        _selected = null;
        Arrange();
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        Arrange();
    }

    private void Arrange()
    {
        int w = Width, h = Height;
        if (w == 0 || h == 0)
            return;
        float unit = PlayLayout.ButtonUnit(shape, Context!.Resources!.DisplayMetrics!.Density, w, h);
        float middle = _overlay ? h - unit * 2.6f : h * 0.52f;
        float shoulder = (_overlay ? middle - unit * 3.4f : unit * 0.15f) + unit * 0.475f;
        float menu = h - unit * 0.6f;

        string? selected = _selected?.Name;
        _controls.Clear();
        if (console == GameConsole.Ds)
        {
            float size = unit * 1.3f, right = w - unit * 2.05f;
            Add("A", GameKeys.A, right + unit * 1.2f, middle, size, size);
            Add("B", GameKeys.B, right, middle + unit * 1.2f, size, size);
            Add("X", GameKeys.X, right, middle - unit * 1.2f, size, size);
            Add("Y", GameKeys.Y, right - unit * 1.2f, middle, size, size);
        }
        else
        {
            Add("A", GameKeys.A, w - unit * 1.2f, middle - unit * 0.6f, unit * 1.7f, unit * 1.7f);
            Add("B", GameKeys.B, w - unit * 3.1f, middle + unit * 0.6f, unit * 1.7f, unit * 1.7f);
        }
        if (hasShoulderButtons)
        {
            Add("L", GameKeys.L, unit * 1.5f, shoulder, unit * 2.4f, unit * 0.95f);
            Add("R", GameKeys.R, w - unit * 1.5f, shoulder, unit * 2.4f, unit * 0.95f);
        }
        if (_overlay && (console == GameConsole.Ds || !layout.HasCentredMenuButtons))
        {
            // Under the other buttons, so that nothing covers the picture or its menus in the middle.
            Add("Select", GameKeys.Select, unit * 2.1f, h - unit * 0.37f, unit * 1.8f, unit * 0.7f);
            Add("Start", GameKeys.Start, w - unit * 2.05f, h - unit * 0.37f, unit * 1.8f, unit * 0.7f);
        }
        else
        {
            Add("Select", GameKeys.Select, w / 2f - unit * 1.05f, menu, unit * 1.8f, unit * 0.7f);
            Add("Start", GameKeys.Start, w / 2f + unit * 1.05f, menu, unit * 1.8f, unit * 0.7f);
        }
        Add(Pad, GameKeys.None, unit * 2.1f, middle, unit * 3.5f, unit * 3.5f);
        _selected = _controls.Find(c => c.Name == selected);
        Invalidate();

        void Add(string name, GameKeys key, float x, float y, float width, float height)
        {
            var control = new Control(name, key, width, height) { X = x, Y = y };
            if (layout[name] is { } place)
                control.MoveTo(place.X * w, place.Y * h, place.Scale, w, h);
            _controls.Add(control);
        }
    }

    private void Place(Control control, float x, float y, float scale)
    {
        control.MoveTo(x, y, scale, Width, Height);
        layout[control.Name] = new ButtonPlace(control.X / Width, control.Y / Height, control.Scale);
        Invalidate();
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
            return false;
        if (_editing)
        {
            Edit(e);
            return _selected is not null; // Otherwise the game's picture gets a turn.
        }

        if (e.ActionMasked is MotionEventActions.Down or MotionEventActions.PointerDown)
        {
            var point = new PointF(e.GetX(e.ActionIndex), e.GetY(e.ActionIndex));
            if (ControlAt(point.X, point.Y) is null && isSwap(point))
            {
                PerformHapticFeedback(FeedbackConstants.VirtualKey);
                SwapTapped?.Invoke();
            }
        }
        FollowPen(e);
        FindTap(e);
        int lifted = e.ActionMasked is MotionEventActions.PointerUp ? e.ActionIndex : -1;
        GameKeys keys = GameKeys.None;
        if (e.ActionMasked is not (MotionEventActions.Up or MotionEventActions.Cancel))
        {
            for (int i = 0; i < e.PointerCount; i++)
            {
                if (i != lifted && e.GetPointerId(i) != _pen)
                    keys |= KeysAt(e.GetX(i), e.GetY(i));
            }
        }
        SetPressed(keys);
        return true;
    }

    private void FindTap(MotionEvent e)
    {
        int finger = e.GetPointerId(e.ActionIndex);
        var point = new PointF(e.GetX(e.ActionIndex), e.GetY(e.ActionIndex));
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down or MotionEventActions.PointerDown when ControlAt(point.X, point.Y) is null:
                _taps.Down(finger, point.X, point.Y, e.EventTime);
                break;
            case MotionEventActions.Up or MotionEventActions.PointerUp when _taps.Up(finger, point.X, point.Y, e.EventTime):
                Tapped?.Invoke(point);
                break;
            case MotionEventActions.Cancel:
                _taps.Cancel();
                break;
        }
    }

    /// <summary>A finger that starts on the lower screen, away from the buttons, stays the pen until it lifts, even if it crosses one.</summary>
    private void FollowPen(MotionEvent e)
    {
        if (console != GameConsole.Ds)
            return;
        int id = e.GetPointerId(e.ActionIndex);
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down or MotionEventActions.PointerDown
                when _pen is null && ControlAt(e.GetX(e.ActionIndex), e.GetY(e.ActionIndex)) is null
                    && isTouchScreen(new PointF(e.GetX(e.ActionIndex), e.GetY(e.ActionIndex))):
                _pen = id;
                break;
            case MotionEventActions.Up or MotionEventActions.Cancel:
            case MotionEventActions.PointerUp when id == _pen:
                LiftPen();
                return;
        }
        if (_pen is { } pen && e.FindPointerIndex(pen) is >= 0 and int index)
            PenMoved?.Invoke(new PointF(e.GetX(index), e.GetY(index)));
    }

    private void LiftPen()
    {
        if (_pen is null)
            return;
        _pen = null;
        PenMoved?.Invoke(null);
    }

    private void Edit(MotionEvent e)
    {
        float x = e.GetX(), y = e.GetY();
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _selected = ControlAt(x, y);
                if (_selected is { } touched)
                    (_grabX, _grabY) = (touched.X - x, touched.Y - y);
                SelectionChanged?.Invoke();
                Invalidate();
                break;
            case MotionEventActions.Move when _selected is { } held:
                Place(held, x + _grabX, y + _grabY, held.Scale);
                break;
        }
    }

    public void Release()
    {
        LiftPen();
        SetPressed(GameKeys.None);
    }

    private void SetPressed(GameKeys keys)
    {
        if (keys == _pressed)
            return;
        if ((keys & ~_pressed) != 0)
            PerformHapticFeedback(FeedbackConstants.VirtualKey);
        _pressed = keys;
        KeysChanged?.Invoke(keys);
        Invalidate();
    }

    private GameKeys KeysAt(float x, float y)
    {
        if (ControlAt(x, y) is not { } control)
            return GameKeys.None;
        if (control.Name != Pad)
            return control.Key;

        float dx = x - control.X, dy = y - control.Y;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        if (distance < control.Width * 0.09f)
            return GameKeys.None;

        // Eight directions. A diagonal needs both axes to be at least 0.42 of the way out (about 25 degrees).
        GameKeys keys = GameKeys.None;
        if (MathF.Abs(dx) > distance * 0.42f)
            keys |= dx > 0 ? GameKeys.Right : GameKeys.Left;
        if (MathF.Abs(dy) > distance * 0.42f)
            keys |= dy > 0 ? GameKeys.Down : GameKeys.Up;
        return keys;
    }

    /// <summary>The nearest control within reach, because fingers are not precise.</summary>
    private Control? ControlAt(float x, float y)
    {
        float slack = Context!.Dp(8);
        return _controls
            .Select(c => (Control: c, Distance: c.DistanceTo(x, y)))
            .Where(c => c.Distance <= (c.Control.Name == Pad ? c.Control.Width * 0.175f : slack))
            .OrderBy(c => c.Distance)
            .Select(c => c.Control)
            .FirstOrDefault();
    }

    protected override void OnDraw(Canvas canvas)
    {
        foreach (Control control in _controls)
        {
            if (control.Name == Pad)
                DrawPad(canvas, control);
            else
                DrawButton(canvas, control);
        }

        if (_selected is { } selected)
        {
            RectF bounds = selected.Bounds;
            _paint.SetStyle(Paint.Style.Stroke);
            _paint.StrokeWidth = Context!.Dp(2);
            _paint.Color = Ui.Accent;
            canvas.DrawRect(bounds, _paint);
            _paint.SetStyle(Paint.Style.Fill);
        }
    }

    private void DrawButton(Canvas canvas, Control control)
    {
        RectF bounds = control.Bounds;
        bool isRound = control.Name.Length == 1 && control.Width == control.Height;
        float corner = isRound ? bounds.Height() / 2 : _look.Style switch
        {
            MenuStyle.GameBoy => 0,
            MenuStyle.Advance => bounds.Height() * 0.2f,
            _ => bounds.Height() / 2,
        };
        bool isMain = control.Name is "A" or "B";
        SetColor((_pressed & control.Key) != 0 ? _look.Accent : isMain ? _look.Action : _look.Slot);
        canvas.DrawRoundRect(bounds, corner, corner, _paint);
        if (isMain)
        {
            // A ring just inside the edge.
            _paint.SetStyle(Paint.Style.Stroke);
            _paint.StrokeWidth = bounds.Height() * 0.035f;
            SetColor(_look.OnAction, 0.55f);
            float inset = bounds.Height() * 0.08f;
            canvas.DrawRoundRect(bounds.Left + inset, bounds.Top + inset, bounds.Right - inset, bounds.Bottom - inset, corner, corner, _paint);
            _paint.SetStyle(Paint.Style.Fill);
        }
        SetColor((_pressed & control.Key) != 0 ? _look.Card : isMain ? _look.OnAction : _look.OnSlot);
        _paint.SetTypeface(control.Name.Length > 1 ? Ui.Plain : Ui.Titles);
        _paint.TextSize = bounds.Height() * (control.Name.Length > 1 ? 0.42f : 0.44f) * Ui.FontScale(control.Name.Length == 1);
        canvas.DrawText(control.Name, control.X, control.Y - (_paint.Ascent() + _paint.Descent()) / 2, _paint);
    }

    private void DrawPad(Canvas canvas, Control pad)
    {
        float radius = pad.Width / 2, arm = radius * 0.36f, corner = _look.Style == MenuStyle.GameBoy ? 0 : radius * 0.1f;
        using var cross = new Path();
        using var across = new Path();
        cross.AddRoundRect(pad.X - arm, pad.Y - radius, pad.X + arm, pad.Y + radius, corner, corner, Path.Direction.Cw!);
        across.AddRoundRect(pad.X - radius, pad.Y - arm, pad.X + radius, pad.Y + arm, corner, corner, Path.Direction.Cw!);
        cross.InvokeOp(across, Path.Op.Union!);
        SetColor(_look.Slot);
        canvas.DrawPath(cross, _paint);
        LightArm(-arm, -radius, arm, -arm, GameKeys.Up);
        LightArm(-arm, arm, arm, radius, GameKeys.Down);
        LightArm(-radius, -arm, -arm, arm, GameKeys.Left);
        LightArm(arm, -arm, radius, arm, GameKeys.Right);

        void LightArm(float left, float top, float right, float bottom, GameKeys key)
        {
            if ((_pressed & key) == 0)
                return;
            canvas.Save();
            canvas.ClipRect(pad.X + left, pad.Y + top, pad.X + right, pad.Y + bottom);
            SetColor(_look.Accent);
            canvas.DrawPath(cross, _paint);
            canvas.Restore();
        }
    }

    private void SetColor(uint color, float share = 1)
    {
        _paint.Color = Ui.Shade(color);
        _paint.Alpha = (int)(Opacity * share * 255);
    }

    private sealed class Control(string name, GameKeys key, float baseWidth, float baseHeight)
    {
        public string Name => name;
        public GameKeys Key => key;
        public float X { get; set; }
        public float Y { get; set; }
        public float Scale { get; private set; } = 1;
        public float Width => baseWidth * Scale;
        public float Height => baseHeight * Scale;
        public RectF Bounds => new(X - Width / 2, Y - Height / 2, X + Width / 2, Y + Height / 2);

        /// <summary>Moves and resizes, keeping the whole control inside the area.</summary>
        public void MoveTo(float x, float y, float scale, float areaWidth, float areaHeight)
        {
            (X, Y, Scale) = ButtonPlace.Fit(x, y, scale, baseWidth, baseHeight, areaWidth, areaHeight);
        }

        /// <summary>How far a point is outside the control, or 0 inside it.</summary>
        public float DistanceTo(float x, float y)
        {
            float dx = Math.Max(0, Math.Abs(x - X) - Width / 2), dy = Math.Max(0, Math.Abs(y - Y) - Height / 2);
            return MathF.Sqrt(dx * dx + dy * dy);
        }
    }
}
