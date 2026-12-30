using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Look;
using Pokemulator.Core.Reports;

namespace Pokemulator.Desktop;

/// <summary>Beside the game: where you are, your party, and the full Nuzlocke record.</summary>
internal sealed class TrackerPanel : DockPanel
{
    private static readonly string[] Opened = ["kkkkkkk", ".kkkkk.", "..kkk..", "...k..."];

    private readonly GameSession _session;
    private readonly Settings _settings;
    private readonly Dialogs _dialogs;
    private readonly Sprites _sprites;
    private readonly TextBlock _area = Ui.Label("", 16, title: true), _encounter = Ui.Label("");
    private readonly TextBlock _summary = Ui.Label("");
    private readonly UniformTabs _tabs;
    private readonly StackPanel _rows = new() { Spacing = 5, Margin = new Thickness(0, 0, 14, 0) };
    private readonly ScrollViewer _scroll;
    private readonly HashSet<int> _open = [];
    private IReadOnlyList<PartyMember> _shown = [];
    private string? _shownArea;

    public TrackerPanel(GameSession session, Settings settings, Dialogs dialogs, Sprites sprites)
    {
        _session = session;
        _settings = settings;
        _dialogs = dialogs;
        _sprites = sprites;
        Width = 430;
        Party = new PartyList(sprites);
        _tabs = new UniformTabs(Refresh);
        _scroll = new ScrollViewer { Content = _rows, Margin = new Thickness(0, 8, 0, 0) };

        AddTop(new MenuFrame(Ui.Column(3, _area, _encounter, _summary)));
        AddTop(new MenuFrame(Party, 13) { Margin = new Thickness(0, 8) });
        var record = new DockPanel();
        SetDock(_tabs, Dock.Top);
        record.Children.AddRange([_tabs, _scroll]);
        Children.Add(new MenuFrame(record, 13));
        // The party gives way in a short window, so that some of the record always shows.
        SizeChanged += (_, e) => Party.Height = Math.Clamp(e.NewSize.Height * 0.38, 150, 330);
        sprites.Ready += () =>
        {
            Party.InvalidateVisual();
            Refresh();
        };
        Refresh();
        Update();

        void AddTop(Control control)
        {
            SetDock(control, Dock.Top);
            Children.Add(control);
        }
    }

    public PartyList Party { get; }

    /// <summary>Raised with the key of a Pokemon the player clicked.</summary>
    public event Action<string>? PokemonClicked;

    /// <summary>Shows what changes as you play. Call a few times a second.</summary>
    public void Update()
    {
        RunStatus status = RunStatus.Read(_session);
        _area.Text = status.Area;
        _encounter.Text = status.Encounter.Text;
        _encounter.IsVisible = status.Encounter.Text.Length > 0;
        _encounter.Foreground = Ui.BrushOf(status.Encounter.Tone);

        List<PartyMember> party = PartyMember.ReadAll(_session);
        Party.Show(party);
        // The record is long, so only build it again for changes it shows. HP is not one.
        bool changed = status.Area != _shownArea || !party.Select(Recorded).SequenceEqual(_shown.Select(Recorded));
        (_shown, _shownArea) = (party, status.Area);
        if (changed)
            Refresh();

        static (string, string, int, bool, bool) Recorded(PartyMember p) => (p.Key, p.Name, p.Level, p.IsDead, p.AtLevelCap);
    }

    public void Refresh()
    {
        TrackerReport report = TrackerReport.Read(_session, _tabs.Selected, _settings.Encounters, _settings.ShowSpecial, _settings.HideGifts);
        _summary.Text = report.Summary.Text;
        _summary.Foreground = Ui.BrushOf(report.Summary.Tone);
        _rows.Children.Clear();
        if (report.Note is { } note)
            _rows.Children.Add(Ui.Label(note, colour: Ui.Muted));
        foreach (ReportRow row in report.Rows)
            _rows.Children.Add(BuildRow(row));
    }

