using System.Runtime.InteropServices;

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
}

/// <summary>One running game on the native mGBA core. Not thread safe.</summary>
public sealed partial class Emulator : IGameMemory, IDisposable
{
    private const int AdvanceWidth = 240;

    public const int SampleRate = 32768;

    private nint _handle;

    public Emulator(string romPath, string savePath)
    {
        _handle = Native.Open(romPath, savePath);
        if (_handle == 0)
            throw new InvalidDataException($"Could not start '{Path.GetFileName(romPath)}'. It may not be a Game Boy game, or its save file could not be opened.");
        Width = Native.Width(_handle);
        Height = Native.Height(_handle);
    }

    /// <summary>The size of the picture: 240x160 for the Game Boy Advance and 160x144 for the others.</summary>
    public int Width { get; }
    public int Height { get; }

    /// <summary>Whether the game's own console has L and R buttons, which only the Game Boy Advance does.</summary>
    public bool HasShoulderButtons => Width == AdvanceWidth;

    /// <summary>Address of the RGBA frame. Fixed for the life of the emulator.</summary>
    public nint VideoBuffer => Native.Video(Handle);

    private nint Handle => _handle != 0 ? _handle : throw new ObjectDisposedException(nameof(Emulator));

    public void RunFrame(GameKeys keys) => Native.RunFrame(Handle, (uint)keys);

    public void Reset() => Native.Reset(Handle);

    /// <summary>Fills <paramref name="samples"/> with interleaved stereo audio and returns the number of values written.</summary>
    public unsafe int ReadAudio(Span<short> samples)
    {
        fixed (short* pointer = samples)
            return Native.ReadAudio(Handle, pointer, samples.Length / 2) * 2;
    }

    public unsafe void Read(uint address, Span<byte> destination)
    {
        fixed (byte* pointer = destination)
            Native.ReadMemory(Handle, address, pointer, destination.Length);
    }

    public unsafe void Write(uint address, ReadOnlySpan<byte> data)
    {
        fixed (byte* pointer = data)
            Native.WriteMemory(Handle, address, pointer, data.Length);
    }

    public bool SaveState(string path) => Native.SaveState(Handle, path) != 0;

    public bool LoadState(string path) => Native.LoadState(Handle, path) != 0;

    public void Dispose()
    {
        if (_handle == 0)
            return;
        Native.Close(_handle);
        _handle = 0;
    }

    private static unsafe partial class Native
    {
        private const string Library = "nuzcore";

        [LibraryImport(Library, EntryPoint = "nz_open", StringMarshalling = StringMarshalling.Utf8)]
        public static partial nint Open(string romPath, string savePath);

        [LibraryImport(Library, EntryPoint = "nz_close")]
        public static partial void Close(nint emulator);

        [LibraryImport(Library, EntryPoint = "nz_reset")]
        public static partial void Reset(nint emulator);

        [LibraryImport(Library, EntryPoint = "nz_run_frame")]
        public static partial void RunFrame(nint emulator, uint keys);

        [LibraryImport(Library, EntryPoint = "nz_width")]
        public static partial int Width(nint emulator);

        [LibraryImport(Library, EntryPoint = "nz_height")]
        public static partial int Height(nint emulator);

        [LibraryImport(Library, EntryPoint = "nz_video")]
        public static partial nint Video(nint emulator);

        [LibraryImport(Library, EntryPoint = "nz_read_audio")]
        public static partial int ReadAudio(nint emulator, short* samples, int maxFrames);

        [LibraryImport(Library, EntryPoint = "nz_read_memory")]
        public static partial void ReadMemory(nint emulator, uint address, byte* destination, int length);

        [LibraryImport(Library, EntryPoint = "nz_write_memory")]
        public static partial void WriteMemory(nint emulator, uint address, byte* data, int length);

        [LibraryImport(Library, EntryPoint = "nz_save_state", StringMarshalling = StringMarshalling.Utf8)]
        public static partial int SaveState(nint emulator, string path);

        [LibraryImport(Library, EntryPoint = "nz_load_state", StringMarshalling = StringMarshalling.Utf8)]
        public static partial int LoadState(nint emulator, string path);
    }
}
