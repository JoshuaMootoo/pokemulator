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
    private const int FramesPerSnapshot = 4;
    private const int MostBusyFrames = 4;
    private const int FastForwardSpeed = 4;

    private readonly Emulator _emulator;
    private readonly IAudioSink _audio;
    private readonly string _suspendPath;
    private readonly IGameReader? _reader;
    private readonly IRuleEnforcer? _enforcer;
    private readonly Thread _thread;
    private readonly Lock _gate = new();
    private readonly ManualResetEventSlim _paused = new(false);
    private readonly ManualResetEventSlim _wake = new(true);
    private readonly short[] _samples = new short[4096];
    private volatile bool _stopping;
    private volatile uint _keys;
    private volatile object? _pen; // A boxed ScreenPoint, so that both numbers change at once.
    private int _frame;
    private bool _snapshotDue;
    private int _waiting;

    /// <param name="directory">Holds this game's battery save, suspend state and run records.</param>
    public GameSession(string romPath, string directory, IAudioSink audio) : this(romPath, directory, audio, Recognise)
    {
    }

    internal GameSession(string romPath, string directory, IAudioSink audio, Func<Emulator, string, (IGameReader, IRuleEnforcer)?> recognise)
    {
        Directory.CreateDirectory(directory);
        _audio = audio;
        States = new SaveStates(Path.Combine(directory, "states"));
        _suspendPath = Path.Combine(directory, SuspendFileName);
        _emulator = new Emulator(romPath, Path.Combine(directory, SaveFileName));
        ResumeSuspendedGame();
        if (recognise(_emulator, romPath) is { } game)
        {
            (_reader, _enforcer) = game;
            UnavailableRules = _enforcer.Unavailable;
            Tracker = new NuzlockeTracker(_reader.Data, new RunStore(Path.Combine(directory, "runs")));
            Tracker.EventLogged += entry => EventLogged?.Invoke(entry);
        }
        _thread = new Thread(Loop) { Name = "Emulator", IsBackground = true };
    }

    internal static (IGameReader Reader, IRuleEnforcer Enforcer)? Recognise(Emulator emulator, string romPath) =>
        emulator.Console == GameConsole.Ds ? SupportedGames.RecogniseDs(emulator, romPath) : SupportedGames.Recognise(emulator);

    public const string SaveFileName = "battery.sav";
    public const string SuspendFileName = "suspend.state";

    /// <summary>Null when the game is playable but not one the tracker supports. Use inside <see cref="Synchronized"/>.</summary>
    public NuzlockeTracker? Tracker { get; }

    public SaveStates States { get; }

    public GameData? Data => _reader?.Data;

    /// <summary>Rules this copy of the game cannot be made to enforce, described for the player. Normally empty.</summary>
    public IReadOnlyList<string> UnavailableRules { get; } = [];

    /// <summary>The most recent readable game state.</summary>
    public GameSnapshot? Latest { get; private set; }

    public bool FastForward { get; set; }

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
            Latest = _reader?.Read();
            Tracker?.OnStateLoaded(info.Run, info.SavedAt);
            if (!_wake.IsSet)
                _emulator.SaveState(_suspendPath); // Written when the game paused, so it holds the moment just left.
        });
        return loaded;
    }

    /// <summary>The full details of a Pokemon in the party or PC, or null if it is in neither.</summary>
    public PokemonSheet? ReadSheet(string key)
    {
        PokemonSheet? sheet = null;
        WhenReadable(reader => (sheet = reader.ReadSheet(key)) is not null);
        return sheet;
    }

    /// <summary>Swaps two party members. Returns false when the game is not in a state where that is safe.</summary>
    public bool TrySwapParty(string firstKey, string secondKey) => WhenReadable(reader =>
    {
        if (!reader.TrySwapParty(firstKey, secondKey))
            return false;
        Latest = reader.Read() ?? Latest;
        if (!_wake.IsSet)
            _emulator.SaveState(_suspendPath);
        return true;
    });

    /// <summary>Whether the game has all the characters in a name.</summary>
    public bool CanEncode(string name) => _reader?.CanEncode(name) ?? false;

    /// <summary>
    /// Renames a Pokemon in the party or PC, or restores its species name if the new one is empty. Returns false when
    /// the name does not fit or the game is not in a state where that is safe.
    /// </summary>
    public bool TryRename(string key, string name) => WhenReadable(reader =>
    {
        if (!reader.TryRename(key, name))
            return false;
        Latest = reader.Read() ?? Latest;
        Tracker?.OnRenamed(key, reader.ReadSheet(key)!.Pokemon.Nickname);
        if (!_wake.IsSet)
            _emulator.SaveState(_suspendPath);
        return true;
    });

    /// <summary>
    /// Runs an action like <see cref="Synchronized"/>, trying again a little later if it failed while the game was
    /// using the party. Returns whether it succeeded.
    /// </summary>
    private bool WhenReadable(Func<IGameReader, bool> action)
    {
        if (_reader is not { } reader)
            return false;
        const int frameMilliseconds = 17;
        for (int attempt = 0; ; attempt++)
        {
            bool done = false, readable = false;
            Synchronized(() =>
            {
                done = action(reader);
                readable = done || reader.Read() is not null;
            });
            if (readable || attempt == MostBusyFrames || !_wake.IsSet)
                return done;
            Thread.Sleep(frameMilliseconds);
        }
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
                    {
                        FinishWithParty();
                        _emulator.SaveState(_suspendPath);
                    }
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
        int frames = FastForward ? FastForwardSpeed : 1;
        for (int i = 0; i < frames; i++)
        {
            LetOthersIn();
            lock (_gate)
            {
                written = Advance();
            }
        }
        FrameReady?.Invoke(_emulator.VideoBuffer);
        _audio.Write(_samples.AsSpan(0, written));
    }

    /// <summary>Runs one frame and returns how many audio samples it made.</summary>
    private int Advance()
    {
        _emulator.Touch(Pen);
        _emulator.RunFrame(Keys);
        int written = _emulator.ReadAudio(_samples);
        // HeartGold opens an egg in the party on every second frame. Always looking on the same beat could miss them all.
        _snapshotDue |= ++_frame % FramesPerSnapshot == 0;
        if (_snapshotDue)
            _snapshotDue = !TakeSnapshot();
        _enforcer?.OnFrame();
        return written;
    }

    /// <summary>Runs on for a moment if the game is using the party, which could not be read or changed while paused.</summary>
    private void FinishWithParty()
    {
        for (int i = 0; i < MostBusyFrames && _reader is not null && _reader.Read() is null; i++)
            Advance();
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