    private Control BuildRow(ReportRow row)
    {
        bool isOpen = row.Area is { } a && _open.Contains(a);
        bool isDead = row.Title.Tone == Tone.Bad;
        StackPanel text = Ui.Column(1, Ui.Label(row.Title.Text, 14, Ui.BrushOf(row.Title.Tone)));
        if (row.Detail.Length > 0)
            text.Children.Add(Ui.Label(row.Detail, 12, Ui.Muted));
        text.VerticalAlignment = VerticalAlignment.Center;
        Control head = text;
        if (row.IsHere)
            head = Ui.Beside(head, new Border
            {
                Child = Ui.Label("Here", 12, Ui.BrushOf(Ui.Look.OnSlot)),
                Background = Ui.BrushOf(Ui.Look.Slot),
                CornerRadius = new CornerRadius(Ui.Corner),
                Padding = new Thickness(8, 3),
                VerticalAlignment = VerticalAlignment.Center,
            });
        if (row.Sprite is { } sprite && _sprites.Icon(sprite, isDead) is { } picture)
            head = Ui.Beside(head, new SpriteImage(picture, 44), row.Area is null ? Dock.Left : Dock.Right);
        if (row.Area is not null)
            head = Ui.Beside(head, new PixelIcon(isOpen ? Opened : PixelArt.Cursor, _ => Ui.Accent, 14).With(i => i.VerticalAlignment = VerticalAlignment.Center), Dock.Left);
        StackPanel content = Ui.Column(1, head);
        if (isOpen)
        {
            content.Children.AddRange(row.Lines.Select(line => line.Sprite is { } met && _sprites.Icon(met) is { } icon
                ? Ui.Beside(Ui.Label(line).With(l => l.VerticalAlignment = VerticalAlignment.Center), new SpriteImage(icon, 32), Dock.Left) : (Control)Ui.Label(line)));
            if (row.HasEncounter)
                content.Children.Add(Ui.Button("Clear this encounter", () => ConfirmClear(row.Area!.Value, row.AreaName!)).With(b => b.Margin = new Thickness(0, 8, 0, 0)));
        }
        if (row.Area is null && row.PokemonKey is null)
            return new Border { Child = content, Background = Ui.Row, CornerRadius = new CornerRadius(Ui.Corner), Padding = new Thickness(10, 7) };

        return Ui.ButtonAround(content, () =>
        {
            if (row.PokemonKey is { } key)
            {
                PokemonClicked?.Invoke(key);
                return;
            }
            if (!_open.Remove(row.Area!.Value))
                _open.Add(row.Area.Value);
            Refresh();
        }, ButtonKind.Row).With(b => b.Padding = new Thickness(10, 7));
    }

    private void ConfirmClear(int area, string name) => _dialogs.Message("Clear this encounter?",
        $"The next wild Pokemon at {name} will count as the first.",
        DialogButton.Do("Clear", () =>
        {
            _session.Synchronized(() => _session.Tracker!.ClearEncounter(area));
            Refresh();
        }), DialogButton.Cancel);

    /// <summary>The three tabs, sharing the width.</summary>
    private sealed class UniformTabs : Avalonia.Controls.Primitives.UniformGrid
    {
        private readonly Action _changed;

        public UniformTabs(Action changed)
        {
            _changed = changed;
            Rows = 1;
            ColumnSpacing = 5;
            Build();
        }

        public TrackerTab Selected { get; private set; }

        private void Build()
        {
            Children.Clear();
            foreach (TrackerTab tab in Enum.GetValues<TrackerTab>())
                Children.Add(Ui.Button(tab.ToString(), () => { Selected = tab; Build(); _changed(); }, tab == Selected ? ButtonKind.Slot : ButtonKind.Row)
                    .With(b => b.HorizontalContentAlignment = HorizontalAlignment.Center));
        }
    }
}
