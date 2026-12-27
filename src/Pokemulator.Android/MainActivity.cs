using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Tracking;
using Orientation = Android.Widget.Orientation;
using Uri = Android.Net.Uri;

namespace Pokemulator.Android;

[Activity(MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode)]
public sealed class MainActivity : Activity
{
    private const int PickRom = 1, PickSave = 2, CreateSave = 3;
    private const int RefreshMilliseconds = 250;

    private static readonly Dictionary<Keycode, GbaKeys> KeyMap = new()
    {
        [Keycode.DpadUp] = GbaKeys.Up, [Keycode.DpadDown] = GbaKeys.Down,
        [Keycode.DpadLeft] = GbaKeys.Left, [Keycode.DpadRight] = GbaKeys.Right,
        [Keycode.ButtonA] = GbaKeys.A, [Keycode.ButtonB] = GbaKeys.B,
        [Keycode.ButtonL1] = GbaKeys.L, [Keycode.ButtonR1] = GbaKeys.R,
        [Keycode.ButtonStart] = GbaKeys.Start, [Keycode.ButtonSelect] = GbaKeys.Select,
        [Keycode.X] = GbaKeys.A, [Keycode.Z] = GbaKeys.B, [Keycode.A] = GbaKeys.L, [Keycode.S] = GbaKeys.R,
        [Keycode.Enter] = GbaKeys.Start, [Keycode.Del] = GbaKeys.Select,
    };

    private readonly Handler _handler = new(Looper.MainLooper!);
    private GameLibrary _library = null!;
    private Game? _game;
    private GameSession? _session;
    private AudioOutput? _audio;
    private GameView? _gameView;
    private GamepadView? _gamepad;
    private PartyStrip? _party;
    private TrackerPanel? _tracker;
    private ViewGroup? _trackerHost;
    private bool _muted, _menuOpen;
    private GbaKeys _touchKeys, _controllerKeys;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _library = new GameLibrary(this);
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);

        // Reopen the game Android closed, but only then. Choosing the app fresh starts at the library.
        string? open = savedInstanceState?.GetString("game");
        if (_library.Games.FirstOrDefault(g => g.Directory == open) is { } game)
            Play(game);
        else
            ShowLibrary();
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
        if (!_menuOpen)
            _session?.Resume();
    }

    protected override void OnDestroy()
    {
        CloseGame();
        base.OnDestroy();
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        if (_session is not null)
            ShowGame();
    }

#pragma warning disable CA1422 // The replacement needs Android 13, and this still works on every version.
    public override void OnBackPressed()
    {
        if (_tracker is not null)
            ToggleTracker();
        else if (_session is not null)
            ShowMenu();
        else
            base.OnBackPressed();
    }
