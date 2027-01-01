using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Desktop;

/// <summary>Everything there is to choose about a run's rules.</summary>
internal sealed class RulesForm : StackPanel
{
    private readonly Settings _settings;
    private readonly Dialogs _dialogs;
    private readonly IReadOnlyList<Boss>? _bosses;
    private readonly List<Action> _refreshers = [];
    private readonly TextBox _notes = new() { PlaceholderText = "Write them here", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
    private NuzlockeRules _rules;
    private bool _refreshing;

    /// <param name="unavailable">Rules this copy of the game cannot be made to enforce.</param>
    /// <param name="bosses">Whose levels can be set, or null when the game is not open.</param>
    public RulesForm(NuzlockeRules rules, Settings settings, Dialogs dialogs, IReadOnlyList<string> unavailable, IReadOnlyList<Boss>? bosses)
    {
        (_rules, _settings, _dialogs, _bosses) = (rules, settings, dialogs, bosses);
        Spacing = 6;
        Children.Add(Ui.Line(8, Ui.Button("Use a preset", ChoosePreset), Ui.Button("Save as a preset", SavePreset)));
        if (unavailable.Count > 0)
            Children.Add(Ui.Label($"This copy of the game cannot be made to enforce some rules, so keeping them is up to you: {string.Join(", ", unavailable)}.", colour: Ui.Muted));

        foreach ((string heading, IReadOnlyList<RuleChoice> choices) in RuleChoice.All)
        {
            AddHeading(heading);
            foreach (RuleChoice choice in choices)
                AddChoice(choice);
            if (heading == RuleChoice.Levels)
                AddBossLevels();
        }

        AddHeading("Your own rules");
        Children.Add(Ui.Label("For anything else, such as only using one type. They are shown in the tracker's history.", colour: Ui.Muted));
        Children.Add(_notes);
        Show(rules);
    }

    public NuzlockeRules Rules => _rules with { Notes = string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text.Trim() };

    private void Show(NuzlockeRules rules)
    {
        _notes.Text = rules.Notes;
        Change(rules);
    }

    private void Change(NuzlockeRules rules)
    {
        if (_refreshing)
            return; // The controls report being set as if the player had done it.
        _rules = rules;
        _refreshing = true;
        foreach (Action refresh in _refreshers)
            refresh();
        _refreshing = false;
    }

    private void AddHeading(string text) => Children.Add(Ui.Heading(text).With(l => l.Margin = new Thickness(0, 12, 0, 2)));

    private void AddChoice(RuleChoice choice)
    {
        if (choice.Options.Count == 0)
        {
            CheckBox check = Ui.Check(choice.Label, false);
            check.IsCheckedChanged += (_, _) => Change(choice.With(_rules, check.IsChecked == true ? 1 : 0));
            Children.Add(check);
            _refreshers.Add(() => (check.IsChecked, check.IsVisible) = (choice.Read(_rules) == 1, choice.IsShown(_rules)));
            return;
        }
        var picker = new ComboBox { ItemsSource = choice.Options, Width = 200 };
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex >= 0)
                Change(choice.With(_rules, picker.SelectedIndex));
        };
        Control row = AddRow(choice.Label, picker);
        _refreshers.Add(() => (picker.SelectedIndex, row.IsVisible) = (choice.Read(_rules), choice.IsShown(_rules)));
    }

    private DockPanel AddRow(string label, Control control)
    {
        DockPanel row = MakeRow(label, control);
        Children.Add(row);
        return row;
    }

    private static DockPanel MakeRow(string label, Control control)
    {
        DockPanel.SetDock(control, Dock.Right);
        TextBlock text = Ui.Label(label);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Margin = new Thickness(0, 0, 10, 0);
        return new DockPanel { Children = { control, text } };
    }

    /// <summary>The names of the bosses are only known while the game is open.</summary>
    private void AddBossLevels()
    {
        if (_bosses is null)
        {
            TextBlock note = Ui.Label("You chose your own level for some bosses. Open the game to change them.", colour: Ui.Muted);
            Children.Add(note);
            _refreshers.Add(() => note.IsVisible = _rules is { LevelCap: true, OwnCaps: not null });
            return;
        }
        TextBlock text = Ui.Label("", colour: MenuButton.TextOn(ButtonKind.Slot));
        Control row = AddRow("Your own level for each boss", Ui.ButtonAround(text, ChooseBossLevels).With(b => b.Width = 200));
        _refreshers.Add(() => (text.Text, row.IsVisible) = (_rules.OwnCaps is null ? "None set" : "Change", _rules.LevelCap));
    }

    private void ChooseBossLevels()
    {
        NuzlockeRules usual = _rules with { OwnCaps = null };
        TextBox[] levels = [.. _bosses!.Select((boss, i) => new TextBox
        {
            Text = _rules.OwnCapFor(i)?.ToString(),
            PlaceholderText = usual.CapFor(i, boss.TopLevel).ToString(),
            MaxLength = 3,
            Width = 80,
        })];
        StackPanel list = Ui.Column(6, Ui.Label("Leave one empty to use the fainter level shown there.", colour: Ui.Muted));
        list.Children.AddRange(levels.Select((level, i) => MakeRow($"{i + 1}. {_bosses![i].Name}", level)));
        _dialogs.Show("Level cap for each boss", list,
        [
            DialogButton.Do("Done", () => Change(_rules with
            {
                OwnCaps = NuzlockeRules.JoinCaps(levels.Select(l => int.TryParse(l.Text, out int level) && level > 0 ? Math.Min(level, 100) : (int?)null)),
            })), DialogButton.Cancel,
        ]);
    }

    // Presets

    private void ChoosePreset()
    {
        Action close = () => { };
        IReadOnlyList<RulePreset> own = _settings.Presets;
        StackPanel list = Ui.Column(6);
        foreach (RulePreset preset in RulePreset.BuiltIn.Concat(own))
        {
            Button use = Ui.Button(preset.Name, () =>
            {
                close();
                Show(preset.Rules with { OwnCaps = _rules.OwnCaps });
            });
            if (!own.Contains(preset))
            {
                list.Children.Add(use);
                continue;
            }
            Button delete = Ui.Button("Delete", () =>
            {
                close();
                _settings.Presets = [.. own.Where(p => p != preset)];
            });
            delete.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(delete, Dock.Right);
            list.Children.Add(new DockPanel { Children = { delete, use } });
        }
        close = _dialogs.Show("Use a preset", list, [DialogButton.Cancel]);
    }

    private void SavePreset()
    {
        var name = new TextBox { PlaceholderText = "Name" };
        _dialogs.Show("Save as a preset", name,
        [
            new DialogButton("Save", () =>
            {
                if (name.Text?.Trim() is not { Length: > 0 } text)
                    return false;
                _settings.Presets = RulePreset.Add(_settings.Presets, text, Rules);
                return true;
            }, IsMain: true), DialogButton.Cancel,
        ]);
    }
}

