using Android.Content;
using Android.Graphics;
using Android.Views;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Android;

/// <summary>On-screen buttons. Every finger is tracked, so sliding and pressing several at once both work.</summary>
internal sealed class GamepadView(Context context, bool overlay) : View(context)
{
    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private readonly List<(RectF Bounds, GbaKeys Key, string Label)> _buttons = [];
    private PointF _pad = new();
    private float _padRadius;
    private GbaKeys _pressed;

    public event Action<GbaKeys>? KeysChanged;

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        float unit = Math.Min(w / 9f, h / 7f);
        if (overlay)
            unit = Math.Min(unit, Context!.Dp(52));

        float middle = overlay ? h - unit * 2.6f : h * 0.52f;
        _padRadius = unit * 1.75f;
        _pad = new PointF(unit * 2.1f, middle);

        _buttons.Clear();
        float face = unit * 0.85f;
        AddCircle(w - unit * 1.2f, middle - unit * 0.6f, face, GbaKeys.A, "A");
        AddCircle(w - unit * 3.1f, middle + unit * 0.6f, face, GbaKeys.B, "B");

        float shoulderTop = overlay ? middle - unit * 3.4f : unit * 0.15f;
        AddBox(unit * 0.3f, shoulderTop, unit * 2.4f, unit * 0.95f, GbaKeys.L, "L");
        AddBox(w - unit * 2.7f, shoulderTop, unit * 2.4f, unit * 0.95f, GbaKeys.R, "R");

        float menuTop = h - unit * 0.95f;
        AddBox(w / 2f - unit * 1.95f, menuTop, unit * 1.8f, unit * 0.7f, GbaKeys.Select, "Select");
        AddBox(w / 2f + unit * 0.15f, menuTop, unit * 1.8f, unit * 0.7f, GbaKeys.Start, "Start");
    }

    private void AddCircle(float x, float y, float radius, GbaKeys key, string label) =>
        _buttons.Add((new RectF(x - radius, y - radius, x + radius, y + radius), key, label));

    private void AddBox(float x, float y, float width, float height, GbaKeys key, string label) =>
        _buttons.Add((new RectF(x, y, x + width, y + height), key, label));

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
            return false;

        int lifted = e.ActionMasked is MotionEventActions.PointerUp ? e.ActionIndex : -1;
        GbaKeys keys = GbaKeys.None;
        if (e.ActionMasked is not (MotionEventActions.Up or MotionEventActions.Cancel))
        {
            for (int i = 0; i < e.PointerCount; i++)
            {
                if (i != lifted)
                    keys |= KeysAt(e.GetX(i), e.GetY(i));
            }
        }
        // In landscape the pad covers the game, so let touches that miss it reach what is underneath.
        if (e.ActionMasked == MotionEventActions.Down && keys == GbaKeys.None && overlay)
            return false;
        SetPressed(keys);
        return true;
    }

    public void Release() => SetPressed(GbaKeys.None);

    private void SetPressed(GbaKeys keys)
    {
        if (keys == _pressed)
            return;
        if ((keys & ~_pressed) != 0)
            PerformHapticFeedback(FeedbackConstants.VirtualKey);
        _pressed = keys;
        KeysChanged?.Invoke(keys);
        Invalidate();
    }

    private GbaKeys KeysAt(float x, float y)
    {
        float slack = Context!.Dp(8); // Fingers are not precise.
        foreach ((RectF bounds, GbaKeys key, _) in _buttons)
        {
            if (x >= bounds.Left - slack && x <= bounds.Right + slack && y >= bounds.Top - slack && y <= bounds.Bottom + slack)
                return key;
        }

        float dx = x - _pad.X, dy = y - _pad.Y;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        if (distance > _padRadius * 1.35f || distance < _padRadius * 0.18f)
            return GbaKeys.None;

        // Eight directions. A diagonal needs both axes to be at least 0.42 of the way out (about 25 degrees).
        GbaKeys keys = GbaKeys.None;
        if (MathF.Abs(dx) > distance * 0.42f)
            keys |= dx > 0 ? GbaKeys.Right : GbaKeys.Left;
        if (MathF.Abs(dy) > distance * 0.42f)
            keys |= dy > 0 ? GbaKeys.Down : GbaKeys.Up;
        return keys;
    }

    protected override void OnDraw(Canvas canvas)
    {
        float arm = _padRadius * 0.36f;
        DrawArm(canvas, -arm, -_padRadius, arm, -arm, GbaKeys.Up);
        DrawArm(canvas, -arm, arm, arm, _padRadius, GbaKeys.Down);
        DrawArm(canvas, -_padRadius, -arm, -arm, arm, GbaKeys.Left);
        DrawArm(canvas, arm, -arm, _padRadius, arm, GbaKeys.Right);
        SetFill(false);
        canvas.DrawRect(_pad.X - arm, _pad.Y - arm, _pad.X + arm, _pad.Y + arm, _paint);

        foreach ((RectF bounds, GbaKeys key, string label) in _buttons)
        {
            SetFill((_pressed & key) != 0);
            canvas.DrawRoundRect(bounds, bounds.Height() / 2, bounds.Height() / 2, _paint);
            _paint.Color = Ui.Text;
            _paint.TextSize = bounds.Height() * (label.Length > 1 ? 0.42f : 0.5f);
            canvas.DrawText(label, bounds.CenterX(), bounds.CenterY() - (_paint.Ascent() + _paint.Descent()) / 2, _paint);
        }
    }

    private void DrawArm(Canvas canvas, float left, float top, float right, float bottom, GbaKeys key)
    {
        SetFill((_pressed & key) != 0);
        float corner = _padRadius * 0.1f;
        canvas.DrawRoundRect(_pad.X + left, _pad.Y + top, _pad.X + right, _pad.Y + bottom, corner, corner, _paint);
    }

    private void SetFill(bool pressed)
    {
        _paint.Color = pressed ? Ui.Good : Ui.Raised;
        _paint.Alpha = overlay ? 150 : 255;
    }
}