#pragma warning restore CA1422

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (_session is null || _tracker is not null || e is null || !KeyMap.TryGetValue(e.KeyCode, out GbaKeys key))
            return base.DispatchKeyEvent(e);
        _controllerKeys = e.Action == KeyEventActions.Down ? _controllerKeys | key : _controllerKeys & ~key;
        SendKeys();
        return true;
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
                    _library.ImportSave(game, uri);
                    Toast("Save imported. The old one was kept as a backup.");
                });
                Play(game);
                break;
            case CreateSave when _game is { } game:
                Attempt(() =>
                {
                    _library.ExportSave(game, uri);
                    Toast("Save exported.");
                });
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
        list.AddView(Ui.Label(this, "Pokemulator", 26, bold: true));

        IReadOnlyList<Game> games = _library.Games;
        list.AddView(Ui.Label(this, games.Count == 0
                ? "Add your own copy of Pokemon Emerald (USA) to start. Randomised copies work too."
                : "Choose a game", 15, Ui.Muted), Ui.Linear(Ui.Fill, Ui.Wrap, 0, this.Dp(4)));
        foreach (Game game in games)
            list.AddView(Ui.Button(this, game.Name, () => Play(game)), Ui.Linear(Ui.Fill, this.Dp(56), 0, this.Dp(4)));

        Button add = Ui.Button(this, "Add a game", () => PickFile(PickRom));
        add.SetTextColor(Ui.Good);
        list.AddView(add, Ui.Linear(Ui.Fill, this.Dp(56), 0, this.Dp(4)));

        var scroll = new ScrollView(this);
        scroll.AddView(list);
        SetContentView(scroll);
    }

    private void PickFile(int request)
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*"); // Android has no file type for .gba or .sav.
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

    private void ImportRom(Uri uri)
    {
        AlertDialog wait = new AlertDialog.Builder(this).SetMessage("Adding game...")!.SetCancelable(false)!.Show()!;
        Task.Run(() => _library.Import(uri)).ContinueWith(task => RunOnUiThread(() =>
        {
            if (IsDestroyed)
                return;
            wait.Dismiss();
            if (task.Exception is { } error)
                ShowError(error.InnerException!.Message);
            else
                Play(task.Result);
        }));
    }

    // Playing

    private void Play(Game game)
    {
        CloseGame();
        Attempt(() =>
        {
            _audio = new AudioOutput { Muted = _muted };
            _session = new GameSession(game.RomPath, game.Directory, _audio);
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
        _touchKeys = _controllerKeys = GbaKeys.None;
    }

    private void ShowGame()
    {
        bool landscape = Resources!.Configuration!.Orientation == global::Android.Content.Res.Orientation.Landscape;
        bool trackerWasOpen = _tracker is not null;
        _tracker = null;
        _touchKeys = GbaKeys.None;
        SendKeys();

        var game = new GameView(this);
        _gamepad = new GamepadView(this, landscape);
        _gamepad.KeysChanged += keys => { _touchKeys = keys; SendKeys(); };
        _party = new PartyStrip(this);
        LinearLayout bar = BuildToolbar();

        var root = new FrameLayout(this);
        if (landscape)
        {
            root.AddView(game, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
            root.AddView(_gamepad, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
            root.AddView(bar, new FrameLayout.LayoutParams(Ui.Wrap, this.Dp(48), GravityFlags.Top | GravityFlags.End));
            _trackerHost = new FrameLayout(this);
            root.AddView(_trackerHost, new FrameLayout.LayoutParams(Resources.DisplayMetrics!.WidthPixels / 2, Ui.Fill, GravityFlags.Start));
        }
        else
        {
            var column = new LinearLayout(this) { Orientation = Orientation.Vertical };
            column.AddView(bar, Ui.Linear(Ui.Fill, this.Dp(48)));
            column.AddView(game, Ui.Linear(Ui.Fill, Ui.Wrap));
            var lower = new FrameLayout(this);
            var controls = new LinearLayout(this) { Orientation = Orientation.Vertical };
            controls.AddView(_party, Ui.Linear(Ui.Fill, this.Dp(60)));
            controls.AddView(_gamepad, Ui.Linear(Ui.Fill, 0, 1));
            lower.AddView(controls, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
            _trackerHost = new FrameLayout(this);
            lower.AddView(_trackerHost, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
            column.AddView(lower, Ui.Linear(Ui.Fill, 0, 1));
            root.AddView(column, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
        }
        root.SetFitsSystemWindows(true);
        _gameView = game;
        SetContentView(root);
        if (trackerWasOpen)
            ToggleTracker();
    }

    private LinearLayout BuildToolbar()
    {
        var bar = new LinearLayout(this);
        bar.SetGravity(GravityFlags.CenterVertical);
        int margin = this.Dp(4);
        Button speed = null!;
        speed = Ui.Button(this, SpeedLabel(), () =>
        {
            _session!.FastForward = !_session.FastForward;
            speed.Text = SpeedLabel();
        });
        bar.AddView(Ui.Button(this, "Tracker", ToggleTracker), Ui.Linear(Ui.Wrap, Ui.Fill, 1, margin));
        bar.AddView(speed, Ui.Linear(Ui.Wrap, Ui.Fill, 1, margin));
        bar.AddView(Ui.Button(this, "Menu", ShowMenu), Ui.Linear(Ui.Wrap, Ui.Fill, 1, margin));
        return bar;

        string SpeedLabel() => _session!.FastForward ? "Speed 4x" : "Speed 1x";
    }

    private void SendKeys()
    {
        if (_session is not null)
            _session.Keys = _touchKeys | _controllerKeys;
    }

    private void ToggleTracker()
    {
        if (_session is null || _trackerHost is null)
            return;
        _trackerHost.RemoveAllViews();
        _gamepad?.Release();
        _controllerKeys = GbaKeys.None;
        SendKeys();
        _tracker = _tracker is null ? new TrackerPanel(this, _session) : null;
        if (_tracker is not null)
            _trackerHost.AddView(_tracker, new FrameLayout.LayoutParams(Ui.Fill, Ui.Fill));
    }

    private void OnRunEvent(RunEvent entry)
    {
        if (_session is null)
            return;
        _tracker?.Refresh();
        if (entry.Kind is not RunEventKind.Revived)
            Toast(entry.Text);
    }

    private void RefreshParty()
    {
        if (_session is not { } session)
            return;
        List<PartyMember> party = [];
        session.Synchronized(() =>
        {
            foreach (Core.Emerald.Gen3Pokemon pokemon in session.Latest?.Party ?? [])
            {
                bool dead = session.Tracker?.Run?.Find(pokemon.Key)?.IsDead ?? false;
                party.Add(new PartyMember(pokemon.IsEgg ? "Egg" : pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp, dead));
            }
        });
        _party?.Show(party);
        _handler.PostDelayed(RefreshParty, RefreshMilliseconds);
    }

    // Menu

    private void ShowMenu()
    {
        if (_session is not { } session)
            return;
        session.Pause();
        _menuOpen = true;

        var items = new List<(string Label, Action Action)>
        {
            (_muted ? "Turn sound on" : "Turn sound off", () => { _muted = !_muted; _audio!.Muted = _muted; }),
            ("Export save", ExportSave),
            ("Import save", () => PickFile(PickSave)),
            ("Restart game", ConfirmRestart),
            ("Choose another game", () => { CloseGame(); ShowLibrary(); }),
            ("Licences", ShowLicences),
        };
        if (session.Tracker?.Run is not null)
            items.Insert(0, ("Nuzlocke rules", ShowRules));

        AlertDialog dialog = new AlertDialog.Builder(this)
            .SetTitle(_game!.Name)!
            .SetItems([.. items.Select(i => i.Label)], (_, e) => items[e.Which].Action())!
            .Create()!;
        dialog.DismissEvent += (_, _) =>
        {
            _menuOpen = false;
            session.Resume();
        };
        dialog.Show();
    }

    private void ShowRules()
    {
        GameSession session = _session!;
        NuzlockeRules rules = session.Tracker!.Run!.Rules;
        bool[] values = [rules.DupesClause, rules.ShinyClause];
        new AlertDialog.Builder(this)
            .SetTitle("Nuzlocke rules")!
            .SetMultiChoiceItems(["Duplicates do not use up an area", "Shinies can always be caught"], values,
                (_, e) => values[e.Which] = e.IsChecked)!
            .SetPositiveButton("Save", (_, _) => session.Synchronized(() => session.Tracker!.SetRules(values[0], values[1])))!
            .SetNegativeButton("Cancel", (_, _) => { })!
            .Show();
    }

    private void ExportSave()
    {
        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/octet-stream");
        intent.PutExtra(Intent.ExtraTitle, $"{_game!.Name}.sav");
        OpenPicker(intent, CreateSave);
    }

    private void ConfirmRestart() => new AlertDialog.Builder(this)
        .SetMessage("Restart the game? Anything since your last in-game save is lost. Your Nuzlocke record is kept.")!
        .SetPositiveButton("Restart", (_, _) => _session?.Reset())!
        .SetNegativeButton("Cancel", (_, _) => { })!
        .Show();

    private void ShowLicences()
    {
        using var reader = new StreamReader(Assets!.Open("THIRD_PARTY_NOTICES.md"));
        new AlertDialog.Builder(this).SetMessage(reader.ReadToEnd())!.SetPositiveButton("Close", (_, _) => { })!.Show();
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