/// <summary>The party and one PC box, to move Pokemon between them, or only the box to pick one from.</summary>
internal sealed class BoxesForm : StackPanel
{
    private readonly BoxScreen _screen;
    private readonly bool _showsParty;
    private readonly Sprites _sprites;

    public BoxesForm(BoxScreen screen, Sprites sprites, bool showsParty = true)
    {
        (_screen, _sprites, _showsParty) = (screen, sprites, showsParty);
        Spacing = 6;
        Show();
    }

    public event Action<BoxScreen.Entry>? Clicked;

    public void Show()
    {
        Children.Clear();
        if (_showsParty)
        {
            Children.Add(Ui.Heading("Your party"));
            Children.Add(Entries(_screen.Party));
        }

        Button previous = Turn(["...k", "..kk", ".kkk", "kkkk", ".kkk", "..kk", "...k"], "Previous box", -1), next = Turn(PixelArt.Cursor, "Next box", 1);
        DockPanel.SetDock(previous, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        TextBlock title = Ui.Heading(_screen.Title);
        (title.HorizontalAlignment, title.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { previous, next, title } });
        if (_screen.Note is { } note)
            Children.Add(Ui.Label(note, colour: Ui.Muted));
        if (_screen.Boxed.Count == 0)
            Children.Add(Ui.Label("This box is empty.", colour: Ui.Muted));
        Children.Add(Entries(_screen.Boxed));
    }

    private MenuButton Turn(IReadOnlyList<string> arrow, string description, int by) => Ui.DrawnButton(arrow, description, () =>
    {
        _screen.Turn(by);
        Show();
    }, ButtonKind.Slot);

    private UniformGrid Entries(IReadOnlyList<BoxScreen.Entry> entries)
    {
        var grid = new UniformGrid { Columns = 2, ColumnSpacing = 6, RowSpacing = 6 };
        grid.Children.AddRange(entries.Select(e =>
        {
            StackPanel text = Ui.Column(0, Ui.OneLine(Ui.Label(e.Name, 14, e.IsDead ? Ui.Bad : null)));
            if (!e.IsEgg)
                text.Children.Add(Ui.Label(e.IsDead ? "Dead" : $"Level {e.Level}", 12, e.IsDead ? Ui.Bad : Ui.Muted));
            text.VerticalAlignment = VerticalAlignment.Center;
            return Ui.ButtonAround(Ui.Beside(text, new SpriteImage(_sprites.Front(e.Sprite, e.IsDead), 56), Dock.Left), () => Clicked?.Invoke(e), ButtonKind.Row)
                .With(b => b.Padding = new Thickness(8, 4));
        }));
        return grid;
    }
}

/// <summary>The save state slots, with a picture of each.</summary>
internal sealed class StatesForm : StackPanel
{
    private readonly GameSession _session;

