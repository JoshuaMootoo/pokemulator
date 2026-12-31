using Pokemulator.Core.Backups;
using Pokemulator.Core.Games;
using Pokemulator.Core.Tracking;

namespace Pokemulator.Core.Emulation;

/// <summary>Plays audio. <see cref="Write"/> must block while its buffer is full, because that is what paces the game.</summary>
public interface IAudioSink
{
    void Write(ReadOnlySpan<short> stereoSamples);
}

/// <summary>Runs one game on its own thread, with tracking, until disposed.</summary>
public sealed class GameSession : IDisposable
{
    private const int FramesPerSnapshot = 5; // Odd, to be off the beat of games that use the party on every second frame.
    private const int MostBusyFrames = 4;
    private const int MostFramesToChange = 20; // Long enough to finish a step.

    private readonly Emulator _emulator;
    private readonly IAudioSink _audio;
    private readonly string _suspendPath, _beforeChangePath;
    private readonly IGameReader? _reader;
    private readonly IRuleEnforcer? _enforcer;
    private readonly MenuTapper? _tapper;
    private readonly Thread _thread;
    private readonly Lock _gate = new();
    private readonly ManualResetEventSlim _paused = new(false);
    private readonly ManualResetEventSlim _wake = new(true);
    private readonly short[] _samples = new short[4096], _slowSamples = new short[8192];
    private volatile GameSpeed _speed = GameSpeed.Normal, _otherSpeed = GameSpeed.Quadruple;
    private short _lastLeft, _lastRight;
    private volatile bool _stopping;
    private volatile uint _keys;
    private volatile object? _pen; // A boxed ScreenPoint, so that both numbers change at once.
    private int _framesSinceSnapshot;
    private int _waiting;

    /// <param name="directory">Holds this game's battery save, suspend state and run records.</param>
    /// <param name="defaultRules">The rules for a run nobody has picked any for.</param>
    public GameSession(string romPath, string directory, IAudioSink audio, NuzlockeRules? defaultRules = null)
        : this(romPath, directory, audio, Recognise, defaultRules)
    {
    }

    internal GameSession(string romPath, string directory, IAudioSink audio, Func<Emulator, string, (IGameReader, IRuleEnforcer)?> recognise,
        NuzlockeRules? defaultRules = null)
    {
        Directory.CreateDirectory(directory);
        _audio = audio;
        States = new SaveStates(Path.Combine(directory, "states"));
        _suspendPath = Path.Combine(directory, SuspendFileName);
        _beforeChangePath = Path.Combine(directory, "change.state");
        _emulator = new Emulator(romPath, Path.Combine(directory, SaveFileName));
        ResumeSuspendedGame();
        if (recognise(_emulator, romPath) is { } game)
        {
            (_reader, _enforcer) = game;
            UnavailableRules = _enforcer.Unavailable;
            _tapper = _reader.HasTouchMenus ? new MenuTapper(_reader.ReadMenu) : null;
            Tracker = new NuzlockeTracker(_reader.Data, new RunHistory(directory).OpenStore(defaultRules));
            Tracker.EventLogged += entry => EventLogged?.Invoke(entry);
        }
        _thread = new Thread(Loop) { Name = "Emulator", IsBackground = true };
    }

    internal static (IGameReader Reader, IRuleEnforcer Enforcer)? Recognise(Emulator emulator, string romPath) =>
        emulator.Console == GameConsole.Ds ? SupportedGames.RecogniseDs(emulator, romPath) : SupportedGames.Recognise(emulator);

    public const string SaveFileName = "battery.sav";
    public const string SuspendFileName = "suspend.state";
    public const string RunsFolderName = "runs";

    /// <summary>Null when the game is playable but not one the tracker supports. Use inside <see cref="Synchronized"/>.</summary>
    public NuzlockeTracker? Tracker { get; }

    public SaveStates States { get; }

    public GameData? Data => _reader?.Data;

    /// <summary>Rules this copy of the game cannot be made to enforce, described for the player. Normally empty.</summary>
    public IReadOnlyList<string> UnavailableRules { get; } = [];

    /// <summary>The most recent readable game state.</summary>
    public GameSnapshot? Latest { get; private set; }

    public GameSpeed Speed
    {
        get => _speed;
        set
        {
            _speed = value;
            if (value != GameSpeed.Normal)
                _otherSpeed = value;
        }
    }

    /// <summary>Goes between normal and the other speed picked last, for a button or key.</summary>
    public void ToggleSpeed() => Speed = Speed == GameSpeed.Normal ? _otherSpeed : GameSpeed.Normal;

