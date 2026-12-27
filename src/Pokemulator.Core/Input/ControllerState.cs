using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Input;

/// <summary>
/// Turns what a controller reports into game keys and app actions. Many controllers report a trigger or D-pad both as
/// a button and as an axis, so the two are kept apart and an action only starts once.
/// </summary>
public sealed class ControllerState(ControllerBindings bindings)
{
    private readonly HashSet<int> _buttons = [];
    private HashSet<int> _axes = [];
    private HashSet<InputAction> _active = [];

    public GbaKeys Keys { get; private set; }

    /// <summary>Returns the actions that have just started.</summary>
    public IReadOnlyList<InputAction> SetButton(int code, bool down)
    {
        if (down)
            _buttons.Add(code);
        else
            _buttons.Remove(code);
        return Update();
    }

    /// <summary>Takes every direction and trigger currently held. Returns the actions that have just started.</summary>
    public IReadOnlyList<InputAction> SetAxes(IEnumerable<int> codes)
    {
        _axes = [.. codes];
        return Update();
    }

    public void Release()
    {
        _buttons.Clear();
        _axes.Clear();
        Update();
    }

    /// <summary>
    /// The directions a stick is pushed in: up, down, left and right are numbered from <paramref name="firstCode"/>.
    /// </summary>
    public static IEnumerable<int> StickDirections(float x, float y, int firstCode)
    {
        const float deadZone = 0.5f, diagonal = 0.42f;
        float distance = MathF.Sqrt(x * x + y * y);
        if (distance < deadZone)
            yield break;
        if (MathF.Abs(y) > distance * diagonal)
            yield return firstCode + (y < 0 ? 0 : 1);
        if (MathF.Abs(x) > distance * diagonal)
            yield return firstCode + (x < 0 ? 2 : 3);
    }

    private IReadOnlyList<InputAction> Update()
    {
        HashSet<InputAction> active = [.. _buttons.Concat(_axes).Select(bindings.Find).OfType<InputAction>()];
        InputAction[] started = [.. active.Except(_active)];
        _active = active;
        Keys = active.Aggregate(GbaKeys.None, (keys, action) => keys | KeyFor(action));
        return started;
    }

    private static GbaKeys KeyFor(InputAction action) => action switch
    {
        InputAction.Up => GbaKeys.Up,
        InputAction.Down => GbaKeys.Down,
        InputAction.Left => GbaKeys.Left,
        InputAction.Right => GbaKeys.Right,
        InputAction.A => GbaKeys.A,
        InputAction.B => GbaKeys.B,
        InputAction.L => GbaKeys.L,
        InputAction.R => GbaKeys.R,
        InputAction.Start => GbaKeys.Start,
        InputAction.Select => GbaKeys.Select,
        _ => GbaKeys.None,
    };
}
