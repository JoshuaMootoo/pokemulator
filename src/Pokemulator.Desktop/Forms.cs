using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Desktop;

/// <summary>Tick boxes for a run's rules, grouped by whether the game enforces them.</summary>
internal sealed class RulesForm : StackPanel
{
    private static readonly NuzlockeRules Classic = new();
    private static readonly NuzlockeRules Hardcore = new() { LevelCap = true, NoBattleItems = true, SetMode = true };

    private readonly CheckBox _dead, _oneCatch, _dupes, _shiny, _cap, _items, _set, _nicknames, _gifts, _rewind;

    public RulesForm(NuzlockeRules rules, IReadOnlyList<string> unavailable)
    {
        Spacing = 6;
        Children.Add(Ui.Row(8, Ui.Button("Classic", () => Show(Classic)), Ui.Button("Hardcore", () => Show(Hardcore))));

        AddHeading("The game enforces these");
        _dead = AddCheck("Fainted Pokemon stay fainted");
        _oneCatch = AddCheck("One catch per area. Poke Balls stop working after it");
        _cap = AddCheck("Level cap. No experience past the next boss's strongest Pokemon");
        _items = AddCheck("No items in battle, except Poke Balls");
        _set = AddCheck("Set mode. No free switch after beating a Pokemon");
        if (unavailable.Count > 0)
            Children.Add(Ui.Label($"This copy of the game cannot be made to enforce some rules, so keeping them is up to you: {string.Join(", ", unavailable)}.", colour: Ui.Muted));

        AddHeading("Clauses");
        _dupes = AddCheck("Duplicates do not use up an area");
        _shiny = AddCheck("Shinies can always be caught");

        AddHeading("The tracker points out if you break these");
        _nicknames = AddCheck("Nickname everything");
        _gifts = AddCheck("No gifts, trades or eggs after your starter");

        AddHeading("Save states");
        _rewind = AddCheck("Loading one also rewinds the tracker");
        Show(rules);
    }

    public NuzlockeRules Rules => new()
    {
        DeadStayDead = _dead.IsChecked == true,
        OneCatchPerArea = _oneCatch.IsChecked == true,
        LevelCap = _cap.IsChecked == true,
        NoBattleItems = _items.IsChecked == true,
        SetMode = _set.IsChecked == true,
        DupesClause = _dupes.IsChecked == true,
        ShinyClause = _shiny.IsChecked == true,
        Nicknames = _nicknames.IsChecked == true,
        NoGifts = _gifts.IsChecked == true,
        RewindWithStates = _rewind.IsChecked == true,
    };

    private void Show(NuzlockeRules rules)
    {
        _dead.IsChecked = rules.DeadStayDead;
        _oneCatch.IsChecked = rules.OneCatchPerArea;
        _cap.IsChecked = rules.LevelCap;
        _items.IsChecked = rules.NoBattleItems;
        _set.IsChecked = rules.SetMode;
        _dupes.IsChecked = rules.DupesClause;
        _shiny.IsChecked = rules.ShinyClause;
        _nicknames.IsChecked = rules.Nicknames;
        _gifts.IsChecked = rules.NoGifts;
        _rewind.IsChecked = rules.RewindWithStates;
    }

    private void AddHeading(string text) => Children.Add(Ui.Label(text, 14, Ui.Good, bold: true).With(l => l.Margin = new Thickness(0, 8, 0, 0)));

    private CheckBox AddCheck(string text)
    {
        CheckBox check = Ui.Check(text, false);
        Children.Add(check);
        return check;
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
        StackPanel buttons = Ui.Row(6);
        if (slot != SaveStates.UndoSlot)
            buttons.Children.Add(Ui.Button("Save", () => SaveClicked?.Invoke(slot, info is not null)));
        if (info is not null)
            buttons.Children.Add(Ui.Button(slot == SaveStates.UndoSlot ? "Undo load" : "Load", () => LoadClicked?.Invoke(slot), Ui.Good));
        foreach (Control button in buttons.Children)
            ((Button)button).Background = Ui.Panel;
        buttons.VerticalAlignment = VerticalAlignment.Center;

        var picture = new Border { Width = 96, Height = 64, Background = Ui.Background, Margin = new Thickness(0, 0, 10, 0) };
        if (info is not null)
            picture.Child = new Image { Source = ReadPicture(slot), Stretch = Stretch.Uniform };
        StackPanel details = Ui.Column(2, Ui.Label(title, bold: true),
            Ui.Label(info is null ? "Empty" : $"{info.SavedAt.ToLocalTime():d MMM, HH:mm}\n{info.Summary}".TrimEnd(), 12, Ui.Muted));
        details.VerticalAlignment = VerticalAlignment.Center;

        var row = new DockPanel();
        DockPanel.SetDock(picture, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.AddRange([picture, buttons, details]);
        Children.Add(new Border { Child = row, Background = Ui.Raised, CornerRadius = new CornerRadius(6), Padding = new Thickness(8) });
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
    public PokemonSheetView(PokemonSheet sheet)
    {
        Children.AddRange(SheetReport.Header(sheet).Select(Ui.Label));
        AddHeading("Stats");
        AddStats(sheet);
        AddHeading("Moves");
        Children.AddRange(SheetReport.Moves(sheet).Select(Ui.Label));
    }

    private void AddHeading(string text) => Children.Add(Ui.Label(text, 14, Ui.Good, bold: true).With(l => l.Margin = new Thickness(0, 16, 0, 2)));

    private void AddStats(PokemonSheet sheet)
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*,*,*") };
        AddRow(["", "Stat", sheet.UsesOldStats ? "DV" : "IV", sheet.UsesOldStats ? "Stat exp." : "EV"], Ui.Muted);
        foreach (StatLine stat in sheet.Stats)
            AddRow([stat.Name, $"{stat.Value}", $"{stat.Iv}", $"{stat.Ev}"], stat.Nature > 0 ? Ui.Good : stat.Nature < 0 ? Ui.Bad : Ui.Text);
        Children.Add(table);

        void AddRow(string[] cells, IBrush colour)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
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
