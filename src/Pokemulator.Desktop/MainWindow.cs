using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Pokemulator.Core.Backups;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Input;
using Pokemulator.Core.Library;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Desktop;

internal sealed class MainWindow : Window
{
    private static readonly FilePickerFileType Games = new("Games") { Patterns = ["*.gb", "*.gbc", "*.gba", "*.nds"] };
    private static readonly FilePickerFileType Saves = new("Saves") { Patterns = ["*.sav", "*.srm", "*.dsv"] };
    private static readonly FilePickerFileType Backups = new("Pokemulator backups") { Patterns = ["*.zip"] };

    private readonly GameLibrary _library = new(Path.Combine(AppFolder.Path, "games"), Path.Combine(AppFolder.Path, "temporary"));
    private readonly Settings _settings = new(Path.Combine(AppFolder.Path, "settings.json"));
    private readonly Controllers _controllers = new();
    private readonly Dialogs _dialogs = new();
    private readonly StackPanel _toasts = new() { Spacing = 6, Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
    private readonly ContentControl _screen = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly HashSet<Key> _keysDown = [];
    private readonly DispatcherTimer _pollTimer, _updateTimer;

    private ControllerState _input;
    private Game? _game;
    private GameSession? _session;
    private AudioOutput? _audio;
    private GameView? _view;
    private TrackerPanel? _tracker;
    private Control? _toolbar;
    private TextBlock? _speed;
    private MenuFlyout? _speeds;
    private ControlsForm? _controlsForm;
    private bool _choosingFile;
    private WindowState _beforeFullScreen;
    private HashSet<int> _padHeld = [];

    public MainWindow()
    {
        Title = "Pokemulator";
        Background = Ui.Background;
        FontSize = 13;
        MinWidth = 640;
        MinHeight = 480;
        (Width, Height) = (1180, 760);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (_settings.Window is { } last)
        {
            (Width, Height) = (last.Width, last.Height);
            if (last.Maximised)
                WindowState = WindowState.Maximized;
        }
        using (Stream icon = typeof(MainWindow).Assembly.GetManifestResourceStream("icon")!)
            Icon = new WindowIcon(icon);

        _input = new ControllerState(_settings.Controls);
        Content = new Panel { Children = { _screen, _toasts, _dialogs } };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => ReleaseEverything(); // Another window now gets the releases, so nothing may stay held here.
        _dialogs.Changed += () =>
        {
            _screen.IsEnabled = !_dialogs.AnyOpen; // Otherwise Tab would reach the buttons behind the dialog.
            ReleaseEverything();
            PauseOrResume();
        };
        _pollTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(8), DispatcherPriority.Input, (_, _) => PollControllers());
        _updateTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => _tracker?.Update());

