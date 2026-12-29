using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Database;
using Android.OS;
using Android.Provider;
using Android.Views;
using Pokemulator.Core.Backups;
using Pokemulator.Core.Games;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Input;
using Pokemulator.Core.Library;
using Pokemulator.Core.Reports;
using Pokemulator.Core.Tracking;
using Orientation = Android.Widget.Orientation;
using Uri = Android.Net.Uri;

namespace Pokemulator.Android;

[Activity(MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode
        | ConfigChanges.Density)]
// Lets the randomiser app, or a file manager, hand over a game.
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataScheme = "content", DataMimeType = "application/octet-stream")]
public sealed class MainActivity : Activity
{
    private const int PickRom = 1, PickSave = 2, CreateSave = 3, CreateGameBackup = 4, CreateFullBackup = 5, PickBackup = 6;
    private const int RefreshMilliseconds = 250;

    private readonly Handler _handler = new(Looper.MainLooper!);
    private GameLibrary _library = null!;
    private Game? _game;
    private GameSession? _session;
    private AudioOutput? _audio;
    private GameView? _gameView;
    private GamepadView? _gamepad;
    private PartyStrip? _party;
    private SidePanel? _side;
    private ScreenShape _shape;
    private TrackerPanel? _tracker;
    private ViewGroup? _trackerHost;
    private Preferences _preferences = null!;
    private bool _muted;
    private readonly List<AlertDialog> _dialogs = [];
    private bool _working;
    private int? _area;
    private FrameLayout? _root;
    private LinearLayout? _toolbar;
    private Button? _speed;
    private LayoutEditor? _layoutEditor;
    private ControllerState _controller = null!;
    private ControllerBindings _bindings = null!;
    private GameKeys _touchKeys;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _library = new GameLibrary(Path.Combine(FilesDir!.AbsolutePath, "games"), CacheDir!.AbsolutePath);
        Attempt(_library.FinishInterruptedRestore);
        _preferences = new Preferences(this);
        _bindings = _preferences.Controller;
        _controller = new ControllerState(_bindings);
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);

        // Reopen the game Android closed, but only then. Choosing the app fresh starts at the library.
        string? open = savedInstanceState?.GetString("game");
        if (_library.Games.FirstOrDefault(g => g.Directory == open) is { } game)
        {
            Play(game);
            return;
        }
        ShowLibrary();
        // Android can start the app again with the request it was first opened with, which has been dealt with by then.
        if (savedInstanceState is null && Intent is { } intent && !intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory))
            OpenFromAnotherApp(intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (intent is not null)
            OpenFromAnotherApp(intent);
    }

    /// <summary>Copies in and plays a game another app asked to open. The game being played is kept where it was.</summary>
    private void OpenFromAnotherApp(Intent intent)
    {
        // Other kinds of address could point at this app's own files.
        if (intent.Action != Intent.ActionView || intent.Data is not { Scheme: ContentResolver.SchemeContent } uri)
            return;
        if (_working)
        {
            Toast("Pokemulator is busy. Try again in a moment.");
            return;
        }
        foreach (AlertDialog dialog in _dialogs.ToArray())
            dialog.Dismiss(); // They are about the game being closed.
        _dialogs.Clear();
        Game? previous = _game;
        CloseGame();
        ImportRom(uri, previous is null ? null : () => Play(previous));
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        base.OnSaveInstanceState(outState);
        outState.PutString("game", _game?.Directory);
    }

    protected override void OnPause()
    {
        _session?.Pause();
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        ResumeIfIdle();
    }

    protected override void OnDestroy()
    {
        CloseGame();
        base.OnDestroy();
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        if (_session is null)
        {
            ShowLibrary(); // Its sizes depend on the screen.
            return;
        }
        bool editing = _layoutEditor is not null;
        if (editing)
            _preferences.SetButtons(_shape, IsDs, _gamepad!.Arrangement); // Turning or unfolding the phone moves on to its other layout.
        _layoutEditor = null;
        ShowGame();
        if (editing)
            EditLayout();
    }

#pragma warning disable CA1422 // The replacement needs Android 13, and this still works on every version.
    public override void OnBackPressed()
    {
        if (_layoutEditor is not null)
            CloseLayoutEditor(save: false);
        else if (_tracker is not null)
            ToggleTracker();
        else if (_session is not null)
            ShowMenu();
        else
            base.OnBackPressed();
    }
