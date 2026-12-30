using System.Globalization;

namespace Pokemulator.Core.Input;

/// <summary>Something a controller button can do.</summary>
public enum InputAction { Up, Down, Left, Right, A, B, X, Y, L, R, Start, Select, Speed, Menu, States, Tracker, SwapScreens }

public static class InputActionExtensions
{
    public static string Describe(this InputAction action) => action switch
    {
        InputAction.Speed => "Change speed",
        InputAction.Menu => "Open menu",
        InputAction.States => "Open save states",
        InputAction.Tracker => "Open or close tracker",
        InputAction.SwapScreens => "Swap DS screens",
        _ => action.ToString(),
    };
}

/// <summary>Which controller buttons do what. Buttons are numbered however the device numbers them.</summary>
public sealed class ControllerBindings(IEnumerable<KeyValuePair<int, InputAction>> bindings)
{
    private readonly Dictionary<int, InputAction> _actions = new(bindings);

    public InputAction? Find(int code) => _actions.TryGetValue(code, out InputAction action) ? action : null;

    public IEnumerable<int> CodesFor(InputAction action) => _actions.Where(b => b.Value == action).Select(b => b.Key);

    /// <summary>Makes this the only button for the action, taking it from whatever it did before.</summary>
    public void Bind(int code, InputAction action)
    {
        Clear(action);
        _actions[code] = action;
    }

    public void Clear(InputAction action)
    {
        foreach (int code in CodesFor(action).ToList())
            _actions.Remove(code);
    }

    /// <summary>Reads what <see cref="ToString"/> wrote, skipping anything damaged.</summary>
    public static ControllerBindings Parse(string text)
    {
        var actions = new Dictionary<int, InputAction>();
        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = entry.Split('=');
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int code)
                && Enum.TryParse(parts[1], out InputAction action) && Enum.IsDefined(action))
                actions[code] = action;
        }
        return new ControllerBindings(actions);
    }

    public override string ToString() =>
        string.Join(';', _actions.Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.Key}={b.Value}")));
}
