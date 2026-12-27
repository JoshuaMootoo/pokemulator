using Pokemulator.Core.Emerald;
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
    private const int FastForwardSpeed = 4;

    private readonly GbaEmulator _emulator;
    private readonly IAudioSink _audio;
    private readonly string _suspendPath;
    private readonly EmeraldReader? _reader;
    private readonly Thread _thread;
    private readonly Lock _gate = new();
    private readonly ManualResetEventSlim _paused = new(false);
    private readonly ManualResetEventSlim _wake = new(true);
    private readonly short[] _samples = new short[4096];
    private volatile bool _stopping;
    private volatile uint _keys;
    private int _frame;
    private int _waiting;

    /// <param name="directory">Holds this game's battery save, suspend state and run records.</param>
    public GameSession(string romPath, string directory, IAudioSink audio)
    {
        Directory.CreateDirectory(directory);
        _audio = audio;
        _suspendPath = Path.Combine(directory, SuspendFileName);
        _emulator = new GbaEmulator(romPath, Path.Combine(directory, SaveFileName));
        ResumeSuspendedGame();
        _reader = EmeraldReader.TryCreate(_emulator);
        if (_reader is not null)
        {
            Tracker = new NuzlockeTracker(_reader.Data, new RunStore(Path.Combine(directory, "runs")));
            Tracker.EventLogged += entry => EventLogged?.Invoke(entry);
        }
        _thread = new Thread(Loop) { Name = "Emulator", IsBackground = true };
    }

    public const string SaveFileName = "battery.sav";
    public const string SuspendFileName = "suspend.state";

    /// <summary>Null when the game is playable but not one the tracker supports. Use inside <see cref="Synchronized"/>.</summary>
    public NuzlockeTracker? Tracker { get; }

    public EmeraldData? Data => _reader?.Data;

    /// <summary>The most recent readable game state.</summary>
    public GameSnapshot? Latest { get; private set; }

    public bool FastForward { get; set; }

    public GbaKeys Keys
    {
        get => (GbaKeys)_keys;
        set => _keys = (uint)value;
    }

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
        int frames = FastForward ? FastForwardSpeed : 1;
        for (int i = 0; i < frames; i++)
        {
            LetOthersIn();
            lock (_gate)
            {
                _emulator.RunFrame(Keys);
                written = _emulator.ReadAudio(_samples);
                if (++_frame % FramesPerSnapshot == 0)
                    TakeSnapshot();
            }
        }
        FrameReady?.Invoke(_emulator.VideoBuffer);
        _audio.Write(_samples.AsSpan(0, written));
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

    private void TakeSnapshot()
    {
        if (_reader?.Read() is not { } snapshot)
            return;
        Latest = snapshot;
        Tracker!.Update(snapshot, _reader.ReadBoxes);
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
