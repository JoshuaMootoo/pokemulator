using Avalonia.Controls;
using Avalonia.Layout;
using Pokemulator.Core.Input;

namespace Pokemulator.Desktop;

/// <summary>Lists which keys and controller buttons do what, and lets the player change them.</summary>
internal sealed class ControlsForm : StackPanel
{
    private readonly StackPanel _rows = new() { Spacing = 4 };
    private readonly string? _controller;
    private InputAction? _changing;

    public ControlsForm(ControllerBindings bindings, string? controller)
    {
        Bindings = bindings;
        _controller = controller;
        Spacing = 8;
        Children.Add(Ui.Label(controller is null ? "No controller connected. Plug one in, or pair it in Windows' Bluetooth settings." : $"Connected: {controller}",
            colour: controller is null ? Ui.Muted : Ui.Good));
        Children.Add(Ui.Label("Click one, then press the key or button you want. A key and a controller button can share an action. F11 is always full screen."));
        Children.Add(_rows);
        Children.Add(Ui.Button("Reset all", () => { Bindings = Controls.Defaults; Change(null); }));
        Refresh();
    }

    public ControllerBindings Bindings { get; private set; }

    /// <summary>Whether the next press belongs to this form.</summary>
    public bool IsListening => _changing is not null;

    /// <summary>Takes the key or button pressed for the action being changed.</summary>
    public void Press(int code)
    {
        if (_changing is not { } action)
            return;
        // Replace the key or the controller button, whichever this is, and leave the other alone.
        bool isPad = code >= Controls.Pad;
        List<KeyValuePair<int, InputAction>> kept = [.. Enum.GetValues<InputAction>()
            .SelectMany(a => Bindings.CodesFor(a).Select(c => KeyValuePair.Create(c, a)))
            .Where(b => b.Key != code && (b.Value != action || b.Key >= Controls.Pad != isPad))];
        Bindings = new ControllerBindings([.. kept, KeyValuePair.Create(code, action)]);
        Change(null);
    }

    public void StopListening() => Change(null);

    private void Change(InputAction? action)
    {
        _changing = action;
        Refresh();
    }

    private void Refresh()
    {
        _rows.Children.Clear();
        foreach (InputAction action in Enum.GetValues<InputAction>())
        {
            string codes = string.Join(", ", Bindings.CodesFor(action).Order().Select(Controls.NameOf));
            TextBlock value = action == _changing ? Ui.Label("Press a key or button, or click to cancel", colour: Ui.Warning)
                : Ui.Label(codes.Length == 0 ? "not set" : codes, colour: Ui.Muted);
            TextBlock name = Ui.Label(action.Describe());
            name.Width = 150;
            var line = new DockPanel();
            DockPanel.SetDock(name, Dock.Left);
            line.Children.AddRange([name, value]);
            Button row = Ui.ButtonAround(line, () => Change(action == _changing ? null : action));
            row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            row.Focusable = false; // Otherwise pressing Enter or Space for one would click it as well.
            _rows.Children.Add(row);
        }
    }
}