    public GameKeys Keys
    {
        get => (GameKeys)_keys;
        set => _keys = (uint)value;
    }

    /// <summary>Where the pen is on the DS's lower screen, or null when it is lifted.</summary>
    public ScreenPoint? Pen
    {
        get => (ScreenPoint?)_pen;
        set => _pen = value;
    }

    /// <summary>Whether <see cref="Tap"/> does anything in this game.</summary>
    public bool HasTouchMenus => _tapper is not null;

    /// <summary>Chooses what is at a point of the picture, in its own pixels, if the game has a menu open there.</summary>
    public void Tap(ScreenPoint point) => _tapper?.Tap(point);

    public GameConsole Console => _emulator.Console;

    /// <summary>The size of the picture in pixels.</summary>
    public int Width => _emulator.Width;
    public int Height => _emulator.Height;
    public bool HasShoulderButtons => _emulator.HasShoulderButtons;

    /// <summary>Raised on the emulator thread with the address of a finished RGBA frame.</summary>
    public event Action<nint>? FrameReady;

    /// <summary>Raised on the emulator thread.</summary>
    public event Action<RunEvent>? EventLogged;

    /// <summary>Raised on the emulator thread if the game stops because of an error.</summary>
    public event Action<Exception>? Crashed;

    public void Start() => _thread.Start();

    /// <summary>Stops the game and writes a suspend state, so it survives Android closing the app.</summary>
    public void Pause()
    {
        if (!_wake.IsSet || !_thread.IsAlive)
            return;
        _paused.Reset();
        _wake.Reset();
        _paused.Wait(TimeSpan.FromSeconds(2));
    }

    public void Resume() => _wake.Set();

    public void Reset() => Synchronized(_emulator.Reset);

    public void SaveState(int slot) => Synchronized(() =>
    {
        PrepareState(slot);
        States.Commit(slot);
    });

    /// <summary>
    /// Goes to a save state, first keeping the current moment in <see cref="SaveStates.UndoSlot"/>. Loading that slot
    /// swaps back. Returns false, changing nothing, if the state cannot be read.
    /// </summary>
    public bool LoadState(int slot)
    {
        bool loaded = false;
        Synchronized(() =>
        {
            if (States.Read(slot) is not { } info)
                return;
            PrepareState(SaveStates.UndoSlot);
            loaded = _emulator.LoadState(States.StatePath(slot));
            if (!loaded)
                return;
            States.Commit(SaveStates.UndoSlot);
            _tapper?.Clear();
            Latest = null;
            Tracker?.OnStateLoaded(info.Run, info.SavedAt);
            Refresh();
            if (!_wake.IsSet)
                _emulator.SaveState(_suspendPath); // Written when the game paused, so it holds the moment just left.
        });
        return loaded;
    }

    /// <summary>The full details of a Pokemon in the party or PC, or null if it is in neither.</summary>
    public PokemonSheet? ReadSheet(string key)
    {
        PokemonSheet? sheet = null;
        Synchronized(() =>
        {
            for (int i = 0; _reader is not null && (sheet = _reader.ReadSheet(key)) is null && i < MostBusyFrames; i++)
                Advance();
        });
        return sheet;
    }

    /// <summary>How far a Pokemon in the party is towards its next level, from 0 to 1. Zero at the last level, and null if that is unknown.</summary>
    public double? LevelProgressOf(Pokemon pokemon)
    {
        double? progress = null;
        Synchronized(() =>
        {
            if (_reader is null || pokemon.IsEgg)
                return;
            if (pokemon.Level >= Pokemon.LastLevel)
                progress = 0; // The games show an empty bar too.
            else if (_reader.ExperienceAround(pokemon.Species, pokemon.Level) is var (reached, next) && next > reached)
                progress = Math.Clamp((double)(pokemon.Experience - reached) / (next - reached), 0, 1);
        });
        return progress;
    }

    /// <summary>Swaps two party members. Returns false when the game is not in a state where that is safe.</summary>
    public bool TrySwapParty(string firstKey, string secondKey) => TryChange(reader => reader.TrySwapParty(firstKey, secondKey), firstKey, secondKey);

    /// <summary>Every box in the PC, or none if the app cannot move Pokemon in this game.</summary>
    public IReadOnlyList<PcBox> ReadStorage()
    {
        IReadOnlyList<PcBox> boxes = [];
        Synchronized(() => boxes = _reader?.ReadStorage() ?? []);
        return boxes;
    }

