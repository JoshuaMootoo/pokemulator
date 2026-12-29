using Pokemulator.Core.Input;
using SDL;
using static SDL.SDL3;

namespace Pokemulator.Desktop;

/// <summary>Every controller plugged in or paired. Any of them can play.</summary>
internal sealed unsafe class Controllers : IDisposable
{
    private const float TriggerPressed = 0.5f;

    private readonly Dictionary<SDL_JoystickID, nint> _pads = [];

    public Controllers()
    {
        SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1"); // The window is not SDL's, so it thinks it is never in front.
        SDL_SetHint(SDL_HINT_JOYSTICK_ASYNC, "1"); // Otherwise a controller being slow to answer would hold up the window.
        if (SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD))
            SDL_SetGamepadEventsEnabled(false); // Read with Poll instead.
    }

    /// <summary>The name of a connected controller, or null.</summary>
    public string? ConnectedName => _pads.Values.Select(p => SDL_GetGamepadName((SDL_Gamepad*)p)).FirstOrDefault(n => n is not null);

    /// <summary>Every button, direction and trigger held now, as numbered by <see cref="Controls"/>.</summary>
    public List<int> Poll()
    {
        SDL_UpdateGamepads();
        SDL_FlushEvents(0, uint.MaxValue); // Nothing reads SDL's events, so do not let them pile up.
        FindPads();

        List<int> held = [];
        foreach (nint address in _pads.Values)
        {
            var pad = (SDL_Gamepad*)address;
            for (int button = 0; button < (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT; button++)
            {
                if (SDL_GetGamepadButton(pad, (SDL_GamepadButton)button))
                    held.Add(Controls.Pad + button);
            }
            held.AddRange(ControllerState.StickDirections(Read(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX),
                Read(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY), Controls.LeftStick));
            held.AddRange(ControllerState.StickDirections(Read(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX),
                Read(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY), Controls.RightStick));
            if (Read(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER) > TriggerPressed)
                held.Add(Controls.LeftTrigger);
            if (Read(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) > TriggerPressed)
                held.Add(Controls.RightTrigger);
        }
        return held;
    }

    public void Dispose()
    {
        foreach (nint pad in _pads.Values)
            SDL_CloseGamepad((SDL_Gamepad*)pad);
        _pads.Clear();
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
    }

    private void FindPads()
    {
        foreach ((SDL_JoystickID id, nint pad) in _pads)
        {
            if (SDL_GamepadConnected((SDL_Gamepad*)pad))
                continue;
            SDL_CloseGamepad((SDL_Gamepad*)pad);
            _pads.Remove(id);
        }
        int count;
        SDL_JoystickID* ids = SDL_GetGamepads(&count);
        for (int i = 0; ids is not null && i < count; i++)
        {
            if (!_pads.ContainsKey(ids[i]) && SDL_OpenGamepad(ids[i]) is var pad && pad is not null)
                _pads[ids[i]] = (nint)pad;
        }
        SDL_free(ids);
    }

    private static float Read(SDL_Gamepad* pad, SDL_GamepadAxis axis) => SDL_GetGamepadAxis(pad, axis) / 32767f;
}
