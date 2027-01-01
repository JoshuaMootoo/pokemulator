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
using Pokemulator.Core.Look;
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
    private StatusBar? _status;
    private Sprites? _sprites;
    private ScreenShape _shape;
    private TrackerPanel? _tracker;
    private ViewGroup? _trackerHost;
    private Preferences _preferences = null!;
    private bool _muted;
    private readonly List<MenuDialog> _dialogs = [];
    private bool _working;
    private bool _isInFront;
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
        ShowNewsOnce();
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
        foreach (MenuDialog dialog in _dialogs.ToArray())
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
        _isInFront = false;
        _session?.Pause();
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _isInFront = true;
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
                case InputAction.SwapScreens: SwapScreens(); break;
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
        ShowPaused(new MenuDialog(this, "Controller").Content(view)
            .Main("Save", () =>
            {
                _preferences.Controller = _bindings = view.Bindings;
                _preferences.HideButtonsForController = view.HideButtons;
                _controller = new ControllerState(_bindings);
            })
            .OrCancel());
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
        IReadOnlyList<Game> games = _library.Games;
        Game? last = games.MaxBy(g => g.LastPlayed);
        WearLook(last);
        var view = new LibraryView(this, games, _library.Waiting, last, _preferences.Order);
        view.Picked += Play;
        view.RulesClicked += game =>
        {
            if (game is null)
                ShowDefaultRules();
            else
                ShowRulesFor(game);
        };
        view.LookClicked += ShowLook;
        view.AddClicked += () => PickFile(PickRom);
        view.SortClicked += ChooseOrder;
        view.BackupsClicked += ShowBackups;
        view.NewsClicked += () => ShowNews(WhatsNew.All);
        SetScreen(view, Ui.Bar);
    }

    /// <param name="behind">Shows around the phone's own bars.</param>
    private FrameLayout SetScreen(View view, global::Android.Graphics.Color behind)
    {
        var root = new FrameLayout(this);
        root.SetBackgroundColor(behind);
        root.SetFitsSystemWindows(true);
        root.AddView(view, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
        SetContentView(root);
#pragma warning disable CA1422 // From Android 15 the screen always goes on behind the phone's bars, and this does nothing.
        Window!.SetStatusBarColor(behind);
        Window.SetNavigationBarColor(behind);
#pragma warning restore CA1422
        return root;
    }

    /// <summary>Tells the player what an update brought, the first time it opens.</summary>
    private void ShowNewsOnce()
    {
        IReadOnlyList<WhatsNew> news = WhatsNew.Since(_preferences.SeenVersion, isNewPlayer: _library.Games.Count == 0);
        _preferences.SeenVersion = WhatsNew.ThisVersion;
        if (news.Count > 0)
            ShowNews(news);
    }

    private void ShowNews(IReadOnlyList<WhatsNew> versions)
    {
        LinearLayout content = Ui.Column(this);
        foreach (WhatsNew version in versions)
        {
            content.AddView(Ui.Heading(this, version.Version), Ui.Below(this.Dp(content.ChildCount == 0 ? 0 : 18)));
            content.AddView(Ui.Label(this, version.Text, 15), Ui.Below(this.Dp(6)));
        }
        ShowPaused(new MenuDialog(this, "What's new").Content(Ui.Scrolling(content)).Main("Close"));
    }

    private void ShowBackups()
    {
        var items = new List<(string Label, Action Action)> { ("Restore a backup", () => PickFile(PickBackup)) };
        if (_library.Games.Count + _library.Waiting.Count > 0)
            items.Insert(0, ("Back up everything", () => CreateFile($"Pokemulator backup {DateTime.Now:yyyy-MM-dd}.zip", "application/zip", CreateFullBackup)));
        ShowPaused(new MenuDialog(this, "Backups").Items(items.Select(i => i.Label), picked => items[picked].Action()).Other("Close"));
    }

    private void ChooseOrder() => ShowPaused(new MenuDialog(this, "Sort games by")
        .Items(GameOrders.All.Select(o => o.Label), picked =>
        {
            _preferences.Order = GameOrders.All[picked].Order;
            ShowLibrary();
        }, GameOrders.All.ToList().FindIndex(o => o.Order == _preferences.Order))
        .OrCancel());

    // Look

    /// <param name="game">The one being played, or the last one that was.</param>
    private void WearLook(Game? game) => Ui.Wear(this, _preferences.Look.For(game, (Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes));

    private void ShowLook()
    {
        LookChoice look = _preferences.Look;
        LinearLayout content = Ui.Column(this);
        MenuDialog? dialog = null;
        AddChoice("Theme", [.. LookChoice.Themes.Select(t => t.Label)], LookChoice.Themes.ToList().FindIndex(t => t.Theme == look.Theme),
            i => look with { Theme = LookChoice.Themes[i].Theme }, i => LookChoice.Themes[i].Theme is { } theme ? new ThemeDrawable(this, theme) : null);
        AddChoice("Brightness", [.. LookChoice.Brightnesses.Select(b => b.Label)], LookChoice.Brightnesses.ToList().FindIndex(b => b.Brightness == look.Brightness),
            i => look with { Brightness = LookChoice.Brightnesses[i].Brightness });
        AddChoice("Menu style", [.. LookChoice.Styles.Select(s => s.Label)], LookChoice.Styles.ToList().FindIndex(s => s.Style == look.Style),
            i => look with { Style = LookChoice.Styles[i].Style });
        dialog = new MenuDialog(this, "Look").Content(Ui.Scrolling(content)).Main("Done");
        ShowPaused(dialog);

        void AddChoice(string name, string[] labels, int chosen, Func<int, LookChoice> with, Func<int, global::Android.Graphics.Drawables.Drawable?>? pictureOf = null)
        {
            content.AddView(Ui.Label(this, name, 14, Ui.Muted), Ui.Below(content.ChildCount == 0 ? 0 : this.Dp(12)));
            content.AddView(new DropDown(this, name, labels, picked =>
            {
                _preferences.Look = with(picked);
                if (_session is null)
                    ShowLibrary();
                else
                    ShowGame();
                ShowLook(); // Again, in the new colours.
                dialog!.Dismiss(); // After, so that the game stays paused.
            }, pictureOf) { Chosen = chosen }, Ui.Below(this.Dp(4), this.Dp(46)));
        }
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
        MenuDialog wait = new MenuDialog(this).Message(message).Required();
        wait.Show();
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
        MenuDialog dialog = ShowPaused(new MenuDialog(this, "Restore this backup?").Message(message.ToString())
            .Main(replaced.Length > 0 ? "Replace" : "Restore", () =>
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
            })
            .OrCancel());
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
        bool isOver = false;
        Attempt(() =>
        {
            isOver = game.OpenRuns(_preferences.DefaultRules).Latest is { HasFailed: true };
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
        _sprites = new Sprites(this, game.RomPath, () =>
        {
            _party?.Invalidate();
            _tracker?.Refresh();
        });
        ShowGame();
        _session.Start();
        _handler.PostDelayed(RefreshParty, RefreshMilliseconds);

        bool needsRules = false;
        _session.Synchronized(() => needsRules = _session.Tracker?.NeedsRules ?? false);
        if (needsRules)
            ShowRules("Choose your rules", canCancel: false);
        if (isOver)
            ShowRunOver(); // The app closed before the player answered.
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
        _status = null;
        _sprites?.Dispose();
        _sprites = null;
        _layoutEditor = null;
        _touchKeys = GameKeys.None;
        _controller.Release();
    }

    private bool IsDs => _session?.Console == GameConsole.Ds;

    private void ShowGame()
    {
        WearLook(_game);
        Configuration screen = Resources!.Configuration!;
        _shape = PlayLayout.ShapeOf(screen.SmallestScreenWidthDp, screen.Orientation == global::Android.Content.Res.Orientation.Landscape);
        bool trackerWasOpen = _tracker is not null;
        _tracker = null;
        _touchKeys = GameKeys.None;
        SendKeys();

        ButtonLayout arrangement = _preferences.GetButtons(_shape, IsDs);
        bool isSideways = _shape == ScreenShape.Sideways;
        var game = new GameView(this, _session!.Width, _session.Height, IsDs, _preferences.OneLargeScreen, arrangement,
            isSideways ? new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.Black } : PageDrawable.PaintFor(this))
        {
            IsSwapped = _gameView?.IsSwapped ?? false,
        };
        game.Touched += pen => _session.Pen = pen;
        game.Tapped += _session.Tap;
        _gamepad = new GamepadView(this, _shape, _session.Console, _session.HasShoulderButtons, arrangement,
            point => game.IsOnTouchScreen(InGame(point)), point => game.IsOnSwap(InGame(point)));
        _gamepad.SwapTapped += SwapScreens;
        _gamepad.Tapped += point => game.Tap(InGame(point));
        _gamepad.PenMoved += point => game.MovePen(point is null ? null : InGame(point));
        _gamepad.KeysChanged += keys => { _touchKeys = keys; SendKeys(); };
        _party = new PartyStrip(this, isColumn: _shape == ScreenShape.Large, member => _sprites!.Icon(member.Sprite));
        _party.Tapped += member => ShowPokemon(member);
        _party.EmptyTapped += () => ShowBoxPicker();
        _party.Swapped += (first, second) => SwapParty(first, second);
        _toolbar = BuildToolbar();
        _trackerHost = new FrameLayout(this);

        bool showParty = _session.Tracker is not null && _shape != ScreenShape.Sideways;
        _side = showParty && _shape == ScreenShape.Large ? new SidePanel(this, _party, ToggleTracker) : null;
        _status = showParty && _side is null ? new StatusBar(this) : null;
        var contents = new PlayContents(_shape, Resources.DisplayMetrics!.Density, _session.Width, _session.Height, IsDs, showParty, _preferences.OneLargeScreen);
        _gameView = game;
        _root = SetScreen(new PlayView(this, contents, game, _gamepad, _toolbar, _side is not null ? _side : showParty ? _party : null, _trackerHost, _status),
            isSideways ? global::Android.Graphics.Color.Black : Ui.Bar);
        if (trackerWasOpen)
            ToggleTracker();

        // The buttons can be over the game's picture, but the two views do not start at the same place.
        global::Android.Graphics.PointF InGame(global::Android.Graphics.PointF point) => new(point.X + _gamepad!.Left, point.Y + _gamepad.Top);
    }

    private void SwapScreens()
    {
        if (IsDs && _preferences.OneLargeScreen && _gameView is { } view)
            view.IsSwapped = !view.IsSwapped;
    }

    private LinearLayout BuildToolbar()
    {
        LinearLayout bar = Ui.Row(this);
        bool overGame = _shape == ScreenShape.Sideways;
        if (!overGame)
            bar.SetBackgroundColor(Ui.Bar);
        _speed = Add(_session!.Speed.Label(), ShowSpeeds);
        _speed.ContentDescription = "Change speed";
        bar.RemoveView(_speed);
        Add("Tracker", ToggleTracker);
        bar.AddView(_speed);
        Add("States", ShowStates);
        Add("Menu", ShowMenu);
        return bar;

        Button Add(string text, Action clicked)
        {
            Button button = Ui.Button(this, text, clicked, overGame ? ButtonKind.Slot : ButtonKind.Bar);
            bar.AddView(button, Ui.Linear(overGame ? Ui.Wrap : 0, Ui.Fill, overGame ? 0 : 1, overGame ? this.Dp(4) : 0));
            return button;
        }
    }

    /// <summary>Lets the player pick a speed. The game carries on behind the list.</summary>
    private void ShowSpeeds()
    {
        ReleaseButtons();
        new MenuDialog(this, "Speed").Items(GameSpeeds.All.Select(s => s.Label), picked =>
        {
            if (_session is null)
                return;
            _session.Speed = GameSpeeds.All[picked].Speed;
            ShowSpeed();
        }, GameSpeeds.All.ToList().FindIndex(s => s.Speed == _session!.Speed)).Show();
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
        _tracker = _tracker is null ? new TrackerPanel(this, _session, _preferences, _sprites!, IsTrackerPopUp ? ToggleTracker : null) : null;
        if (_tracker is not null)
        {
            _tracker.PokemonTapped += ShowPokemon;
            if (IsTrackerPopUp)
                AddPopUp(_trackerHost, _tracker);
            else
                _trackerHost.AddView(_tracker, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
        }
        if (_tracker is not null && IsTrackerPopUp)
            _session.Pause();
        else
            ResumeIfIdle();
    }

    /// <summary>On a large screen the tracker opens over the game and pauses it, as the menus do.</summary>
    private bool IsTrackerPopUp => _shape == ScreenShape.Large;

    /// <summary>Puts the tracker in the middle, with the rest of the screen darker. Touching there closes it.</summary>
    private void AddPopUp(ViewGroup host, TrackerPanel tracker)
    {
        var shade = new FrameLayout(this) { ContentDescription = "Close the tracker" };
        shade.SetBackgroundColor(new global::Android.Graphics.Color(0, 0, 0, 153)); // As dark as Android makes it behind a dialog.
        shade.Click += (_, _) => ToggleTracker();
        int margin = this.Dp(12), width = Math.Min(Resources!.DisplayMetrics!.WidthPixels - margin * 2, this.Dp(520));
        var layout = new FrameLayout.LayoutParams(width, Ui.Fill, GravityFlags.Center) { TopMargin = margin, BottomMargin = margin };
        shade.AddView(tracker, layout);
        host.AddView(shade, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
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
        if (entry.Kind == RunEventKind.RunFailed)
            ShowRunOver();
    }

    // Runs

    private void ShowRunOver()
    {
        GameSession session = _session!;
        session.Pause(); // So that the record on disk is up to date.
        ShowPaused(new MenuDialog(this, "You whited out").Message(RunLog.DescribeEnd(_game!.Runs))
            .Main("Start a new run", StartNextRun)
            .Other("Keep playing", () =>
            {
                session.Synchronized(() => session.Tracker!.KeepPlaying());
                _tracker?.Refresh();
            })
            .Required());
    }

    private void StartNextRun() => ChangeRun("Backing up this run...", runs => runs.StartNext() is { } kept
        ? $"Run {kept} is backed up in the run log." : "The game has started again.");

    /// <param name="change">Returns what to tell the player.</param>
    private void ChangeRun(string message, Func<RunHistory, string> change)
    {
        Game game = _game!;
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
        LinearLayout list = Ui.Column(this);
        MenuDialog? dialog = null;
        list.AddView(Ui.Label(this, log.Summary, 15));
        foreach (RunLogRow row in log.Rows)
        {
            LinearLayout entry = Ui.Column(this);
            entry.AddView(Ui.Label(this, row.Title, 16, row.IsBest ? Ui.Good : Ui.Text));
            entry.AddView(Ui.Label(this, row.Detail, 14, Ui.Muted));
            if (row.CanReturn)
                entry.AddView(Ui.Button(this, $"Go back to run {row.Number}", () => ConfirmReturn(row.Number, () => dialog!.Dismiss())), Ui.Below(this.Dp(6), this.Dp(42)));
            list.AddView(entry, Ui.Below(this.Dp(16)));
        }
        dialog = new MenuDialog(this, "Run log").Content(Ui.Scrolling(list)).Other("Close").Other("New run", () => ShowPaused(new MenuDialog(this, "Start a new run?")
            .Message(RunLog.AboutStarting).Main("Start", StartNextRun).OrCancel()));
        ShowPaused(dialog);
    });

    private void ConfirmReturn(int number, Action close) => ShowPaused(new MenuDialog(this, $"Go back to run {number}?").Message(RunLog.AboutReturning)
        .Main("Go back", () =>
        {
            close();
            ChangeRun($"Going back to run {number}...", runs =>
            {
                runs.GoBackTo(number);
                return $"This is run {number}.";
            });
        }).OrCancel());

    private void RefreshParty()
    {
        if (_session is not { } session)
            return;
        _party?.Show(PartyMember.ReadAll(session));
        _side?.Show(session);
        _status?.Show(session);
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
        var view = new PartyView(this, _sprites!);
        view.Tapped += member => ShowPokemon(member, Refresh);
        view.EmptyTapped += () => ShowBoxPicker(Refresh);
        view.Swapped += (first, second) =>
        {
            if (SwapParty(first, second))
                Refresh();
        };
        Refresh();
        ShowPaused(new MenuDialog(this, "Party").Content(view).Other("Close"));

        void Refresh() => view.Show(PartyMember.ReadAll(session));
    }

    /// <summary>Lets the player pick a Pokemon from the PC to join the party.</summary>
    /// <param name="moved">Called after one has.</param>
    private void ShowBoxPicker(Action? moved = null)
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
        var view = new BoxesView(this, screen, _sprites!, showsParty: false);
        MenuDialog dialog = new MenuDialog(this, "Move to your party").Content(view).Other("Close");
        view.Tapped += entry =>
        {
            if (!Move(screen, BoxScreen.ChoiceToParty(entry), moved))
                view.Show();
            else
                dialog.Dismiss();
        };
        ShowPaused(dialog);
    }

    private bool Move(BoxScreen screen, BoxScreen.Choice choice, Action? moved)
    {
        if (screen.Do(choice) is { } problem)
        {
            Toast(problem);
            return false;
        }
        moved?.Invoke();
        _tracker?.Refresh();
        return true;
    }

    private void ShowBoxes(BoxScreen screen)
    {
        var view = new BoxesView(this, screen, _sprites!);
        view.Tapped += entry =>
        {
            IReadOnlyList<BoxScreen.Choice> choices = screen.ChoicesFor(entry);
            MenuDialog dialog = new MenuDialog(this, entry.Text)
                .Items(choices.Select(c => c.Label), picked =>
                {
                    if (screen.Do(choices[picked]) is { } problem)
                        Toast(problem);
                    view.Show();
                })
                .Other("Close");
            if (!entry.IsEgg)
                dialog.Other("Details", () => ShowPokemon(entry.Key, () => { screen.Refresh(); view.Show(); }));
            ShowPaused(dialog);
        };
        ShowPaused(new MenuDialog(this, "Boxes").Content(view).Other("Close"));
    }

    /// <param name="moved">Called after it has gone to a box from here.</param>
    private void ShowPokemon(PartyMember member, Action? moved = null)
    {
        if (member.IsEgg)
            ShowPaused(AddMoveToBox(new MenuDialog(this, member.Name).Message("It is still an egg."), member.Key, moved).Other("Close"));
        else
            ShowPokemon(member.Key, moved);
    }

    /// <summary>Adds a button to move a Pokemon to the PC, if it is in the party and there is room.</summary>
    private MenuDialog AddMoveToBox(MenuDialog dialog, string key, Action? moved)
    {
        var screen = new BoxScreen(_session!);
        if (screen.ChoiceToBox(key) is { } choice)
            dialog.Wide(choice.Label, () =>
            {
                if (Move(screen, choice, moved))
                    dialog.Dismiss();
            });
        return dialog;
    }

    private void ShowPokemon(string key) => ShowPokemon(key, moved: null);

    private void ShowPokemon(string key, Action? moved)
    {
        if (_session is not { } session)
            return;
        PokemonSheet? sheet = session.ReadSheet(key);
        TrackedPokemon? tracked = null;
        session.Synchronized(() => tracked = session.Tracker?.Run?.Find(key));
        if (sheet is null && tracked is null)
            return;

        MenuDialog dialog = sheet is null
            ? new MenuDialog(this, tracked!.Nickname).Message("Not in your party or PC, so there are no details to show.")
            : new MenuDialog(this, SheetReport.Title(sheet)).Content(new PokemonView(this, sheet, _sprites!.Front(sheet.Pokemon.Sprite)));
        AddMoveToBox(dialog, key, moved).Other("Close");
        if (sheet is not null)
            dialog.Other("Rename", () => ShowRename(sheet));
        if (tracked is not null)
        {
            bool dead = tracked.IsDead;
            dialog.Other(dead ? "Mark alive" : "Mark dead", () =>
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
        EditText name = Ui.Field(this, sheet.Pokemon.Nickname, sheet.Species);
        name.SetSingleLine();
        name.SetSelectAllOnFocus(true);
        name.SetFilters([new global::Android.Text.InputFilterLengthFilter(Pokemon.NicknameLength)]);

        MenuDialog dialog = new MenuDialog(this, $"Rename {sheet.Pokemon.Nickname}")
            .Message($"Up to {Pokemon.NicknameLength} characters. Leave it empty to go back to {sheet.Species}.")
            .Content(name).Main("Rename").OrCancel();
        // Stays open when the name cannot be used.
        dialog.MainClicked = () =>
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
        ShowPaused(dialog);
    }

    // Save states

    private void ShowStates()
    {
        if (_session is not { } session)
            return;
        var view = new StatesView(this, session);
        MenuDialog dialog = ShowPaused(new MenuDialog(this, "Save states").Content(view).Other("Close"));
        view.SaveClicked += (slot, used) =>
        {
            if (!used)
                Save(slot);
            else
                ShowPaused(new MenuDialog(this).Message($"Replace the state in slot {slot}?").Main("Replace", () => Save(slot)).OrCancel());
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
            ("Look", ShowLook),
            ("Screen layout", EditLayout),
            ("Controller", ShowController),
            ("Encounter list settings", ShowSettings),
            (_muted ? "Turn sound on" : "Turn sound off", () => { _muted = !_muted; _audio!.Muted = _muted; }),
            ("Back up this game", () => CreateFile($"{_game!.Name} backup {DateTime.Now:yyyy-MM-dd}.zip", "application/zip", CreateGameBackup)),
            ("Export save", () => CreateFile($"{_game!.Name}.sav", "application/octet-stream", CreateSave)),
            ("Import save", () => PickFile(PickSave)),
            ("Restart game", ConfirmRestart),
            ("Choose another game", () => { CloseGame(); ShowLibrary(); }),
            ("What's new", () => ShowNews(WhatsNew.All)),
            ("Licences", ShowLicences),
        };
        if (session.Tracker is not null)
        {
            items.Insert(0, ("Run log", ShowRunLog));
            items.Insert(0, ("Nuzlocke rules", () => ShowRules("Nuzlocke rules")));
        }
        if (IsDs)
            items.Insert(items.FindIndex(i => i.Label == "Screen layout"), (_preferences.OneLargeScreen ? "Show both DS screens large" : "Show one large DS screen", () =>
            {
                _preferences.OneLargeScreen = !_preferences.OneLargeScreen;
                ShowGame();
            }));
        if (session.Latest?.Party.Count > 0)
        {
            if (new BoxScreen(session) is { IsAvailable: true } boxes)
                items.Insert(0, ("Boxes", () => ShowBoxes(boxes)));
            items.Insert(0, ("Party", ShowParty));
        }

        ShowPaused(new MenuDialog(this, _game!.Name).Items(items.Select(i => i.Label), picked => items[picked].Action()));
    }

    /// <summary>Shows a dialog with the game paused until it, and any opened from it, are closed.</summary>
    private MenuDialog ShowPaused(MenuDialog dialog)
    {
        GameSession? session = _session;
        session?.Pause();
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
        // The phone can be folded while another app is in front.
        if (_isInFront && _dialogs.Count == 0 && _layoutEditor is null && !(_tracker is not null && IsTrackerPopUp))
            _session?.Resume();
    }

    private void ShowSettings()
    {
        GameSession session = _session!;
        LinearLayout content = Ui.Column(this);
        var choices = new RadioGroup(this);
        foreach ((EncounterList value, string label) in new[]
        {
            (EncounterList.All, "Show every area"),
            (EncounterList.Visited, "Show areas once I have visited them"),
            (EncounterList.Hidden, "Hide, and show only my own encounters"),
        })
        {
            choices.AddView(Ui.Tinted(new RadioButton(this) { Text = label, Id = (int)value + 1 }));
        }
        choices.Check((int)_preferences.Encounters + 1);
        content.AddView(choices);
        CheckBox special = Ui.Check(this, "Include gifts, trades and one-off battles", _preferences.ShowSpecial);
        content.AddView(special);
        CheckBox hideGifts = Ui.Check(this, "Hide which Pokemon gifts, eggs and trades are until I get them", _preferences.HideGifts);
        hideGifts.Enabled = special.Checked;
        special.CheckedChange += (_, change) => hideGifts.Enabled = change.IsChecked;
        content.AddView(hideGifts);

        ShowPaused(new MenuDialog(this, "Encounter list settings").Content(Ui.Scrolling(content))
            .Main("Save", () =>
            {
                _preferences.Encounters = (EncounterList)(choices.CheckedRadioButtonId - 1);
                _preferences.ShowSpecial = special.Checked;
                _preferences.HideGifts = hideGifts.Checked;
                _tracker?.Refresh();
            })
            .OrCancel());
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
        if (about is not null)
            view.AddView(Ui.Label(this, about, 14, Ui.Muted), 0);
        MenuDialog dialog = new MenuDialog(this, title).Content(Ui.Scrolling(view)).Main(canCancel ? "Save" : "Start", () => save(view.Rules));
        ShowPaused(canCancel ? dialog.OrCancel() : dialog.Required());
    }

    private void ConfirmRestart() => ShowPaused(new MenuDialog(this)
        .Message("Restart the game? Anything since your last in-game save is lost. Your Nuzlocke record is kept.")
        .Main("Restart", () => _session?.Reset()).OrCancel());

    private void ShowLicences()
    {
        using var reader = new StreamReader(Assets!.Open("THIRD_PARTY_NOTICES.md"));
        ShowPaused(new MenuDialog(this, "Licences").Message(reader.ReadToEnd()).Other("Close"));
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

    private void ShowError(string message) => new MenuDialog(this).Message(message).Main("OK").Show();

    private void Toast(string text) => global::Android.Widget.Toast.MakeText(this, text, ToastLength.Short)!.Show();
}