    /// <summary>Moves Pokemon between the party and the PC, if that leaves someone who can fight.</summary>
    public BoxMoveResult TryMove(BoxMove move)
    {
        if (!LeavesSomeoneToFight(move))
            return BoxMoveResult.NobodyLeft;
        var result = BoxMoveResult.Busy;
        string[] keys = [.. new[] { move.PartyKey, move.BoxedKey }.OfType<string>()];
        int? hp = Latest?.Party.FirstOrDefault(p => p.Key == move.PartyKey)?.Hp;
        Synchronized(() => move = move with { Hp = move.BoxedKey is { } key ? Tracker?.Run?.Find(key)?.BoxedHp : null });
        if (!TryChange(reader => (result = reader.TryMove(move)) == BoxMoveResult.Done, () => result != BoxMoveResult.Busy, keys))
            return result == BoxMoveResult.Done ? BoxMoveResult.Busy : result;
        if (move.PartyKey is not null && hp is not null)
            Synchronized(() => Tracker?.OnBoxed(move.PartyKey, hp.Value));
        return BoxMoveResult.Done;
    }

    private bool LeavesSomeoneToFight(BoxMove move)
    {
        if (move.PartyKey is null || Latest is not { } game || game.Party.Any(p => p.Key != move.PartyKey && !p.IsEgg && p.Hp > 0))
            return true;
        // Most games heal whoever leaves the PC, but the rules may take that away again.
        return move.BoxedKey is not null && ReadSheet(move.BoxedKey) is { Pokemon.IsEgg: false } && !_reader!.IsFaintedInPc(move.BoxedKey)
            && !(Tracker?.Run is { } run && run.Find(move.BoxedKey) is { } joining
                && (joining.BoxedHp == 0 || (joining.IsDead && run.Rules.Enforces(WatchedRules.DeadStayDead))));
    }

    /// <summary>Whether the game has all the characters in a name.</summary>
    public bool CanEncode(string name) => _reader?.CanEncode(name) ?? false;

    /// <summary>
    /// Renames a Pokemon in the party or PC, or restores its species name if the new one is empty. Returns false when
    /// the name does not fit or the game is not in a state where that is safe.
    /// </summary>
    public bool TryRename(string key, string name)
    {
        if (!TryChange(reader => reader.TryRename(key, name), key))
            return false;
        Synchronized(() => Tracker?.OnRenamed(key, Latest?.Party.FirstOrDefault(p => p.Key == key)?.Nickname ?? _reader!.ReadSheet(key)!.Pokemon.Nickname));
        return true;
    }

    /// <summary>
    /// Changes Pokemon in the game's memory. The DS games scramble and unscramble them where they lie, and a change
    /// just as that begins would ruin them without a way to tell beforehand. So this runs the game on for a moment to
    /// see if they are still whole, and if not, goes back. If the game is using them, it tries again a frame later. All
    /// this also happens while paused.
    /// </summary>
    private bool TryChange(Func<IGameReader, bool> change, params string[] keys) => TryChange(change, () => false, keys);

    /// <param name="isRefused">Whether a change that did not happen never will.</param>
    private bool TryChange(Func<IGameReader, bool> change, Func<bool> isRefused, string[] keys)
    {
        bool done = false;
        Synchronized(() =>
        {
            for (int i = 0; _reader is not null && !done && i <= MostFramesToChange; i++)
            {
                if (_reader.Read() is { PlayerIsFree: false } || !_emulator.SaveState(_beforeChangePath))
                    break;
                if (change(_reader))
                {
                    if (!(done = AreStillWhole(keys)))
                        _emulator.LoadState(_beforeChangePath);
                }
                else if (isRefused())
                {
                    break;
                }
                if (!done)
                    Advance();
            }
            File.Delete(_beforeChangePath);
            Refresh();
            if (!_wake.IsSet)
                _emulator.SaveState(_suspendPath);
        });
        return done;
    }

    /// <summary>Whether the game has not ruined Pokemon that were just changed, after giving it the time to.</summary>
    private bool AreStillWhole(string[] keys)
    {
        const int framesToUseThem = 4;
        List<(string Key, byte[]? Data)> left = [.. keys.Select(k => (k, _reader!.ReadAtRest(k)))];
        for (int i = 0; i < framesToUseThem; i++)
            Advance();
        for (int i = 0; i < MostBusyFrames; i++)
        {
            for (int j = left.Count - 1; j >= 0; j--)
            {
                if (_reader!.ReadAtRest(left[j].Key) is not { } now)
                    continue;
                if (left[j].Data is not { } then || !now.AsSpan().SequenceEqual(then))
                    return false;
                left.RemoveAt(j);
            }
            if (left.Count == 0)
                return true;
            Advance();
        }
        return false;
    }

    /// <summary>Reads the game straight away, moving it on until that works.</summary>
    private void Refresh()
    {
        for (int i = 0; _reader is not null && i < MostBusyFrames && !TakeSnapshot(); i++)
            Advance();
    }

