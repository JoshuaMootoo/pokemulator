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

    public GameKeys Keys { get; private set; }

    public InputAction? Find(int code) => bindings.Find(code);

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
        Keys = active.Aggregate(GameKeys.None, (keys, action) => keys | KeyFor(action));
        return started;
    }

    private static GameKeys KeyFor(InputAction action) => action switch
    {
        InputAction.Up => GameKeys.Up,
        InputAction.Down => GameKeys.Down,
        InputAction.Left => GameKeys.Left,
        InputAction.Right => GameKeys.Right,
        InputAction.A => GameKeys.A,
        InputAction.B => GameKeys.B,
        InputAction.X => GameKeys.X,
        InputAction.Y => GameKeys.Y,
        InputAction.L => GameKeys.L,
        InputAction.R => GameKeys.R,
        InputAction.Start => GameKeys.Start,
        InputAction.Select => GameKeys.Select,
        _ => GameKeys.None,
    };
}