    public StatesForm(GameSession session)
    {
        _session = session;
        Spacing = 6;
        Refresh();
    }

    /// <summary>Raised with a slot, and whether it already holds a state.</summary>
    public event Action<int, bool>? SaveClicked;
    public event Action<int>? LoadClicked;

    public void Refresh()
    {
        Children.Clear();
        for (int slot = 1; slot <= SaveStates.Count; slot++)
            AddSlot(slot, $"Slot {slot}");
        if (_session.States.Read(SaveStates.UndoSlot) is not null)
            AddSlot(SaveStates.UndoSlot, "Before your last load");
    }

    private void AddSlot(int slot, string title)
    {
        SaveStateInfo? info = _session.States.Read(slot);
        StackPanel buttons = Ui.Line(6);
        if (slot != SaveStates.UndoSlot)
            buttons.Children.Add(Ui.Button("Save", () => SaveClicked?.Invoke(slot, info is not null)));
        if (info is not null)
            buttons.Children.Add(Ui.Button(slot == SaveStates.UndoSlot ? "Undo load" : "Load", () => LoadClicked?.Invoke(slot), ButtonKind.Main));
        buttons.VerticalAlignment = VerticalAlignment.Center;

        var picture = new Border { Width = 96, Height = 64, Background = Brushes.Black, Margin = new Thickness(0, 0, 10, 0) };
        if (info is not null)
            picture.Child = new Image { Source = ReadPicture(slot), Stretch = Stretch.Uniform };
        StackPanel details = Ui.Column(2, Ui.Label(title, title: true),
            Ui.Label(info is null ? "Empty" : $"{info.SavedAt.ToLocalTime():d MMM, HH:mm}\n{info.Summary}".TrimEnd(), 12, Ui.Muted));
        details.VerticalAlignment = VerticalAlignment.Center;

        var row = new DockPanel();
        DockPanel.SetDock(picture, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.AddRange([picture, buttons, details]);
        Children.Add(new Border { Child = row, Background = Ui.Row, CornerRadius = new CornerRadius(Ui.Corner), Padding = new Thickness(8) });
    }

    private WriteableBitmap? ReadPicture(int slot)
    {
        try
        {
            byte[] pixels = _session.States.ReadPicture(slot);
            if (pixels.Length != _session.Width * _session.Height * 4)
                return null;
            var bitmap = new WriteableBitmap(new PixelSize(_session.Width, _session.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Opaque);
            using ILockedFramebuffer frame = bitmap.Lock();
            for (int y = 0; y < _session.Height; y++)
                Marshal.Copy(pixels, y * _session.Width * 4, frame.Address + y * frame.RowBytes, _session.Width * 4);
            return bitmap;
        }
        catch (IOException)
        {
            return null; // The slot still loads without its picture.
        }
    }
}

/// <summary>One Pokemon's stats, moves and other details.</summary>
internal sealed class PokemonSheetView : StackPanel
{
    public PokemonSheetView(PokemonSheet sheet, Bitmap? picture)
    {
        StackPanel header = Ui.Column(0, SheetReport.Header(sheet).Select(Ui.Label));
        header.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(picture is null ? header : Ui.Beside(header, new SpriteImage(picture, 176), Dock.Left, gap: 16));
        AddHeading("Stats");
        AddStats(sheet);
        AddHeading("Moves");
        Children.AddRange(SheetReport.Moves(sheet).Select(Ui.Label));
    }

    private void AddHeading(string text) => Children.Add(Ui.Heading(text).With(l => l.Margin = new Thickness(0, 16, 0, 4)));

    private void AddStats(PokemonSheet sheet)
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("1.5*,0.8*,2.4*,0.8*,1.2*"), RowSpacing = 3 };
        int most = Math.Max(1, sheet.Stats.Max(s => s.Value));
        AddRow(["", "", "", sheet.UsesOldStats ? "DV" : "IV", sheet.UsesOldStats ? "Stat exp." : "EV"], Ui.Muted);
        foreach (StatLine stat in sheet.Stats)
            AddRow([stat.Name, $"{stat.Value}", "", $"{stat.Iv}", $"{stat.Ev}"], stat.Nature > 0 ? Ui.Good : stat.Nature < 0 ? Ui.Bad : Ui.Text, (double)stat.Value / most);
        Children.Add(table);

        void AddRow(string[] cells, IBrush colour, double share = 0)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            if (share > 0)
            {
                var bar = new ShareBar(share, Ui.Look.Accent) { Height = 9, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(bar, 2);
                Grid.SetRow(bar, table.RowDefinitions.Count - 1);
                table.Children.Add(bar);
            }
            for (int i = 0; i < cells.Length; i++)
            {
                TextBlock cell = Ui.Label(cells[i], colour: colour);
                cell.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right;
                Grid.SetColumn(cell, i);
                Grid.SetRow(cell, table.RowDefinitions.Count - 1);
                table.Children.Add(cell);
            }
        }
    }
}
