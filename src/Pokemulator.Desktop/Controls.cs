using Avalonia.Input;
using Pokemulator.Core.Input;
using static SDL.SDL_GamepadButton;

namespace Pokemulator.Desktop;

/// <summary>How a PC's keys and controller buttons are numbered, named and set up to begin with.</summary>
internal static class Controls
{
    // Below these are Avalonia's key numbers. Controller buttons follow in SDL's order.
    public const int Pad = 10000, LeftTrigger = 10100, RightTrigger = 10101;

    // Up, down, left, right.
    public const int LeftStick = 11000, RightStick = 11010;

    private static readonly string[] Directions = ["up", "down", "left", "right"];

    public static ControllerBindings Defaults => new(new Dictionary<int, InputAction>
    {
        [(int)Key.Up] = InputAction.Up, [(int)Key.Down] = InputAction.Down,
        [(int)Key.Left] = InputAction.Left, [(int)Key.Right] = InputAction.Right,
        [(int)Key.X] = InputAction.A, [(int)Key.Z] = InputAction.B,
        [(int)Key.D] = InputAction.X, [(int)Key.C] = InputAction.Y,
        [(int)Key.A] = InputAction.L, [(int)Key.S] = InputAction.R,
        [(int)Key.Enter] = InputAction.Start, [(int)Key.Back] = InputAction.Select,
        [(int)Key.Tab] = InputAction.Speed, [(int)Key.Escape] = InputAction.Menu,
        [(int)Key.Q] = InputAction.SwapScreens,
        [(int)Key.F2] = InputAction.Tracker, [(int)Key.F5] = InputAction.States,

        [Pad + (int)SDL_GAMEPAD_BUTTON_DPAD_UP] = InputAction.Up, [Pad + (int)SDL_GAMEPAD_BUTTON_DPAD_DOWN] = InputAction.Down,
        [Pad + (int)SDL_GAMEPAD_BUTTON_DPAD_LEFT] = InputAction.Left, [Pad + (int)SDL_GAMEPAD_BUTTON_DPAD_RIGHT] = InputAction.Right,
        [LeftStick] = InputAction.Up, [LeftStick + 1] = InputAction.Down,
        [LeftStick + 2] = InputAction.Left, [LeftStick + 3] = InputAction.Right,
        [Pad + (int)SDL_GAMEPAD_BUTTON_SOUTH] = InputAction.A, [Pad + (int)SDL_GAMEPAD_BUTTON_EAST] = InputAction.B,
        [Pad + (int)SDL_GAMEPAD_BUTTON_WEST] = InputAction.X, [Pad + (int)SDL_GAMEPAD_BUTTON_NORTH] = InputAction.Y,
        [Pad + (int)SDL_GAMEPAD_BUTTON_LEFT_SHOULDER] = InputAction.L, [Pad + (int)SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER] = InputAction.R,
        [Pad + (int)SDL_GAMEPAD_BUTTON_START] = InputAction.Start, [Pad + (int)SDL_GAMEPAD_BUTTON_BACK] = InputAction.Select,
        [LeftTrigger] = InputAction.Menu, [RightTrigger] = InputAction.Speed,
        [Pad + (int)SDL_GAMEPAD_BUTTON_RIGHT_STICK] = InputAction.SwapScreens,
    });

    /// <summary>Whether a key can be given an action. F11 always changes full screen, and Windows keeps its own keys.</summary>
    public static bool CanBind(Key key) => key is not (Key.None or Key.F11 or Key.LWin or Key.RWin or Key.System or Key.ImeProcessed);

    public static string NameOf(int code) => code switch
    {
        >= RightStick => $"right stick {Directions[code - RightStick]}",
        >= LeftStick => $"left stick {Directions[code - LeftStick]}",
        RightTrigger => "right trigger",
        LeftTrigger => "left trigger",
        >= Pad => NameOfPadButton(code - Pad),
        _ => (Key)code switch
        {
            Key.Enter => "Enter",
            Key.Back => "Backspace",
            Key.Up or Key.Down or Key.Left or Key.Right => $"{(Key)code} arrow",
            >= Key.D0 and <= Key.D9 => $"{code - (int)Key.D0}",
            _ => $"{(Key)code}",
        },
    };

    private static string NameOfPadButton(int button) => (SDL.SDL_GamepadButton)button switch
    {
        SDL_GAMEPAD_BUTTON_SOUTH => "controller A (bottom)",
        SDL_GAMEPAD_BUTTON_EAST => "controller B (right)",
        SDL_GAMEPAD_BUTTON_WEST => "controller X (left)",
        SDL_GAMEPAD_BUTTON_NORTH => "controller Y (top)",
        SDL_GAMEPAD_BUTTON_DPAD_UP => "D-pad up",
        SDL_GAMEPAD_BUTTON_DPAD_DOWN => "D-pad down",
        SDL_GAMEPAD_BUTTON_DPAD_LEFT => "D-pad left",
        SDL_GAMEPAD_BUTTON_DPAD_RIGHT => "D-pad right",
        SDL_GAMEPAD_BUTTON_LEFT_SHOULDER => "left shoulder",
        SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER => "right shoulder",
        SDL_GAMEPAD_BUTTON_START => "controller Start",
        SDL_GAMEPAD_BUTTON_BACK => "controller Back",
        SDL_GAMEPAD_BUTTON_GUIDE => "controller Guide",
        SDL_GAMEPAD_BUTTON_LEFT_STICK => "left stick press",
        SDL_GAMEPAD_BUTTON_RIGHT_STICK => "right stick press",
        _ => $"controller button {button}",
    };
}