    /// <summary>Runs an action between frames, when tracker data is safe to read or change.</summary>
    public void Synchronized(Action action)
    {
        Interlocked.Increment(ref _waiting);
        try
        {
            lock (_gate)
                action();
        }
        finally
        {
            Interlocked.Decrement(ref _waiting);
        }
    }

    public void Dispose()
    {
        if (_stopping)
            return;
        Pause();
        _stopping = true;
        _wake.Set();
        if (_thread.IsAlive)
            _thread.Join();
        _emulator.Dispose();
    }

    private void Loop()
    {
        try
        {
            while (!_stopping)
            {
                if (!_wake.IsSet)
                {
                    lock (_gate)
                        _emulator.SaveState(_suspendPath);
                    _paused.Set();
                    _wake.Wait();
                    if (!_stopping)
                        File.Delete(_suspendPath);
                    continue;
                }
                RunFrame();
            }
        }
        catch (Exception error)
        {
            _paused.Set();
            Crashed?.Invoke(error);
        }
    }

    private void RunFrame()
    {
        // Playing one frame's audio for every few frames run is what makes fast forward fast.
        int written = 0;
        GameSpeed speed = Speed;
        int frames = speed.FramesPerSound();
        for (int i = 0; i < frames; i++)
        {
            LetOthersIn();
            lock (_gate)
            {
                written = Advance();
            }
        }
        FrameReady?.Invoke(_emulator.VideoBuffer);
        _audio.Write(speed == GameSpeed.Half ? SlowDown(_samples.AsSpan(0, written)) : _samples.AsSpan(0, written));
    }

    /// <summary>Makes sound last twice as long, by adding a sample halfway between every two. The tone drops with it.</summary>
    private ReadOnlySpan<short> SlowDown(ReadOnlySpan<short> stereoSamples)
    {
        for (int i = 0; i < stereoSamples.Length; i += 2)
        {
            short left = stereoSamples[i], right = stereoSamples[i + 1];
            _slowSamples[i * 2] = (short)((_lastLeft + left) / 2);
            _slowSamples[i * 2 + 1] = (short)((_lastRight + right) / 2);
            _slowSamples[i * 2 + 2] = left;
            _slowSamples[i * 2 + 3] = right;
            (_lastLeft, _lastRight) = (left, right);
        }
        return _slowSamples.AsSpan(0, stereoSamples.Length * 2);
    }

    /// <summary>Runs one frame and returns how many audio samples it made.</summary>
    private int Advance()
    {
        _emulator.Touch(Pen);
        _emulator.RunFrame(_tapper?.Next(Keys) ?? Keys);
        int written = _emulator.ReadAudio(_samples);
        if (++_framesSinceSnapshot >= FramesPerSnapshot && TakeSnapshot())
            _framesSinceSnapshot = 0;
        _enforcer?.OnFrame();
        return written;
    }

    /// <summary>
    /// On a slow phone this thread barely rests between frames, and would keep retaking the lock before the
    /// screen gets a turn. Stand aside while anyone is waiting.
    /// </summary>
    private void LetOthersIn()
    {
        while (Volatile.Read(ref _waiting) > 0)
            Thread.Sleep(1);
    }

    private unsafe void PrepareState(int slot)
    {
        string summary = Latest is { } game && _reader is not null
            ? $"{_reader.Data.AreaName(game.Area)}, {game.Badges} {(game.Badges == 1 ? "badge" : "badges")}"
            : _reader is not null ? "No save loaded yet" : "";
        var picture = new ReadOnlySpan<byte>((void*)_emulator.VideoBuffer, _emulator.Width * _emulator.Height * 4);
        States.Prepare(slot, new SaveStateInfo(DateTimeOffset.UtcNow, summary, Tracker?.Run), picture, _emulator.SaveState);
    }

    /// <summary>Returns false if the game could not be read just now.</summary>
    private bool TakeSnapshot()
    {
        if (_reader is null)
            return true;
        if (_reader.Read() is not { } snapshot)
            return false;
        Latest = snapshot;
        Tracker!.Update(snapshot, _reader.ReadBoxes);
        _enforcer!.Apply(Tracker.RestrictionsFor(snapshot), snapshot);
        return true;
    }

    private void ResumeSuspendedGame()
    {
        if (!File.Exists(_suspendPath))
            return;
        if (!_emulator.LoadState(_suspendPath))
            _emulator.Reset();
        // A suspend state contains the save as it was. Loading it twice could undo a newer in-game save.
        File.Delete(_suspendPath);
    }
}
