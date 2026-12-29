using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Pokemulator.Desktop;

/// <param name="Clicked">Returns whether to close the dialog. Null just closes it.</param>
internal sealed record DialogButton(string Text, Func<bool>? Clicked = null, bool IsMain = false)
{
    public static DialogButton Close => new("Close");
    public static DialogButton Cancel => new("Cancel");

    public static DialogButton Do(string text, Action action) => new(text, () => { action(); return true; }, IsMain: true);
}

/// <summary>Questions and forms, shown over the window. A dialog can open another on top of itself.</summary>
internal sealed class Dialogs : Panel
{
    public bool AnyOpen => Children.Count > 0;

    /// <summary>Raised when the last dialog closes, and when the first opens.</summary>
    public event Action? Changed;

    /// <param name="canClose">Whether Escape closes it, as the dialog's last button would.</param>
    public Action Show(string title, Control content, DialogButton[] buttons, bool canClose = true, double width = 460, bool scrolls = true)
    {
        var shade = new Border { Background = new SolidColorBrush(Colors.Black, 0.6), Focusable = true, Tag = canClose };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (DialogButton button in buttons)
        {
            row.Children.Add(Ui.Button(button.Text, () =>
            {
                // A second click can arrive after the first has closed the dialog.
                if (!Children.Contains(shade))
                    return;
                if (button.Clicked is null)
                    Close(shade);
                else if (button.Clicked())
                    Close(shade);
            }, button.IsMain ? Ui.Good : null).With(b => b.MinWidth = 84));
        }

        var layout = new DockPanel();
        TextBlock heading = Ui.Label(title, 17, bold: true);
        heading.Margin = new Thickness(0, 0, 0, 12);
        row.Margin = new Thickness(0, 14, 0, 0);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(row, Dock.Bottom);
        if (title.Length > 0)
            layout.Children.Add(heading);
        if (buttons.Length > 0)
            layout.Children.Add(row);
        content.Margin = scrolls ? new Thickness(0, 0, 14, 0) : default; // Room for the scroll bar.
        layout.Children.Add(scrolls ? new ScrollViewer { Content = content } : content);

        shade.Child = new Border
        {
            Child = layout,
            Background = Ui.Panel,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(20),
            Margin = new Thickness(20),
            MaxWidth = width,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = Math.Min(width, 320),
        };
        KeyboardNavigation.SetTabNavigation(shade, KeyboardNavigationMode.Cycle);
        Children.Add(shade);
        Changed?.Invoke();
        FocusFront();
        return () => Close(shade);
    }

    public Action Message(string title, string text, params DialogButton[] buttons) =>
        Show(title, Ui.Label(text, 14), buttons.Length == 0 ? [new DialogButton("OK")] : buttons);

    /// <summary>Closes the dialog in front, if it can be closed that way.</summary>
    public void CloseFront()
    {
        if (Children.LastOrDefault() is { Tag: true } front)
            Close(front);
    }

    /// <summary>Gives the front dialog the keyboard, unless something in it already has it.</summary>
    private void FocusFront() => Dispatcher.UIThread.Post(() =>
    {
        if (Children.LastOrDefault() is not { IsKeyboardFocusWithin: false } front)
            return;
        // Its first control, so that Tab, Enter and a controller all have somewhere to start.
        Control? first = front.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is Button or TextBox && c.Focusable && c.IsEffectivelyEnabled);
        (first ?? front).Focus(NavigationMethod.Tab);
    }, DispatcherPriority.Loaded);

    private void Close(Control dialog)
    {
        if (!Children.Remove(dialog))
            return;
        FocusFront();
        Changed?.Invoke();
    }
}
