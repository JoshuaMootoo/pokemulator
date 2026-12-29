namespace Pokemulator.Core.Emulation;

[Flags]
public enum GameKeys : uint
{
    None = 0,
    A = 1 << 0,
    B = 1 << 1,
    Select = 1 << 2,
    Start = 1 << 3,
    Right = 1 << 4,
    Left = 1 << 5,
    Up = 1 << 6,
    Down = 1 << 7,
    R = 1 << 8,
    L = 1 << 9,
    X = 1 << 10,
    Y = 1 << 11,
}

/// <summary>One running game: mGBA for the Game Boy family, melonDS for the DS. Not thread safe.</summary>
public sealed class Emulator : IGameMemory, IDisposable
{
    private const int AdvanceWidth = 240;

    public const int SampleRate = 32768;

    private readonly NativeCore _core;
    private nint _handle;

    public Emulator(string romPath, string savePath)
    {
        Console = RomHeader.Identify(romPath)
            ?? throw new InvalidDataException($"'{Path.GetFileName(romPath)}' is not a Game Boy or DS game.");
        _core = Console == GameConsole.Ds ? new MelonDsCore() : new MgbaCore();
        try
        {
            _handle = _core.Open(romPath, savePath);
        }
        catch (DllNotFoundException) when (Console == GameConsole.Ds)
        {
            throw new InvalidDataException("DS games do not work on this device. On a phone, they need a 64-bit ARM processor.");
        }
        if (_handle == 0)
            throw new InvalidDataException($"Could not start '{Path.GetFileName(romPath)}'. The file may be damaged, or its save file could not be opened.");
        Width = _core.Width(_handle);
        Height = _core.Height(_handle);
    }

    public GameConsole Console { get; }

    /// <summary>
    /// The size of the picture: 240x160 for the Game Boy Advance, 160x144 for the others, and 256x384 for the DS's two
    /// screens, one above the other.
    /// </summary>
    public int Width { get; }
    public int Height { get; }

    /// <summary>Whether the game's own console has L and R buttons.</summary>
    public bool HasShoulderButtons => Console == GameConsole.Ds || Width == AdvanceWidth;

    /// <summary>Address of the RGBA frame. Fixed for the life of the emulator.</summary>
    public nint VideoBuffer => _core.Video(Handle);

    private nint Handle => _handle != 0 ? _handle : throw new ObjectDisposedException(nameof(Emulator));

    public void RunFrame(GameKeys keys) => _core.RunFrame(Handle, (uint)keys);

    /// <summary>Holds the pen on the DS's lower screen, or lifts it if null. Other consoles ignore it.</summary>
    public void Touch(ScreenPoint? point) => _core.Touch(Handle, point?.X ?? -1, point?.Y ?? -1);

    public void Reset() => _core.Reset(Handle);

    /// <summary>Fills <paramref name="samples"/> with interleaved stereo audio and returns the number of values written.</summary>
    public unsafe int ReadAudio(Span<short> samples)
    {
        fixed (short* pointer = samples)
            return _core.ReadAudio(Handle, pointer, samples.Length / 2) * 2;
    }

    public unsafe void Read(uint address, Span<byte> destination)
    {
        fixed (byte* pointer = destination)
            _core.ReadMemory(Handle, address, pointer, destination.Length);
    }

    public unsafe void Write(uint address, ReadOnlySpan<byte> data)
    {
        fixed (byte* pointer = data)
            _core.WriteMemory(Handle, address, pointer, data.Length);
    }

    public bool SaveState(string path) => _core.SaveState(Handle, path) != 0;

    public bool LoadState(string path) => _core.LoadState(Handle, path) != 0;

    public void Dispose()
    {
        if (_handle == 0)
            return;
        _core.Close(_handle);
        _handle = 0;
    }
}

/// <summary>A place on the DS's lower screen, in its own pixels.</summary>
public readonly record struct ScreenPoint(int X, int Y);