#pragma warning restore CA1422

    // Controllers and keyboards

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is null || _session is null || _layoutEditor is not null || _bindings.Find((int)e.KeyCode) is not { } action)
            return base.DispatchKeyEvent(e);
        // The tracker is moved through with the same buttons, so only the one that closes it is ours.
        if (_tracker is not null && action != InputAction.Tracker)
            return base.DispatchKeyEvent(e);

        if (ControllerButtons.IsController(e))
            HideButtons();
        Apply(_controller.SetButton((int)e.KeyCode, e.Action == KeyEventActions.Down));
        return true;
    }

    public override bool DispatchGenericMotionEvent(MotionEvent? e)
    {
        if (e is null || _session is null || _layoutEditor is not null || _tracker is not null || !ControllerButtons.IsStickMove(e))
            return base.DispatchGenericMotionEvent(e);
        int[] held = [.. ControllerButtons.Held(e)];
        if (held.Length > 0)
            HideButtons();
        Apply(_controller.SetAxes(held));
        return true;
    }

    public override bool DispatchTouchEvent(MotionEvent? e)
    {
        if (_gamepad is not null)
            _gamepad.Visibility = ViewStates.Visible;
        return base.DispatchTouchEvent(e);
    }

    /// <summary>A dialog or another app now gets the button releases, so nothing may stay held here.</summary>
    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (!hasFocus)
            ReleaseButtons();
    }

    private void HideButtons()
    {
        if (_preferences.HideButtonsForController && _gamepad is not null)
            _gamepad.Visibility = ViewStates.Invisible;
    }

    private void Apply(IReadOnlyList<InputAction> started)
    {
        SendKeys();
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

    private void SendKeys()
    {
        if (_session is not null)
            _session.Keys = _touchKeys | _controller.Keys;
    }

    private void ReleaseButtons()
    {
        _gamepad?.Release();
        _controller.Release();
        SendKeys();
    }

    private void ShowController()
    {
        var view = new ControllerView(this, _preferences.Controller, _preferences.HideButtonsForController);
        ShowPaused(new AlertDialog.Builder(this).SetTitle("Controller")!.SetView(view)!
            .SetPositiveButton("Save", (_, _) =>
            {
                _preferences.Controller = _bindings = view.Bindings;
                _preferences.HideButtonsForController = view.HideButtons;
                _controller = new ControllerState(_bindings);
            })!
            .SetNegativeButton("Cancel", (_, _) => { })!);
    }

    // On-screen buttons

    private void EditLayout()
    {
        if (_tracker is not null)
            ToggleTracker();
        _session!.Pause();
        _toolbar!.Visibility = ViewStates.Invisible;
        // Still shown, because the picture can end up behind it.
        View party = _side is not null ? _side : _party!;
        party.Enabled = false;
        party.Alpha = 0.4f;
        _gamepad!.Visibility = ViewStates.Visible;
        _gamepad.Editing = _gameView!.Editing = true;
        _layoutEditor = new LayoutEditor(this, _gamepad, _gameView, () => CloseLayoutEditor(save: true), () => CloseLayoutEditor(save: false));
        int width = Math.Min(Resources!.DisplayMetrics!.WidthPixels, this.Dp(340));
        _root!.AddView(_layoutEditor, new FrameLayout.LayoutParams(width, Ui.Wrap, GravityFlags.Top | GravityFlags.CenterHorizontal));
    }

    private void CloseLayoutEditor(bool save)
    {
        _layoutEditor = null;
        if (save)
            _preferences.SetButtons(_shape, IsDs, _gamepad!.Arrangement);
        ShowGame();
        ResumeIfIdle();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (resultCode != Result.Ok || data?.Data is not { } uri)
            return;
        switch (requestCode)
        {
            case PickRom:
                ImportRom(uri);
                break;
            case PickSave when _game is { } game:
                Attempt(() =>
                {
                    CloseGame();
                    using Stream save = OpenInput(uri);
                    _library.ImportSave(game, save);
                    Toast("Save imported. The old one was kept as a backup.");
                });
                Play(game);
                break;
            case CreateSave when _game is { } game:
                Attempt(() =>
                {
                    _library.ExportSave(game, () => OpenOutput(uri));
                    Toast("Save exported.");
                });
                break;
            case CreateGameBackup when _game is { } game:
                CloseGame(); // So that everything is on disk.
                RunWithMessage("Backing up...", () => _library.BackUp([game], settings: null, () => OpenOutput(uri)), () =>
                {
                    Play(game);
                    Toast("Backup saved.");
                }, () => Play(game));
                break;
            case CreateFullBackup:
                RunWithMessage("Backing up...", () => _library.BackUp([.. _library.Games, .. _library.Waiting], _preferences.Export(), () => OpenOutput(uri)),
                    () => Toast("Backup saved."));
                break;
            case PickBackup:
                ReadBackup(uri);
                break;
        }
    }

    // Library

    private void ShowLibrary()
    {
        int pad = this.Dp(20);
        var list = new LinearLayout(this) { Orientation = Orientation.Vertical };
        list.SetPadding(pad, pad, pad, pad);
        list.SetFitsSystemWindows(true);
        var header = new LinearLayout(this);
        header.SetGravity(GravityFlags.CenterVertical);
        header.AddView(Ui.Label(this, "Pokemulator", 26, bold: true), Ui.Linear(0, Ui.Wrap, 1));
        header.AddView(Ui.SettingsButton(this, "Default rules", ShowDefaultRules), Ui.Linear(this.Dp(48), this.Dp(48)));
        list.AddView(header);

        IReadOnlyList<Game> games = _library.Games;
        list.AddView(Ui.Label(this, games.Count == 0
                ? "Add your own copy of a Pokemon game to start. The English versions of the main games are tracked, from Red and Blue to Black 2 and White 2. Randomised copies and Pokemon Unbound work too."
                : "Choose a game", 15, Ui.Muted), Ui.Linear(Ui.Fill, Ui.Wrap, 0, this.Dp(4)));
        if (games.Count > 1)
            list.AddView(Ui.Button(this, $"Sort by: {GameOrders.All.First(o => o.Order == _preferences.Order).Label}", ChooseOrder),
                Ui.Linear(Ui.Wrap, this.Dp(40), 0, this.Dp(4)));
        foreach (GameGroup group in games.Arrange(_preferences.Order))
        {
            if (group.Heading is { } heading)
                list.AddView(Ui.Label(this, heading, 14, Ui.Good, bold: true), Ui.Linear(Ui.Fill, Ui.Wrap, 0, this.Dp(6)));
            foreach (Game game in group.Games)
            {
                var row = new LinearLayout(this);
                row.AddView(Ui.Button(this, game.Name, () => Play(game)), Ui.Linear(0, Ui.Fill, 1));
                if (game.IsTracked)
                {
                    LinearLayout.LayoutParams beside = Ui.Linear(this.Dp(56), Ui.Fill);
                    beside.LeftMargin = this.Dp(6);
                    row.AddView(Ui.SettingsButton(this, $"Rules for {game.Name}", () => ShowRulesFor(game)), beside);
                }
                list.AddView(row, Ui.Linear(Ui.Fill, this.Dp(56), 0, this.Dp(4)));
            }
        }

        Button add = Ui.Button(this, "Add a game", () => PickFile(PickRom));
        add.SetTextColor(Ui.Good);
        list.AddView(add, Ui.Linear(Ui.Fill, this.Dp(56), 0, this.Dp(4)));

        IReadOnlyList<Game> waiting = _library.Waiting;
        if (waiting.Count > 0)
            list.AddView(Ui.Label(this, $"Restored and waiting for you to add the game again: {string.Join(", ", waiting.Select(g => g.Name))}", 14, Ui.Warning),
                Ui.Linear(Ui.Fill, Ui.Wrap, 0, this.Dp(4)));

        list.AddView(Ui.Label(this, "Backups", 18, bold: true), Ui.Linear(Ui.Fill, Ui.Wrap, 0, this.Dp(12)));
        if (games.Count + waiting.Count > 0)
            list.AddView(Ui.Button(this, "Back up everything", () => CreateFile($"Pokemulator backup {DateTime.Now:yyyy-MM-dd}.zip", "application/zip", CreateFullBackup)),
                Ui.Linear(Ui.Fill, this.Dp(48), 0, this.Dp(4)));
        list.AddView(Ui.Button(this, "Restore a backup", () => PickFile(PickBackup)), Ui.Linear(Ui.Fill, this.Dp(48), 0, this.Dp(4)));

        var scroll = new ScrollView(this);
        scroll.AddView(list);
        SetContentView(scroll);
    }

    private void ChooseOrder()
    {
        int chosen = GameOrders.All.ToList().FindIndex(o => o.Order == _preferences.Order);
        ShowPaused(new AlertDialog.Builder(this).SetTitle("Sort games by")!
            .SetSingleChoiceItems([.. GameOrders.All.Select(o => o.Label)], chosen, (dialog, choice) =>
            {
                _preferences.Order = GameOrders.All[choice.Which].Order;
                ((AlertDialog)dialog!).Dismiss();
                ShowLibrary();
            })!
            .SetNegativeButton("Cancel", (_, _) => { })!);
    }

    private void ShowDefaultRules() => EditRules("Default rules", _preferences.DefaultRules, rules => _preferences.DefaultRules = rules,
        "New runs start with these. The settings icon beside a game changes the rules for that one.");

    /// <summary>Shows the rules of a game that is not open.</summary>
    private void ShowRulesFor(Game game) => Attempt(() =>
    {
        RunStore runs = game.OpenRuns(_preferences.DefaultRules);
        NuzlockeRun? run = runs.Current;
        string about = run is null
            ? $"For your next run of {game.Name}."
            : $"For {run.PlayerName}'s run, started {run.StartedAt.ToLocalTime():d MMMM yyyy}.";
        EditRules("Nuzlocke rules", run?.Rules ?? runs.ChosenRules ?? runs.Defaults, rules => Attempt(() => runs.SetRules(run, rules)), about);
    });

    private void PickFile(int request)
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*"); // Android has no file types for games or saves.
        OpenPicker(intent, request);
    }

    private void CreateFile(string name, string type, int request)
    {
        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(type);
        intent.PutExtra(Intent.ExtraTitle, name);
        OpenPicker(intent, request);
    }

    private void OpenPicker(Intent intent, int request)
    {
        try
        {
            StartActivityForResult(intent, request);
        }
        catch (ActivityNotFoundException)
        {
            ShowError("This device has no file picker. Enable or install the Files app and try again.");
        }
    }

    private void ImportRom(Uri uri, Action? failed = null)
    {
        Game? game = null;
        RunWithMessage("Adding game...", () =>
        {
            using Stream rom = OpenInput(uri);
            game = _library.Import(rom, Path.GetFileNameWithoutExtension(DisplayName(uri)));
        }, () => Play(game!), failed);
    }

    private Stream OpenInput(Uri uri) => ContentResolver!.OpenInputStream(uri) ?? throw new IOException("Could not open that file.");

    private Stream OpenOutput(Uri uri) => ContentResolver!.OpenOutputStream(uri, "wt") ?? throw new IOException("Could not write to that location.");

    private string DisplayName(Uri uri)
    {
        using ICursor? cursor = ContentResolver!.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
        return cursor is not null && cursor.MoveToFirst() && cursor.GetString(0) is { } name ? name : "Game";
    }

    /// <summary>Does slow work in the background behind a message, then carries on here.</summary>
    private void RunWithMessage(string message, Action work, Action done, Action? failed = null)
    {
        _working = true;
        AlertDialog wait = new AlertDialog.Builder(this).SetMessage(message)!.SetCancelable(false)!.Show()!;
        Task.Run(work).ContinueWith(task => RunOnUiThread(() =>
        {
            if (IsDestroyed)
                return;
            _working = false;
            wait.Dismiss();
            if (task.Exception is { } error)
            {
                failed?.Invoke();
                ShowError(error.InnerException!.Message);
            }
            else
            {
                done();
            }
        }));
    }

    // Backups

    private void ReadBackup(Uri uri)
    {
        FileStream? file = null;
        BackupContents? contents = null;
        RunWithMessage("Reading backup...", () =>
        {
            using Stream input = OpenInput(uri);
            (file, contents) = _library.OpenBackup(input);
        }, () => ConfirmRestore(file!, contents!));
    }

    private void ConfirmRestore(FileStream file, BackupContents contents)
    {
        string[] replaced = [.. contents.Games.Where(_library.HasProgress).Select(g => g.Name)];
        var message = new System.Text.StringBuilder($"Made on {contents.CreatedAt.ToLocalTime():d MMMM yyyy 'at' HH:mm}.\n\nIt holds: ");
        message.AppendJoin(", ", contents.Games.Select(g => g.Name).Concat(contents.Settings is null ? [] : ["your settings and button layouts"]));
        if (replaced.Length > 0)
            message.Append("\n\nThis replaces the saves, save states and Nuzlocke records now on this phone for: ")
                .AppendJoin(", ", replaced).Append(". Back them up first if you want to keep them.");

        bool restoring = false;
        AlertDialog dialog = ShowPaused(new AlertDialog.Builder(this).SetTitle("Restore this backup?")!.SetMessage(message.ToString())!
            .SetPositiveButton(replaced.Length > 0 ? "Replace" : "Restore", (_, _) =>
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
                        _preferences.Import(settings);
                        _bindings = _preferences.Controller;
                        _controller = new ControllerState(_bindings);
                    }
                    ShowLibrary();
                    Toast("Backup restored.");
                });
            })!
            .SetNegativeButton("Cancel", (_, _) => { })!);
        dialog.DismissEvent += (_, _) =>
        {
            if (!restoring)
                file.Dispose();
        };
    }

    // Playing

    private void Play(Game game)
    {
        CloseGame();
        Attempt(() =>
        {
            _audio = new AudioOutput { Muted = _muted };
            _session = new GameSession(game.RomPath, game.Directory, _audio, _preferences.DefaultRules);
            _game = game;
        });
        if (_session is null)
        {
            CloseGame();
            ShowLibrary();
            return;
        }

        _session.FrameReady += pixels => _gameView?.Draw(pixels);
        _session.EventLogged += entry => RunOnUiThread(() => OnRunEvent(entry));
        _session.Crashed += error => RunOnUiThread(() =>
        {
            CloseGame();
            ShowLibrary();
            ShowError($"The game stopped: {error.Message}");
        });
        ShowGame();
        _session.Start();
        _handler.PostDelayed(RefreshParty, RefreshMilliseconds);

        bool needsRules = false;
        _session.Synchronized(() => needsRules = _session.Tracker?.NeedsRules ?? false);
        if (needsRules)
            ShowRules("Choose your rules", canCancel: false);
    }

    private void CloseGame()
    {
        _handler.RemoveCallbacksAndMessages(null);
        _session?.Dispose();
        _session = null;
        _gameView?.Detach();
        _gameView = null;
        _audio?.Dispose();
        _audio = null;
        _game = null;
        _tracker = null;
        _area = null;
        _gamepad = null;
        _side = null;
        _layoutEditor = null;
        _touchKeys = GameKeys.None;
        _controller.Release();
    }

    private bool IsDs => _session?.Console == GameConsole.Ds;

    private void ShowGame()
    {
        Configuration screen = Resources!.Configuration!;
        _shape = PlayLayout.ShapeOf(screen.SmallestScreenWidthDp, screen.Orientation == global::Android.Content.Res.Orientation.Landscape);
        bool trackerWasOpen = _tracker is not null;
        _tracker = null;
        _touchKeys = GameKeys.None;
        SendKeys();

        ButtonLayout arrangement = _preferences.GetButtons(_shape, IsDs);
        var game = new GameView(this, _session!.Width, _session.Height, IsDs, arrangement,
            _shape == ScreenShape.Sideways ? global::Android.Graphics.Color.Black : Ui.Background);
        game.Touched += pen => _session.Pen = pen;
        _gamepad = new GamepadView(this, _shape, _session.Console, _session.HasShoulderButtons, arrangement,
            point => game.IsOnTouchScreen(InGame(point)));
        _gamepad.PenMoved += point => game.MovePen(point is null ? null : InGame(point));
        _gamepad.KeysChanged += keys => { _touchKeys = keys; SendKeys(); };
        _party = new PartyStrip(this, vertical: _shape == ScreenShape.Large);
        _party.Tapped += ShowPokemon;
        _party.Swapped += (first, second) => SwapParty(first, second);
        _toolbar = BuildToolbar();
        _trackerHost = new FrameLayout(this);

        bool showParty = _session.Tracker is not null && _shape != ScreenShape.Sideways;
        _side = showParty && _shape == ScreenShape.Large ? new SidePanel(this, _party, ToggleTracker) : null;
        var contents = new PlayContents(_shape, Resources.DisplayMetrics!.Density, _session.Width, _session.Height, IsDs, showParty);
        FrameLayout root = _root = new FrameLayout(this);
        root.AddView(new PlayView(this, contents, game, _gamepad, _toolbar, _side is not null ? _side : showParty ? _party : null, _trackerHost),
            new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
        root.SetFitsSystemWindows(true);
        _gameView = game;
        SetContentView(root);
        if (trackerWasOpen)
            ToggleTracker();

        // The buttons can be over the game's picture, but the two views do not start at the same place.
        global::Android.Graphics.PointF InGame(global::Android.Graphics.PointF point) => new(point.X + _gamepad!.Left, point.Y + _gamepad.Top);
    }

    private LinearLayout BuildToolbar()
    {
        var bar = new LinearLayout(this);
        bar.SetGravity(GravityFlags.CenterVertical);
        int margin = this.Dp(4);
        _speed = Ui.Button(this, _session!.Speed.Label(), ShowSpeeds);
        _speed.ContentDescription = "Change speed";
        bar.AddView(Ui.Button(this, "Tracker", ToggleTracker), Ui.Linear(Ui.Wrap, Ui.Fill, 1, margin));
        bar.AddView(_speed, Ui.Linear(Ui.Wrap, Ui.Fill, 1, margin));
        bar.AddView(Ui.Button(this, "States", ShowStates), Ui.Linear(Ui.Wrap, Ui.Fill, 1, margin));
        bar.AddView(Ui.Button(this, "Menu", ShowMenu), Ui.Linear(Ui.Wrap, Ui.Fill, 1, margin));
        return bar;
    }

    /// <summary>Lets the player pick a speed from a list by the button. The game carries on behind it.</summary>
    private void ShowSpeeds()
    {
        ReleaseButtons();
        var menu = new PopupMenu(this, _speed);
        for (int i = 0; i < GameSpeeds.All.Count; i++)
            menu.Menu!.Add(0, i, i, GameSpeeds.All[i].Label)!.SetChecked(GameSpeeds.All[i].Speed == _session!.Speed);
        menu.Menu!.SetGroupCheckable(0, true, true);
        menu.MenuItemClick += (_, e) =>
        {
            if (_session is null)
                return;
            _session.Speed = GameSpeeds.All[e.Item!.ItemId].Speed;
            ShowSpeed();
        };
        menu.Show();
    }

    private void ToggleSpeed()
    {
        _session!.ToggleSpeed();
        ShowSpeed();
    }

    private void ShowSpeed() => _speed!.Text = _session!.Speed.Label();

    private void ToggleTracker()
    {
        if (_session is null || _trackerHost is null)
            return;
        _trackerHost.RemoveAllViews();
        ReleaseButtons();
        _tracker = _tracker is null ? new TrackerPanel(this, _session, _preferences) : null;
        if (_tracker is not null)
        {
            _tracker.PokemonTapped += ShowPokemon;
            _trackerHost.AddView(_tracker, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
        }
    }

    private void OnRunEvent(RunEvent entry)
    {
        if (_session is null)
            return;
        _tracker?.Refresh();
        if (entry.Kind is not RunEventKind.Revived)
            Toast(entry.Text);
        if (entry.Kind == RunEventKind.RunStarted && _session.Tracker!.StartedWithoutRules)
            ShowRules("Choose your rules for this run", canCancel: false);
    }

    private void RefreshParty()
    {
        if (_session is not { } session)
            return;
        _party?.Show(PartyMember.ReadAll(session));
        _side?.Show(session);
        if (session.Latest?.Area != _area)
        {
            _area = session.Latest?.Area;
            _tracker?.Refresh();
        }
        _handler.PostDelayed(RefreshParty, RefreshMilliseconds);
    }

    // Party

    private bool SwapParty(PartyMember first, PartyMember second)
    {
        bool swapped = _session?.TrySwapParty(first.Key, second.Key) ?? false;
        if (!swapped)
            Toast("You can only change the order while you are free to walk around.");
        return swapped;
    }

    private void ShowParty()
    {
        GameSession session = _session!;
        var view = new PartyView(this);
        view.Tapped += ShowPokemon;
        view.Swapped += (first, second) =>
        {
            if (SwapParty(first, second))
                view.Show(PartyMember.ReadAll(session));
        };
        view.Show(PartyMember.ReadAll(session));
        ShowPaused(new AlertDialog.Builder(this).SetTitle("Party")!.SetView(view)!.SetPositiveButton("Close", (_, _) => { })!);
    }

    private void ShowBoxes(BoxScreen screen)
    {
        var view = new BoxesView(this, screen);
        view.Tapped += entry =>
        {
            IReadOnlyList<BoxScreen.Choice> choices = screen.ChoicesFor(entry);
            AlertDialog.Builder dialog = new AlertDialog.Builder(this).SetTitle(entry.Text)!
                .SetItems([.. choices.Select(c => c.Label)], (_, picked) =>
                {
                    if (screen.Do(choices[picked.Which]) is { } problem)
                        Toast(problem);
                    view.Show();
                })!
                .SetPositiveButton("Close", (_, _) => { })!;
            if (!entry.IsEgg)
                dialog.SetNegativeButton("Details", (_, _) => ShowPokemon(entry.Key));
            ShowPaused(dialog);
        };
        ShowPaused(new AlertDialog.Builder(this).SetTitle("Boxes")!.SetView(view)!.SetPositiveButton("Close", (_, _) => { })!);
    }

    private void ShowPokemon(PartyMember member)
    {
        if (member.IsEgg)
            Toast("It is still an egg.");
        else
            ShowPokemon(member.Key);
    }

    private void ShowPokemon(string key)
    {
        if (_session is not { } session)
            return;
        PokemonSheet? sheet = session.ReadSheet(key);
        TrackedPokemon? tracked = null;
        session.Synchronized(() => tracked = session.Tracker?.Run?.Find(key));
        if (sheet is null && tracked is null)
            return;

        AlertDialog.Builder dialog = new AlertDialog.Builder(this).SetPositiveButton("Close", (_, _) => { })!;
        if (sheet is null)
            dialog.SetTitle(tracked!.Nickname)!.SetMessage("Not in your party or PC, so there are no details to show.");
        else
            dialog.SetTitle(SheetReport.Title(sheet))!.SetView(new PokemonView(this, sheet))!
                .SetNegativeButton("Rename", (_, _) => ShowRename(sheet));
        if (tracked is not null)
        {
            bool dead = tracked.IsDead;
            dialog.SetNeutralButton(dead ? "Mark alive" : "Mark dead", (_, _) =>
            {
                session.Synchronized(() => session.Tracker!.SetDead(key, !dead));
                _tracker?.Refresh();
            });
        }
        ShowPaused(dialog);
    }

    private void ShowRename(PokemonSheet sheet)
    {
        GameSession session = _session!;
        var name = new EditText(this) { Text = sheet.Pokemon.Nickname, Hint = sheet.Species };
        name.SetSingleLine();
        name.SetSelectAllOnFocus(true);
        name.SetFilters([new global::Android.Text.InputFilterLengthFilter(Pokemon.NicknameLength)]);
        var content = new FrameLayout(this);
        int pad = this.Dp(20);
        content.SetPadding(pad, this.Dp(8), pad, 0);
        content.AddView(name);

        AlertDialog dialog = ShowPaused(new AlertDialog.Builder(this).SetTitle($"Rename {sheet.Pokemon.Nickname}")!
            .SetMessage($"Up to {Pokemon.NicknameLength} characters. Leave it empty to go back to {sheet.Species}.")!
            .SetView(content)!
            .SetPositiveButton("Rename", (_, _) => { })!
            .SetNegativeButton("Cancel", (_, _) => { })!);
        // Replaces the default click, which would close the dialog even when the name cannot be used.
        dialog.GetButton((int)DialogButtonType.Positive)!.Click += (_, _) =>
        {
            string wanted = name.Text!.Trim();
            if (!session.CanEncode(wanted))
            {
                name.Error = "The game can only show plain letters, numbers and simple punctuation";
                return;
            }
            if (!session.TryRename(sheet.Pokemon.Key, wanted))
                Toast("You can only rename Pokemon while you are free to walk around.");
            dialog.Dismiss();
            _tracker?.Refresh();
        };
    }

    // Save states

    private void ShowStates()
    {
        if (_session is not { } session)
            return;
        var view = new StatesView(this, session);
        AlertDialog dialog = ShowPaused(new AlertDialog.Builder(this).SetTitle("Save states")!
            .SetView(view)!.SetPositiveButton("Close", (_, _) => { })!);
        view.SaveClicked += (slot, used) =>
        {
            if (!used)
                Save(slot);
            else
                ShowPaused(new AlertDialog.Builder(this).SetMessage($"Replace the state in slot {slot}?")!
                    .SetPositiveButton("Replace", (_, _) => Save(slot))!.SetNegativeButton("Cancel", (_, _) => { })!);
        };
        view.LoadClicked += slot => Attempt(() =>
        {
            if (!session.LoadState(slot))
                throw new InvalidDataException("That save state could not be loaded. Your game has not changed.");
            dialog.Dismiss();
            _tracker?.Refresh();
        });

        void Save(int slot) => Attempt(() =>
        {
            session.SaveState(slot);
            view.Refresh();
            Toast($"Saved to slot {slot}.");
        });
    }

    // Menu

    private void ShowMenu()
    {
        if (_session is not { } session)
            return;
        var items = new List<(string Label, Action Action)>
        {
            ("Screen layout", EditLayout),
            ("Controller", ShowController),
            ("Encounter list settings", ShowSettings),
            (_muted ? "Turn sound on" : "Turn sound off", () => { _muted = !_muted; _audio!.Muted = _muted; }),
            ("Back up this game", () => CreateFile($"{_game!.Name} backup {DateTime.Now:yyyy-MM-dd}.zip", "application/zip", CreateGameBackup)),
            ("Export save", () => CreateFile($"{_game!.Name}.sav", "application/octet-stream", CreateSave)),
            ("Import save", () => PickFile(PickSave)),
            ("Restart game", ConfirmRestart),
            ("Choose another game", () => { CloseGame(); ShowLibrary(); }),
            ("Licences", ShowLicences),
        };
        if (session.Tracker is not null)
            items.Insert(0, ("Nuzlocke rules", () => ShowRules("Nuzlocke rules")));
        if (session.Latest?.Party.Count > 0)
        {
            if (new BoxScreen(session) is { IsAvailable: true } boxes)
                items.Insert(0, ("Boxes", () => ShowBoxes(boxes)));
            items.Insert(0, ("Party", ShowParty));
        }

        ShowPaused(new AlertDialog.Builder(this)
            .SetTitle(_game!.Name)!
            .SetAdapter(new MenuAdapter(this, [.. items.Select(i => i.Label)]), (_, e) => items[e.Which].Action())!);
    }

    /// <summary>Shows a dialog with the game paused until it, and any opened from it, are closed.</summary>
    private AlertDialog ShowPaused(AlertDialog.Builder builder)
    {
        GameSession? session = _session;
        session?.Pause();
        AlertDialog dialog = builder.Create()!;
        _dialogs.Add(dialog);
        dialog.DismissEvent += (_, _) =>
        {
            _dialogs.Remove(dialog);
            if (session == _session)
                ResumeIfIdle();
        };
        dialog.Show();
        return dialog;
    }

    private void ResumeIfIdle()
    {
        if (_dialogs.Count == 0 && _layoutEditor is null)
            _session?.Resume();
    }

    private void ShowSettings()
    {
        GameSession session = _session!;
        var content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        int pad = this.Dp(20);
        content.SetPadding(pad, this.Dp(8), pad, this.Dp(8));

        var choices = new RadioGroup(this);
        foreach ((EncounterList value, string label) in new[]
        {
            (EncounterList.All, "Show every area"),
            (EncounterList.Visited, "Show areas once I have visited them"),
            (EncounterList.Hidden, "Hide, and show only my own encounters"),
        })
        {
            var choice = new RadioButton(this) { Text = label, Id = (int)value + 1 };
            choice.SetTextColor(Ui.Text);
            choices.AddView(choice);
        }
        choices.Check((int)_preferences.Encounters + 1);
        content.AddView(choices);
        var special = new CheckBox(this) { Text = "Include gifts, trades and one-off battles", Checked = _preferences.ShowSpecial };
        special.SetTextColor(Ui.Text);
        content.AddView(special);
        var hideGifts = new CheckBox(this)
        {
            Text = "Hide which Pokemon gifts, eggs and trades are until I get them",
            Checked = _preferences.HideGifts,
            Enabled = special.Checked,
        };
        hideGifts.SetTextColor(Ui.Text);
        special.CheckedChange += (_, change) => hideGifts.Enabled = change.IsChecked;
        content.AddView(hideGifts);

        var scroll = new ScrollView(this);
        scroll.AddView(content);
        ShowPaused(new AlertDialog.Builder(this).SetTitle("Encounter list settings")!.SetView(scroll)!
            .SetPositiveButton("Save", (_, _) =>
            {
                _preferences.Encounters = (EncounterList)(choices.CheckedRadioButtonId - 1);
                _preferences.ShowSpecial = special.Checked;
                _preferences.HideGifts = hideGifts.Checked;
                _tracker?.Refresh();
            })!
            .SetNegativeButton("Cancel", (_, _) => { })!);
    }

    /// <summary>Shows the rules for the current run, or the next one if none has started.</summary>
    private void ShowRules(string title, bool canCancel = true)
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
        var view = new RulesView(this, rules, _preferences, unavailable ?? [], bosses);
        int pad = this.Dp(16);
        view.SetPadding(pad, this.Dp(8), pad, this.Dp(8));
        if (about is not null)
            view.AddView(Ui.Label(this, about, 14, Ui.Muted), 0);
        var scroll = new ScrollView(this);
        scroll.AddView(view);

        AlertDialog.Builder dialog = new AlertDialog.Builder(this).SetTitle(title)!.SetView(scroll)!
            .SetCancelable(canCancel)!
            .SetPositiveButton(canCancel ? "Save" : "Start", (_, _) => save(view.Rules))!;
        if (canCancel)
            dialog.SetNegativeButton("Cancel", (_, _) => { });
        ShowPaused(dialog);
    }

    private void ConfirmRestart() => ShowPaused(new AlertDialog.Builder(this)
        .SetMessage("Restart the game? Anything since your last in-game save is lost. Your Nuzlocke record is kept.")!
        .SetPositiveButton("Restart", (_, _) => _session?.Reset())!
        .SetNegativeButton("Cancel", (_, _) => { })!);

    private void ShowLicences()
    {
        using var reader = new StreamReader(Assets!.Open("THIRD_PARTY_NOTICES.md"));
        ShowPaused(new AlertDialog.Builder(this).SetMessage(reader.ReadToEnd())!.SetPositiveButton("Close", (_, _) => { })!);
    }

    private void Attempt(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            ShowError(error.Message);
        }
    }

    private void ShowError(string message) =>
        new AlertDialog.Builder(this).SetMessage(message)!.SetPositiveButton("OK", (_, _) => { })!.Show();

    private void Toast(string text) => global::Android.Widget.Toast.MakeText(this, text, ToastLength.Short)!.Show();
}
