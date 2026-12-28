using Android.Views;
using Pokemulator.Core.Input;

namespace Pokemulator.Android;

/// <summary>How Android's controllers and keyboards are numbered, named and set up to begin with.</summary>
internal static class ControllerButtons
{
    // Android has no key codes for stick directions, so these are our own. Up, down, left, right.
    private const int LeftStick = 1000, RightStick = 1010;
    private const float TriggerPressed = 0.5f;

    public static ControllerBindings Defaults => new(new Dictionary<int, InputAction>
    {
        [(int)Keycode.DpadUp] = InputAction.Up, [(int)Keycode.DpadDown] = InputAction.Down,
        [(int)Keycode.DpadLeft] = InputAction.Left, [(int)Keycode.DpadRight] = InputAction.Right,
        [LeftStick] = InputAction.Up, [LeftStick + 1] = InputAction.Down,
        [LeftStick + 2] = InputAction.Left, [LeftStick + 3] = InputAction.Right,
        [(int)Keycode.ButtonA] = InputAction.A, [(int)Keycode.ButtonB] = InputAction.B,
        [(int)Keycode.ButtonX] = InputAction.X, [(int)Keycode.ButtonY] = InputAction.Y,
        [(int)Keycode.ButtonL1] = InputAction.L, [(int)Keycode.ButtonR1] = InputAction.R,
        [(int)Keycode.ButtonStart] = InputAction.Start, [(int)Keycode.ButtonSelect] = InputAction.Select,
        [(int)Keycode.ButtonL2] = InputAction.Menu, [(int)Keycode.ButtonR2] = InputAction.Speed,

        [(int)Keycode.X] = InputAction.A, [(int)Keycode.Z] = InputAction.B,
        [(int)Keycode.D] = InputAction.X, [(int)Keycode.C] = InputAction.Y,
        [(int)Keycode.A] = InputAction.L, [(int)Keycode.S] = InputAction.R,
        [(int)Keycode.Enter] = InputAction.Start, [(int)Keycode.Del] = InputAction.Select,
    });

    /// <summary>Whether a key can be given an action. The phone's own buttons keep their jobs.</summary>
    public static bool CanBind(Keycode key) => key is not (Keycode.Unknown or Keycode.Back or Keycode.Home or Keycode.Power
        or Keycode.VolumeUp or Keycode.VolumeDown or Keycode.VolumeMute or Keycode.AppSwitch);

    public static bool IsController(InputEvent e) =>
        e.IsFromSource(InputSourceType.Gamepad) || e.IsFromSource(InputSourceType.Joystick);

    public static bool IsStickMove(MotionEvent e) =>
        e.IsFromSource(InputSourceType.Joystick) && e.ActionMasked == MotionEventActions.Move;

    /// <summary>Every direction and trigger held in a <see cref="IsStickMove"/> event.</summary>
    public static IEnumerable<int> Held(MotionEvent e)
    {
        foreach (int code in ControllerState.StickDirections(e.GetAxisValue(Axis.X), e.GetAxisValue(Axis.Y), LeftStick))
            yield return code;
        foreach (int code in ControllerState.StickDirections(e.GetAxisValue(Axis.Z), e.GetAxisValue(Axis.Rz), RightStick))
            yield return code;

        // Most D-pads and triggers arrive this way. Treat them as the matching buttons.
        float x = e.GetAxisValue(Axis.HatX), y = e.GetAxisValue(Axis.HatY);
        if (y != 0)
            yield return (int)(y < 0 ? Keycode.DpadUp : Keycode.DpadDown);
        if (x != 0)
            yield return (int)(x < 0 ? Keycode.DpadLeft : Keycode.DpadRight);
        if (Math.Max(e.GetAxisValue(Axis.Ltrigger), e.GetAxisValue(Axis.Brake)) > TriggerPressed)
            yield return (int)Keycode.ButtonL2;
        if (Math.Max(e.GetAxisValue(Axis.Rtrigger), e.GetAxisValue(Axis.Gas)) > TriggerPressed)
            yield return (int)Keycode.ButtonR2;
    }

    public static string? ConnectedName() => InputDevice.GetDeviceIds()?
        .Select(InputDevice.GetDevice)
        .FirstOrDefault(d => d is { IsVirtual: false } && (d.SupportsSource(InputSourceType.Gamepad) || d.SupportsSource(InputSourceType.Joystick)))
        ?.Name;

    public static string NameOf(int code)
    {
        if (code >= LeftStick)
        {
            string stick = code >= RightStick ? "Right" : "Left";
            return $"{stick} stick {new[] { "up", "down", "left", "right" }[code % 10]}";
        }
        string name = ((Keycode)code).ToString();
        if (name.StartsWith("Dpad"))
            return $"D-pad {name[4..].ToLowerInvariant()}";
        return name.StartsWith("Button") ? $"{name[6..]} button" : $"keyboard {name}";
    }

    public static string NameOf(InputAction action) => action switch
    {
        InputAction.Speed => "Change speed",
        InputAction.Menu => "Open menu",
        InputAction.States => "Open save states",
        InputAction.Tracker => "Open or close tracker",
        _ => action.ToString(),
    };
}
