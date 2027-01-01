using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Pokemulator.Core.Backups;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Input;
using Pokemulator.Core.Library;
using Pokemulator.Core.Look;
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
    private Sprites? _sprites;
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
        MinWidth = 760;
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

        Application.Current!.PlatformSettings!.ColorValuesChanged += (_, _) => WearLook();
        Attempt(_library.FinishInterruptedRestore);
        ShowLibrary();
        _pollTimer.Start();
        ShowNewsOnce();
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
                case InputAction.SwapScreens: _view?.Swap(); break;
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
        Game? last = games.MaxBy(g => g.LastPlayed);
        WearLookFor(last);
        var view = new LibraryView(games, waiting, last, _settings.Order);
        view.Picked += Play;
        view.RulesClicked += game =>
        {
            if (game is null)
                ShowDefaultRules();
            else
                ShowRulesFor(game);
        };
        view.LookClicked += ShowLook;
        view.AddClicked += AddGame;
        view.OrderPicked += order =>
        {
            _settings.Order = order;
            Dispatcher.UIThread.Post(ShowLibrary); // Not from inside the picker it replaces.
        };
        view.BackUpClicked += () => BackUp([.. games, .. waiting], $"Pokemulator backup {DateTime.Now:yyyy-MM-dd}.zip", _settings.Export());
        view.RestoreClicked += ChooseBackup;
        view.NewsClicked += () => ShowNews(WhatsNew.All);
        _screen.Content = view;
    }

    /// <summary>Tells the player what an update brought, the first time it opens.</summary>
    private void ShowNewsOnce()
    {
        IReadOnlyList<WhatsNew> news = WhatsNew.Since(_settings.SeenVersion, isNewPlayer: _library.Games.Count == 0);
        if (_settings.SeenVersion != WhatsNew.ThisVersion)
            _settings.SeenVersion = WhatsNew.ThisVersion;
        if (news.Count > 0)
            ShowNews(news);
    }

    private void ShowNews(IReadOnlyList<WhatsNew> versions) => _dialogs.Show("What's new",
        Ui.Column(18, versions.Select(v => Ui.Column(6, Ui.Heading(v.Version), Ui.Label(v.Text, 14)))), [DialogButton.Close], width: 560);

    // Look

    /// <param name="game">The one being played, or the last one that was.</param>
    private void WearLookFor(Game? game)
    {
        Ui.Wear(_settings.Look.For(game, Application.Current!.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark));
        Background = Ui.Page;
        Foreground = Ui.Text;
        FontFamily = Ui.Plain;
        FontSize = 13 * Ui.FontScale(title: false);
    }

    /// <summary>Builds the screen again in the look the player has chosen.</summary>
    private void WearLook()
    {
        if (_session is null)
            ShowLibrary();
        else
            ShowGame();
    }

    private void ShowLook()
    {
        var form = new LookForm(_settings.Look);
        Action close = _dialogs.Show("Look", form, [new DialogButton("Done", IsMain: true)], width: 420);
        form.Picked += look => Dispatcher.UIThread.Post(() => // Not from inside the picker it replaces.
        {
            _settings.Look = look;
            WearLook();
            ShowLook(); // Again, in the new colours.
            close();
        });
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
        bool isOver = false;
        Attempt(() =>
        {
            isOver = game.OpenRuns(_settings.DefaultRules).Latest is { HasFailed: true };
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
        view.PictureClicked += session.Tap;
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
        view.OneLarge = _settings.OneLargeScreen;
        _sprites = new Sprites(game.RomPath);
        ShowGame();
        Title = $"{game.Name} - Pokemulator";

        session.Start();
        _updateTimer.Start();
        bool needsRules = false;
        session.Synchronized(() => needsRules = session.Tracker?.NeedsRules ?? false);
        if (needsRules)
            ShowRules("Choose your rules", canCancel: false);
        if (isOver)
            ShowRunOver(); // The app closed before the player answered.
        PauseOrResume();
    }

    /// <summary>Puts the toolbar and tracker around the game that is open.</summary>
    private void ShowGame()
    {
        if (_session is not { } session || _game is not { } game)
            return;
        WearLookFor(game);
        _tracker = new TrackerPanel(session, _settings, _dialogs, _sprites!) { IsVisible = _settings.ShowTracker && session.Tracker is not null };
        _tracker.PokemonClicked += ShowPokemon;
        _tracker.Party.Clicked += member =>
        {
            if (member.IsEgg)
                _dialogs.Message(member.Name, "It is still an egg.", [.. MoveToBoxButton(member.Key, moved: null), DialogButton.Close]);
            else
                ShowPokemon(member.Key);
        };
        _tracker.Party.Swapped += SwapParty;
        _tracker.Party.EmptyClicked += ShowBoxPicker;
        _toolbar = BuildToolbar(game);

        (_view!.Parent as Panel)?.Children.Remove(_view);
        var layout = new DockPanel { Background = Ui.Page };
        DockPanel.SetDock(_toolbar, Dock.Top);
        DockPanel.SetDock(_tracker, Dock.Right);
        layout.Children.AddRange([_toolbar, _tracker, _view]);
        _screen.Content = layout;
        FitToWindowState();
    }

    private void CloseGame()
    {
        _updateTimer.Stop();
        GameSession? session = _session;
        _session = null;
        session?.Dispose();
        _audio?.Dispose();
        _sprites?.Dispose();
        _sprites = null;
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
        _speed = Ui.Label("", 14, Ui.OnBar);
        ShowSpeed();
        Button speed = null!;
        speed = Ui.ButtonAround(_speed, () => ShowSpeeds(speed), ButtonKind.Bar);
        ToolTip.SetTip(speed, "Change speed");
        StackPanel buttons = Ui.Line(4, Button("Menu", ShowMenu), Button("States", ShowStates), speed, Button("Tracker", ToggleTracker),
            Button("Full screen", ToggleFullScreen));
        ToolTip.SetTip(buttons.Children[^1], "F11 to go in and out");
        if (_session!.Console == GameConsole.Ds && _settings.OneLargeScreen)
            buttons.Children.Add(Ui.DrawnButton(PixelArt.Swap, "Swap the DS's screens", () => _view?.Swap(), ButtonKind.Bar));
        buttons.Children.Add(Ui.DrawnButton(PixelArt.Palette, "Theme and brightness", ShowLook, ButtonKind.Bar));
        TextBlock name = Ui.OneLine(Ui.Label(game.Name, 14, Ui.OnBar, title: true));
        name.VerticalAlignment = VerticalAlignment.Center;
        name.HorizontalAlignment = HorizontalAlignment.Right;
        return new Border { Background = Ui.Bar, Padding = new Thickness(8, 6, 20, 6), Child = Ui.Beside(name, buttons, Dock.Left, gap: 14) };

        static Button Button(string text, Action clicked) => Ui.Button(text, clicked, ButtonKind.Bar);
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
        _tracker.Margin = new Thickness(0, 12, 12, 12);
        _view!.Margin = new Thickness(isFull ? 0 : 12);
        _view.IsFramed = !isFull;
        _view.InvalidateVisual();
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

    private void ShowSpeed() => _speed!.Text = _session!.Speed.Label();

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
        if (entry.Kind == RunEventKind.RunFailed)
            ShowRunOver();
    }

    // Runs

    private void ShowRunOver()
    {
        GameSession session = _session!;
        session.Pause(); // So that the record on disk is up to date.
        _dialogs.Show("You whited out", Ui.Label(RunLog.DescribeEnd(_game!.Runs), 14),
        [
            new DialogButton("Keep playing", () =>
            {
                session.Synchronized(() => session.Tracker!.KeepPlaying());
                _tracker?.Refresh();
                return true;
            }),
            DialogButton.Do("Start a new run", () => Dispatcher.UIThread.Post(StartNextRun)),
        ], canClose: false);
    }

    private void StartNextRun() => ChangeRun("Backing up this run...", runs => runs.StartNext() is { } kept
        ? $"Run {kept} is backed up in the run log." : "The game has started again.");

    /// <param name="change">Returns what to tell the player.</param>
    private void ChangeRun(string message, Func<RunHistory, string> change)
    {
        if (_game is not { } game)
            return;
        string done = "";
        CloseGame(); // So that everything is on disk.
        RunWithMessage(message, () => done = change(game.Runs), () =>
        {
            Play(game);
            Toast(done);
        }, () => Play(game));
    }

    private void ShowRunLog() => Attempt(() =>
    {
        _session!.Pause();
        RunLog log = RunLog.Read(_game!.Runs);
        Action close = () => { };
        StackPanel list = Ui.Column(16, Ui.Label(log.Summary, 14));
        foreach (RunLogRow row in log.Rows)
        {
            StackPanel entry = Ui.Column(4, Ui.Label(row.Title, 15, row.IsBest ? Ui.Good : Ui.Text), Ui.Label(row.Detail, colour: Ui.Muted));
            if (row.CanReturn)
                entry.Children.Add(Ui.Button($"Go back to run {row.Number}", () => _dialogs.Message($"Go back to run {row.Number}?", RunLog.AboutReturning,
                    DialogButton.Do("Go back", () => Dispatcher.UIThread.Post(() =>
                    {
                        close();
                        ChangeRun($"Going back to run {row.Number}...", runs =>
                        {
                            runs.GoBackTo(row.Number);
                            return $"This is run {row.Number}.";
                        });
                    })), DialogButton.Cancel)));
            list.Children.Add(entry);
        }
        close = _dialogs.Show("Run log", list,
        [
            new DialogButton("New run", () =>
            {
                _dialogs.Message("Start a new run?", RunLog.AboutStarting, DialogButton.Do("Start", () => Dispatcher.UIThread.Post(StartNextRun)), DialogButton.Cancel);
                return true;
            }), DialogButton.Close,
        ], width: 520);
    });

    // Party

    private void SwapParty(PartyMember first, PartyMember second)
    {
        if (_session?.TrySwapParty(first.Key, second.Key) == false)
            Toast("You can only change the order while you are free to walk around.");
        _tracker?.Update();
    }

    private void ShowBoxes(BoxScreen screen)
    {
        var form = new BoxesForm(screen, _sprites!);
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
            }, ButtonKind.Row)));
            DialogButton[] buttons = entry.IsEgg ? [DialogButton.Close]
                : [new DialogButton("Details", () => { ShowPokemon(entry.Key, () => { screen.Refresh(); form.Show(); }); return true; }), DialogButton.Close];
            close = _dialogs.Show(entry.Text, choices, buttons, width: 380);
        };
        _dialogs.Show("Boxes", form, [DialogButton.Close], width: 620);
    }

    /// <summary>Lets the player pick a Pokemon from the PC to join the party.</summary>
    private void ShowBoxPicker()
    {
        if (_session is not { } session)
            return;
        var screen = new BoxScreen(session);
        if (!screen.IsAvailable)
        {
            Toast("There are no boxes to take a Pokemon from yet.");
            return;
        }
        screen.ShowFirstWithPokemon();
        var form = new BoxesForm(screen, _sprites!, showsParty: false);
        Action close = _dialogs.Show("Move to your party", form, [DialogButton.Close], width: 620);
        form.Clicked += entry =>
        {
            if (Move(screen, BoxScreen.ChoiceToParty(entry), moved: null))
                close();
            else
                form.Show();
        };
    }

    private bool Move(BoxScreen screen, BoxScreen.Choice choice, Action? moved)
    {
        if (screen.Do(choice) is { } problem)
        {
            Toast(problem);
            return false;
        }
        moved?.Invoke();
        _tracker?.Update();
        return true;
    }

    /// <summary>A button to move a Pokemon to the PC, if it is in the party and there is room.</summary>
    private DialogButton[] MoveToBoxButton(string key, Action? moved)
    {
        var screen = new BoxScreen(_session!);
        return screen.ChoiceToBox(key) is { } choice ? [new DialogButton(choice.Label, () => Move(screen, choice, moved))] : [];
    }

    private void ShowPokemon(string key) => ShowPokemon(key, moved: null);

    /// <param name="moved">Called after it has gone to a box from here.</param>
    private void ShowPokemon(string key, Action? moved)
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

        List<DialogButton> buttons = [.. MoveToBoxButton(key, moved)];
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
            sheet is null ? Ui.Label("Not in your party or PC, so there are no details to show.", 14) : new PokemonSheetView(sheet, _sprites!.Front(sheet.Pokemon.Sprite)), [.. buttons], width: 560);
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
            Add("Run log", ShowRunLog);
            Add("Encounter list settings", ShowEncounterSettings);
        }
        Add("Look", ShowLook);
        if (session.Console == GameConsole.Ds)
            Add(_settings.OneLargeScreen ? "Show both DS screens large" : "Show one large DS screen", () =>
            {
                _view!.OneLarge = _settings.OneLargeScreen = !_settings.OneLargeScreen;
                ShowGame();
            });
        Add("Controls", ShowControls);
        Add(_settings.Muted ? "Turn sound on" : "Turn sound off", () => _audio!.Muted = _settings.Muted = !_settings.Muted);
        Add("Back up this game", () => BackUp([game], $"{game.Name} backup {DateTime.Now:yyyy-MM-dd}.zip", settings: null));
        Add("Export save", ExportSave);
        Add("Import save", ImportSave);
        Add("Restart game", () => _dialogs.Message("Restart the game?", "Anything since your last in-game save is lost. Your Nuzlocke record is kept.",
            DialogButton.Do("Restart", session.Reset), DialogButton.Cancel));
        Add("Choose another game", () => { CloseGame(); ShowLibrary(); });
        Add("What's new", () => ShowNews(WhatsNew.All));
        Add("Licences", ShowLicences);
        close = _dialogs.Show(game.Name, items, [DialogButton.Close], width: 380);

        void Add(string text, Action action) => items.Children.Add(Ui.Button(text, () => { close(); action(); }, ButtonKind.Row));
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
            Child = Ui.Label(text, 14, Ui.OnBar),
            Background = Ui.Bar,
            CornerRadius = new CornerRadius(Ui.Corner),
            Padding = new Thickness(14, 9),
            MaxWidth = 420,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _toasts.Children.Add(toast);
        DispatcherTimer.RunOnce(() => _toasts.Children.Remove(toast), TimeSpan.FromSeconds(4));
    }
}