        Attempt(_library.FinishInterruptedRestore);
        ShowLibrary();
        _pollTimer.Start();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != WindowStateProperty)
            return;
        FitToWindowState();
        PauseOrResume();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel)
            return;
        if (WindowState == WindowState.Normal)
            _settings.Window = (ClientSize.Width, ClientSize.Height, false);
        else if (WindowState == WindowState.Maximized)
            _settings.Window = _settings.Window is { } last ? last with { Maximised = true } : (1180, 760, true);
        _pollTimer.Stop();
        CloseGame();
        _controllers.Dispose();
    }

    // Keyboard and controllers

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        bool isRepeat = !_keysDown.Add(e.Key);
        if (e.Key == Key.F11)
        {
            if (!isRepeat)
                ToggleFullScreen();
            e.Handled = true;
        }
        else if (_controlsForm is { IsListening: true } form)
        {
            if (!isRepeat && Controls.CanBind(e.Key))
                form.Press((int)e.Key);
            e.Handled = true;
        }
        else if (_speeds is { IsOpen: true })
        {
            return; // The arrow keys move through the list, and Escape closes it.
        }
        else if (_dialogs.AnyOpen)
        {
            if (e.Key != Key.Escape)
                return;
            if (!isRepeat) // The press that opened a menu must not close it again.
                _dialogs.CloseFront();
            e.Handled = true;
        }
        else if (_session is not null && (e.KeyModifiers & (KeyModifiers.Alt | KeyModifiers.Meta)) == 0)
        {
            e.Handled = true; // Even keys that do nothing, or Space would press a button on the toolbar.
            if (!isRepeat)
                Apply(_input.SetButton((int)e.Key, true));
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        _keysDown.Remove(e.Key);
        if (_session is null || _dialogs.AnyOpen || _speeds is { IsOpen: true })
            return;
        Apply(_input.SetButton((int)e.Key, false));
        e.Handled = true;
    }

    private void PollControllers()
    {
        List<int> held = _controllers.Poll();
        if (!IsActive)
            held = [];
        int[] pressed = [.. held.Except(_padHeld)];
        bool changed = pressed.Length > 0 || held.Count != _padHeld.Count;
        _padHeld = [.. held];
        if (!changed)
            return;
        if (_controlsForm is { IsListening: true } form)
        {
            if (pressed.Length > 0)
                form.Press(pressed[0]);
        }
        else if (_dialogs.AnyOpen)
        {
            foreach (InputAction action in pressed.Select(_input.Find).OfType<InputAction>().Distinct())
                NavigateDialog(action);
        }
        else if (_session is not null)
        {
            Apply(_input.SetAxes(held));
        }
    }

    /// <summary>Lets a controller move through and press what is in a dialog.</summary>
    private void NavigateDialog(InputAction action)
    {
        switch (action)
        {
            case InputAction.Up or InputAction.Left:
                FocusManager?.TryMoveFocus(NavigationDirection.Previous);
                break;
            case InputAction.Down or InputAction.Right:
                FocusManager?.TryMoveFocus(NavigationDirection.Next);
                break;
            case InputAction.B or InputAction.Menu:
                _dialogs.CloseFront();
                break;
            case InputAction.A when FocusManager?.GetFocusedElement() is ToggleButton toggle:
                toggle.IsChecked = toggle is RadioButton || toggle.IsChecked != true;
                break;
            case InputAction.A when FocusManager?.GetFocusedElement() is Button button:
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                break;
        }
        (FocusManager?.GetFocusedElement() as Control)?.BringIntoView();
    }

    private void Apply(IReadOnlyList<InputAction> started)
    {
        if (_session is null)
            return;
        _session.Keys = _input.Keys;
        foreach (InputAction action in started)
        {
            switch (action)
            {
                case InputAction.Speed: ToggleSpeed(); break;
                case InputAction.Menu: ShowMenu(); break;
                case InputAction.States: ShowStates(); break;
                case InputAction.Tracker: ToggleTracker(); break;
            }
        }
    }

    private void ReleaseEverything()
    {
        if (!IsActive)
            _keysDown.Clear();
        _input.Release();
        _view?.LiftPen();
        if (_session is not null)
            _session.Keys = GameKeys.None;
    }

    private void ShowControls()
    {
        ControlsForm form = _controlsForm = new ControlsForm(_settings.Controls, _controllers.ConnectedName);
        ShowUntilClosed("Controls", form, () => _controlsForm = null,
            DialogButton.Do("Save", () =>
            {
                form.StopListening();
                _settings.Controls = form.Bindings;
                _input = new ControllerState(form.Bindings);
            }), DialogButton.Cancel);
    }

    // Library

    private void ShowLibrary()
    {
        Title = "Pokemulator";
        IReadOnlyList<Game> games = _library.Games, waiting = _library.Waiting;
        StackPanel list = Ui.Column(8, Beside(Ui.Label("Pokemulator", 28, bold: true), Ui.SettingsButton("Default rules", ShowDefaultRules)));
        list.Children.Add(Ui.Label(games.Count == 0
            ? "Add your own copy of a Pokemon game to start. The English versions of the main games are tracked, from Red and Blue to Black 2 and White 2. Randomised copies and Pokemon Unbound work too."
            : "Choose a game", 14, Ui.Muted));
        if (games.Count > 1)
            list.Children.Add(OrderPicker());
        foreach (GameGroup group in games.Arrange(_settings.Order))
        {
            if (group.Heading is { } heading)
                list.Children.Add(Ui.Label(heading, 14, Ui.Good, bold: true).With(l => l.Margin = new Thickness(0, 6, 0, 0)));
            foreach (Game game in group.Games)
            {
                Button play = Large(Ui.Button(game.Name, () => Play(game)));
                list.Children.Add(game.IsTracked ? Beside(play, Ui.SettingsButton($"Rules for {game.Name}", () => ShowRulesFor(game))) : play);
            }
        }
        list.Children.Add(Large(Ui.Button("Add a game", AddGame, Ui.Good)));
        if (waiting.Count > 0)
            list.Children.Add(Ui.Label($"Restored and waiting for you to add the game again: {string.Join(", ", waiting.Select(g => g.Name))}", colour: Ui.Warning));

        list.Children.Add(Ui.Label("Backups", 17, bold: true).With(l => l.Margin = new Thickness(0, 16, 0, 0)));
        list.Children.Add(Ui.Label("Backups work between your phone and this PC, so you can carry a run from one to the other.", colour: Ui.Muted));
        if (games.Count + waiting.Count > 0)
            list.Children.Add(Large(Ui.Button("Back up everything", () => BackUp([.. games, .. waiting], $"Pokemulator backup {DateTime.Now:yyyy-MM-dd}.zip", _settings.Export()))));
        list.Children.Add(Large(Ui.Button("Restore a backup", ChooseBackup)));

        list.MaxWidth = 520;
        list.Margin = new Thickness(24);
        _screen.Content = new ScrollViewer { Content = list };

        static Button Large(Button button) => button.With(b => b.Padding = new Thickness(12, 13));

        static Control Beside(Control wide, Button small)
        {
            small.Margin = new Thickness(6, 0, 0, 0);
            small.VerticalAlignment = VerticalAlignment.Stretch;
            small.VerticalContentAlignment = wide.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(small, Dock.Right);
            return new DockPanel { Children = { small, wide } };
        }
    }

    private StackPanel OrderPicker()
    {
        var picker = new ComboBox
        {
            ItemsSource = GameOrders.All.Select(o => o.Label).ToList(),
            SelectedIndex = GameOrders.All.ToList().FindIndex(o => o.Order == _settings.Order),
        };
        picker.SelectionChanged += (_, _) =>
        {
            _settings.Order = GameOrders.All[picker.SelectedIndex].Order;
            Dispatcher.UIThread.Post(ShowLibrary); // Not from inside the picker it replaces.
        };
        return Ui.Row(8, Ui.Label("Sort by", colour: Ui.Muted).With(l => l.VerticalAlignment = VerticalAlignment.Center), picker);
    }

    private void ShowDefaultRules() => EditRules("Default rules", _settings.DefaultRules, rules => _settings.DefaultRules = rules,
        "New runs start with these. The settings icon beside a game changes the rules for that one.");

    /// <summary>Shows the rules of a game that is not open.</summary>
    private void ShowRulesFor(Game game) => Attempt(() =>
    {
        RunStore runs = game.OpenRuns(_settings.DefaultRules);
        NuzlockeRun? run = runs.Current;
        string about = run is null
            ? $"For your next run of {game.Name}."
            : $"For {run.PlayerName}'s run, started {run.StartedAt.ToLocalTime():d MMMM yyyy}.";
        EditRules("Nuzlocke rules", run?.Rules ?? runs.ChosenRules ?? runs.Defaults, rules => Attempt(() => runs.SetRules(run, rules)), about);
    });

    private async void AddGame()
    {
        if (await ChooseFile("Add a game", Games) is not { } path)
            return;
        Game? game = null;
        RunWithMessage("Adding game...", () =>
        {
            using FileStream rom = File.OpenRead(path);
            game = _library.Import(rom, Path.GetFileNameWithoutExtension(path));
        }, () => Play(game!));
    }

    private async Task<string?> ChooseFile(string title, FilePickerFileType type)
    {
        IReadOnlyList<IStorageFile> files = await WhileChoosing(() => StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = title, FileTypeFilter = [type, FilePickerFileTypes.All] }));
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private async Task<string?> ChooseWhereToSave(string name, FilePickerFileType type)
    {
        IStorageFile? file = await WhileChoosing(() => StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            DefaultExtension = Path.GetExtension(name).TrimStart('.'),
            FileTypeChoices = [type],
            ShowOverwritePrompt = true,
        }));
        return file?.TryGetLocalPath();
    }

    private async Task<T> WhileChoosing<T>(Func<Task<T>> choose)
    {
        _choosingFile = true;
        PauseOrResume();
        try
        {
            return await choose();
        }
        finally
        {
            _choosingFile = false;
            Activate(); // Windows does not always give the keyboard back by itself.
            PauseOrResume();
        }
    }

    /// <summary>Does slow work in the background behind a message, then carries on here.</summary>
    private async void RunWithMessage(string message, Action work, Action done, Action? failed = null)
    {
        Action close = _dialogs.Show("", Ui.Label(message, 14), [], canClose: false);
        try
        {
            await Task.Run(work);
        }
        catch (Exception error) when (IsExpected(error))
        {
            close();
            failed?.Invoke();
            ShowError(error.Message);
            return;
        }
        close();
        done();
    }

    // Backups

    private async void BackUp(IReadOnlyList<Game> games, string name, Dictionary<string, string>? settings)
    {
        if (await ChooseWhereToSave(name, Backups) is not { } path)
            return;
        Game? playing = _game;
        CloseGame(); // So that everything is on disk.
        RunWithMessage("Backing up...", () => _library.BackUp(games, settings, () => File.Create(path)), () =>
        {
            PlayAgain();
            Toast("Backup saved.");
        }, PlayAgain);

        void PlayAgain()
        {
            if (playing is not null)
                Play(playing);
        }
    }

    private async void ChooseBackup()
    {
        if (await ChooseFile("Restore a backup", Backups) is not { } path)
            return;
        FileStream? file = null;
        BackupContents? contents = null;
        RunWithMessage("Reading backup...", () =>
        {
            using FileStream input = File.OpenRead(path);
            (file, contents) = _library.OpenBackup(input);
        }, () => ConfirmRestore(file!, contents!));
    }

    private void ConfirmRestore(FileStream file, BackupContents contents)
    {
        string[] replaced = [.. contents.Games.Where(_library.HasProgress).Select(g => g.Name)];
        string message = $"Made on {contents.CreatedAt.ToLocalTime():d MMMM yyyy 'at' HH:mm}.\n\nIt holds: "
            + string.Join(", ", contents.Games.Select(g => g.Name).Concat(contents.Settings is null ? [] : ["settings"]));
        if (replaced.Length > 0)
            message += $"\n\nThis replaces the saves, save states and Nuzlocke records now on this PC for: {string.Join(", ", replaced)}. Back them up first if you want to keep them.";

        bool restoring = false;
        ShowUntilClosed("Restore this backup?", Ui.Label(message, 14), () =>
        {
            if (!restoring)
                file.Dispose();
        }, DialogButton.Do(replaced.Length > 0 ? "Replace" : "Restore", () =>
        {
            restoring = true;
            RunWithMessage("Restoring...", () =>
            {
                using (file)
                    _library.Restore(file, contents);
            }, () =>
            {
                if (contents.Settings is { } settings)
                {
                    _settings.Import(settings);
                    _input = new ControllerState(_settings.Controls);
                }
                ShowLibrary();
                Toast("Backup restored.");
            });
        }), DialogButton.Cancel);
    }

    // Playing

    private void Play(Game game)
    {
        CloseGame();
        Attempt(() =>
        {
            _audio = new AudioOutput { Muted = _settings.Muted };
            _session = new GameSession(game.RomPath, game.Directory, _audio, _settings.DefaultRules);
            _game = game;
        });
        if (_session is not { } session)
        {
            CloseGame();
            ShowLibrary();
            return;
        }

        GameView view = _view = new GameView(session.Width, session.Height, session.Console == GameConsole.Ds);
        view.Touched += pen => session.Pen = pen;
        session.FrameReady += view.Draw;
        // By the time these arrive, another game may have taken over.
        session.EventLogged += entry => Dispatcher.UIThread.Post(() =>
        {
            if (session == _session)
                OnRunEvent(entry);
        });
        session.Crashed += error => Dispatcher.UIThread.Post(() =>
        {
            if (session != _session)
                return;
            AppFolder.LogCrash(error);
            CloseGame();
            ShowLibrary();
            ShowError($"The game stopped: {error.Message}");
        });
        _tracker = new TrackerPanel(session, _settings, _dialogs) { IsVisible = _settings.ShowTracker && session.Tracker is not null };
        _tracker.PokemonClicked += ShowPokemon;
        _tracker.Party.Clicked += member =>
        {
            if (member.IsEgg)
                Toast("It is still an egg.");
            else
                ShowPokemon(member.Key);
        };
        _tracker.Party.Swapped += SwapParty;
        _toolbar = BuildToolbar(game);

        var layout = new DockPanel();
        DockPanel.SetDock(_toolbar, Dock.Top);
        DockPanel.SetDock(_tracker, Dock.Right);
        layout.Children.AddRange([_toolbar, _tracker, view]);
        _screen.Content = layout;
        FitToWindowState();
        Title = $"{game.Name} - Pokemulator";

        session.Start();
        _updateTimer.Start();
        bool needsRules = false;
        session.Synchronized(() => needsRules = session.Tracker?.NeedsRules ?? false);
        if (needsRules)
            ShowRules("Choose your rules", canCancel: false);
        PauseOrResume();
    }

    private void CloseGame()
    {
        _updateTimer.Stop();
        GameSession? session = _session;
        _session = null;
        session?.Dispose();
        _audio?.Dispose();
        (_audio, _view, _tracker, _toolbar, _speed, _game) = (null, null, null, null, null, null);
        _input.Release();
        KeepAwake.Set(false);
    }

    /// <summary>The game waits while anything is in front of it, or the window is minimised.</summary>
    private void PauseOrResume()
    {
        if (_session is not { } session)
            return;
        bool pause = _dialogs.AnyOpen || _choosingFile || WindowState == WindowState.Minimized;
        if (pause)
            session.Pause();
        else
            session.Resume();
        KeepAwake.Set(!pause);
    }

    private Control BuildToolbar(Game game)
    {
        _speed = Ui.Label("");
        ShowSpeed();
        Button speed = null!;
        speed = Ui.ButtonAround(_speed, () => ShowSpeeds(speed));
        ToolTip.SetTip(speed, "Change speed");
        StackPanel buttons = Ui.Row(8, Ui.Button("Menu", ShowMenu), Ui.Button("States", ShowStates), speed, Ui.Button("Tracker", ToggleTracker),
            Ui.Button("Full screen", ToggleFullScreen));
        ToolTip.SetTip(buttons.Children[^1], "F11 to go in and out");
        TextBlock name = Ui.Label(game.Name, colour: Ui.Muted);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(14, 0, 0, 0);
        name.TextWrapping = Avalonia.Media.TextWrapping.NoWrap;
        name.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;

        var bar = new DockPanel { Margin = new Thickness(12, 10) };
        DockPanel.SetDock(buttons, Dock.Left);
        bar.Children.AddRange([buttons, name]);
        return bar;
    }

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _beforeFullScreen;
            return;
        }
        _beforeFullScreen = WindowState;
        WindowState = WindowState.FullScreen;
    }

    private void FitToWindowState()
    {
        if (_toolbar is null || _tracker is null)
            return;
        bool isFull = WindowState == WindowState.FullScreen;
        _toolbar.IsVisible = !isFull;
        _tracker.Margin = new Thickness(12, isFull ? 12 : 0, 12, 12);
    }

    /// <summary>Lets the player pick a speed from a list by the button. The game carries on behind it.</summary>
    private void ShowSpeeds(Button button)
    {
        ReleaseEverything();
        _speeds = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach ((GameSpeed speed, string label) in GameSpeeds.All)
        {
            var item = new MenuItem { Header = label, ToggleType = MenuItemToggleType.Radio, IsChecked = speed == _session!.Speed };
            item.Click += (_, _) =>
            {
                if (_session is null)
                    return;
                _session.Speed = speed;
                ShowSpeed();
            };
            _speeds.Items.Add(item);
        }
        _speeds.ShowAt(button);
    }

    private void ToggleSpeed()
    {
        _session!.ToggleSpeed();
        ShowSpeed();
    }

    private void ShowSpeed()
    {
        _speed!.Text = _session!.Speed.Label();
        _speed.Foreground = _session.Speed != GameSpeed.Normal ? Ui.Good : Ui.Text;
    }

    private void ToggleTracker()
    {
        if (_session?.Tracker is null)
        {
            Toast("This game is not tracked.");
            return;
        }
        _settings.ShowTracker = !_settings.ShowTracker;
        _tracker!.IsVisible = _settings.ShowTracker;
    }

    private void OnRunEvent(RunEvent entry)
    {
        _tracker!.Refresh();
        if (entry.Kind is not RunEventKind.Revived)
            Toast(entry.Text);
        if (entry.Kind == RunEventKind.RunStarted && _session!.Tracker!.StartedWithoutRules)
            ShowRules("Choose your rules for this run", canCancel: false);
    }

    // Party

    private void SwapParty(PartyMember first, PartyMember second)
    {
        if (_session?.TrySwapParty(first.Key, second.Key) == false)
            Toast("You can only change the order while you are free to walk around.");
        _tracker?.Update();
    }

    private void ShowBoxes(BoxScreen screen)
    {
        var form = new BoxesForm(screen);
        form.Clicked += entry =>
        {
            Action close = () => { };
            StackPanel choices = Ui.Column(6, screen.ChoicesFor(entry).Select(choice => Ui.Button(choice.Label, () =>
            {
                close();
                if (screen.Do(choice) is { } problem)
                    Toast(problem);
                form.Show();
                _tracker?.Update();
            })));
            DialogButton[] buttons = entry.IsEgg ? [DialogButton.Close]
                : [new DialogButton("Details", () => { ShowPokemon(entry.Key); return true; }), DialogButton.Close];
            close = _dialogs.Show(entry.Text, choices, buttons, width: 380);
        };
        _dialogs.Show("Boxes", form, [DialogButton.Close], width: 560);
    }

    private void ShowPokemon(string key)
    {
        if (_session is not { } session)
            return;
        PokemonSheet? sheet = session.ReadSheet(key);
        bool? dead = null;
        string? nickname = null;
        session.Synchronized(() =>
        {
            TrackedPokemon? tracked = session.Tracker?.Run?.Find(key);
            (dead, nickname) = (tracked?.IsDead, tracked?.Nickname);
        });
        if (sheet is null && dead is null)
            return;

        List<DialogButton> buttons = [];
        if (dead is { } isDead)
            buttons.Add(new DialogButton(isDead ? "Mark alive" : "Mark dead", () =>
            {
                session.Synchronized(() => session.Tracker!.SetDead(key, !isDead));
                _tracker?.Refresh();
                _tracker?.Update();
                return true;
            }));
        if (sheet is not null)
            buttons.Add(new DialogButton("Rename", () => { ShowRename(sheet); return true; }));
        buttons.Add(DialogButton.Close);
        _dialogs.Show(sheet is null ? nickname! : SheetReport.Title(sheet),
            sheet is null ? Ui.Label("Not in your party or PC, so there are no details to show.", 14) : new PokemonSheetView(sheet), [.. buttons]);
    }

    private void ShowRename(PokemonSheet sheet)
    {
        GameSession session = _session!;
        var name = new TextBox { Text = sheet.Pokemon.Nickname, PlaceholderText = sheet.Species, MaxLength = Pokemon.NicknameLength };
        TextBlock problem = Ui.Label("", colour: Ui.Bad);
        StackPanel content = Ui.Column(8, Ui.Label($"Up to {Pokemon.NicknameLength} characters. Leave it empty to go back to {sheet.Species}."), name, problem);
        Action close = _dialogs.Show($"Rename {sheet.Pokemon.Nickname}", content, [new DialogButton("Rename", Rename, IsMain: true), DialogButton.Cancel]);
        name.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            if (Rename())
                close();
        };
        name.SelectAll();
        name.Focus();

        bool Rename()
        {
            string wanted = (name.Text ?? "").Trim();
            if (!session.CanEncode(wanted))
            {
                problem.Text = "The game can only show plain letters, numbers and simple punctuation.";
                return false;
            }
            if (!session.TryRename(sheet.Pokemon.Key, wanted))
                Toast("You can only rename Pokemon while you are free to walk around.");
            _tracker?.Refresh();
            _tracker?.Update();
            return true;
        }
    }

    // Save states

    private void ShowStates()
    {
        if (_session is not { } session)
            return;
        var form = new StatesForm(session);
        Action close = _dialogs.Show("Save states", form, [DialogButton.Close], width: 520);
        form.SaveClicked += (slot, used) =>
        {
            if (used)
                _dialogs.Message("", $"Replace the state in slot {slot}?", DialogButton.Do("Replace", () => Save(slot)), DialogButton.Cancel);
            else
                Save(slot);
        };
        form.LoadClicked += slot => Attempt(() =>
        {
            if (!session.LoadState(slot))
                throw new InvalidDataException("That save state could not be loaded. Your game has not changed.");
            close();
            _tracker?.Refresh();
        });

        void Save(int slot) => Attempt(() =>
        {
            session.SaveState(slot);
            form.Refresh();
            Toast($"Saved to slot {slot}.");
        });
    }

    // Menu

    private void ShowMenu()
    {
        if (_session is not { } session || _game is not { } game)
            return;
        Action close = () => { };
        StackPanel items = Ui.Column(6);
        if (session.Latest?.Party.Count > 0 && new BoxScreen(session) is { IsAvailable: true } boxes)
            Add("Boxes", () => ShowBoxes(boxes));
        if (session.Tracker is not null)
        {
            Add("Nuzlocke rules", () => ShowRules("Nuzlocke rules", canCancel: true));
            Add("Encounter list settings", ShowEncounterSettings);
        }
        Add("Controls", ShowControls);
        Add(_settings.Muted ? "Turn sound on" : "Turn sound off", () => _audio!.Muted = _settings.Muted = !_settings.Muted);
        Add("Back up this game", () => BackUp([game], $"{game.Name} backup {DateTime.Now:yyyy-MM-dd}.zip", settings: null));
        Add("Export save", ExportSave);
        Add("Import save", ImportSave);
        Add("Restart game", () => _dialogs.Message("Restart the game?", "Anything since your last in-game save is lost. Your Nuzlocke record is kept.",
            DialogButton.Do("Restart", session.Reset), DialogButton.Cancel));
        Add("Choose another game", () => { CloseGame(); ShowLibrary(); });
        Add("Licences", ShowLicences);
        close = _dialogs.Show(game.Name, items, [DialogButton.Close], width: 380);

        void Add(string text, Action action) => items.Children.Add(Ui.Button(text, () => { close(); action(); }));
    }

    private async void ExportSave()
    {
        if (_game is not { } game || await ChooseWhereToSave($"{game.Name}.sav", Saves) is not { } path)
            return;
        Attempt(() =>
        {
            _library.ExportSave(game, () => File.Create(path));
            Toast("Save exported.");
        });
    }

    private async void ImportSave()
    {
        if (_game is not { } game || await ChooseFile("Import save", Saves) is not { } path)
            return;
        CloseGame();
        Attempt(() =>
        {
            using FileStream save = File.OpenRead(path);
            _library.ImportSave(game, save);
            Toast("Save imported. The old one was kept as a backup.");
        });
        Play(game);
    }

    private void ShowEncounterSettings()
    {
        RadioButton[] choices =
        [
            Choice(EncounterList.All, "Show every area"),
            Choice(EncounterList.Visited, "Show areas once I have visited them"),
            Choice(EncounterList.Hidden, "Hide, and show only my own encounters"),
        ];
        CheckBox special = Ui.Check("Include gifts, trades and one-off battles", _settings.ShowSpecial);
        CheckBox hideGifts = Ui.Check("Hide which Pokemon gifts, eggs and trades are until I get them", _settings.HideGifts);
        hideGifts.IsEnabled = _settings.ShowSpecial;
        special.IsCheckedChanged += (_, _) => hideGifts.IsEnabled = special.IsChecked == true;
        _dialogs.Show("Encounter list settings", Ui.Column(8, [.. choices, special, hideGifts]),
        [
            DialogButton.Do("Save", () =>
            {
                _settings.Encounters = (EncounterList)choices.First(c => c.IsChecked == true).Tag!;
                _settings.ShowSpecial = special.IsChecked == true;
                _settings.HideGifts = hideGifts.IsChecked == true;
                _tracker?.Refresh();
            }), DialogButton.Cancel,
        ]);

        RadioButton Choice(EncounterList value, string text) =>
            new() { Content = Ui.Label(text), Tag = value, GroupName = "encounters", IsChecked = _settings.Encounters == value };
    }

    /// <summary>Shows the rules for the current run, or the next one if none has started.</summary>
    private void ShowRules(string title, bool canCancel)
    {
        GameSession session = _session!;
        NuzlockeRules rules = new();
        session.Synchronized(() => rules = session.Tracker!.Rules);
        EditRules(title, rules, changed =>
        {
            session.Synchronized(() => session.Tracker!.SetRules(changed));
            _tracker?.Refresh();
        }, unavailable: session.UnavailableRules, bosses: session.Data?.BossesOn(session.Latest?.Difficulty ?? 0), canCancel: canCancel);
    }

    /// <param name="about">Says what the rules are for.</param>
    private void EditRules(string title, NuzlockeRules rules, Action<NuzlockeRules> save, string? about = null,
        IReadOnlyList<string>? unavailable = null, IReadOnlyList<Boss>? bosses = null, bool canCancel = true)
    {
        var form = new RulesForm(rules, _settings, _dialogs, unavailable ?? [], bosses);
        if (about is not null)
            form.Children.Insert(0, Ui.Label(about, colour: Ui.Muted));
        DialogButton done = DialogButton.Do(canCancel ? "Save" : "Start", () => save(form.Rules));
        _dialogs.Show(title, form, canCancel ? [done, DialogButton.Cancel] : [done], canClose: canCancel, width: 520);
    }

    private void ShowLicences()
    {
        using var reader = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("notices")!);
        _dialogs.Show("Licences", Ui.Label(reader.ReadToEnd()), [DialogButton.Close], width: 720);
    }

    /// <summary>Shows a dialog and runs something once it closes, however that happens.</summary>
    private void ShowUntilClosed(string title, Control content, Action closed, params DialogButton[] buttons)
    {
        content.DetachedFromVisualTree += (_, _) => closed();
        _dialogs.Show(title, content, buttons, width: 520);
    }

    private void Attempt(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (IsExpected(error))
        {
            ShowError(error.Message);
        }
    }

    private static bool IsExpected(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException;

    private void ShowError(string message) => _dialogs.Message("Something went wrong", message);

    private void Toast(string text)
    {
        var toast = new Border
        {
            Child = Ui.Label(text, 14),
            Background = Ui.Raised,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 9),
            MaxWidth = 420,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _toasts.Children.Add(toast);
        DispatcherTimer.RunOnce(() => _toasts.Children.Remove(toast), TimeSpan.FromSeconds(4));
    }
}
