using System.Runtime.InteropServices;

namespace Pokemulator.Core.Emulation;

/// <summary>The functions in native/nuzcore.h, which each emulator library has its own copy of.</summary>
internal abstract unsafe class NativeCore
{
    public abstract nint Open(string romPath, string savePath);
    public abstract void Close(nint emulator);
    public abstract void Reset(nint emulator);
    public abstract void RunFrame(nint emulator, uint keys);
    public abstract int Width(nint emulator);
    public abstract int Height(nint emulator);
    public abstract nint Video(nint emulator);
    public abstract int ReadAudio(nint emulator, short* samples, int maxFrames);
    public abstract void ReadMemory(nint emulator, uint address, byte* destination, int length);
    public abstract void WriteMemory(nint emulator, uint address, byte* data, int length);
    public abstract int SaveState(nint emulator, string path);
    public abstract int LoadState(nint emulator, string path);
    public virtual void Touch(nint emulator, int x, int y) { }
}

internal sealed unsafe partial class MgbaCore : NativeCore
{
    private const string Library = "nuzcore";

    public override nint Open(string romPath, string savePath) => OpenNative(romPath, savePath);
    public override void Close(nint emulator) => CloseNative(emulator);
    public override void Reset(nint emulator) => ResetNative(emulator);
    public override void RunFrame(nint emulator, uint keys) => RunFrameNative(emulator, keys);
    public override int Width(nint emulator) => WidthNative(emulator);
    public override int Height(nint emulator) => HeightNative(emulator);
    public override nint Video(nint emulator) => VideoNative(emulator);
    public override int ReadAudio(nint emulator, short* samples, int maxFrames) => ReadAudioNative(emulator, samples, maxFrames);
    public override void ReadMemory(nint emulator, uint address, byte* destination, int length) => ReadMemoryNative(emulator, address, destination, length);
    public override void WriteMemory(nint emulator, uint address, byte* data, int length) => WriteMemoryNative(emulator, address, data, length);
    public override int SaveState(nint emulator, string path) => SaveStateNative(emulator, path);
    public override int LoadState(nint emulator, string path) => LoadStateNative(emulator, path);

    [LibraryImport(Library, EntryPoint = "nz_open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint OpenNative(string romPath, string savePath);

    [LibraryImport(Library, EntryPoint = "nz_close")]
    private static partial void CloseNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_reset")]
    private static partial void ResetNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_run_frame")]
    private static partial void RunFrameNative(nint emulator, uint keys);

    [LibraryImport(Library, EntryPoint = "nz_width")]
    private static partial int WidthNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_height")]
    private static partial int HeightNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_video")]
    private static partial nint VideoNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_read_audio")]
    private static partial int ReadAudioNative(nint emulator, short* samples, int maxFrames);

    [LibraryImport(Library, EntryPoint = "nz_read_memory")]
    private static partial void ReadMemoryNative(nint emulator, uint address, byte* destination, int length);

    [LibraryImport(Library, EntryPoint = "nz_write_memory")]
    private static partial void WriteMemoryNative(nint emulator, uint address, byte* data, int length);

    [LibraryImport(Library, EntryPoint = "nz_save_state", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SaveStateNative(nint emulator, string path);

    [LibraryImport(Library, EntryPoint = "nz_load_state", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LoadStateNative(nint emulator, string path);
}

internal sealed unsafe partial class MelonDsCore : NativeCore
{
    private const string Library = "nuzds";

    public override nint Open(string romPath, string savePath) => OpenNative(romPath, savePath);
    public override void Close(nint emulator) => CloseNative(emulator);
    public override void Reset(nint emulator) => ResetNative(emulator);
    public override void RunFrame(nint emulator, uint keys) => RunFrameNative(emulator, keys);
    public override int Width(nint emulator) => WidthNative(emulator);
    public override int Height(nint emulator) => HeightNative(emulator);
    public override nint Video(nint emulator) => VideoNative(emulator);
    public override int ReadAudio(nint emulator, short* samples, int maxFrames) => ReadAudioNative(emulator, samples, maxFrames);
    public override void ReadMemory(nint emulator, uint address, byte* destination, int length) => ReadMemoryNative(emulator, address, destination, length);
    public override void WriteMemory(nint emulator, uint address, byte* data, int length) => WriteMemoryNative(emulator, address, data, length);
    public override int SaveState(nint emulator, string path) => SaveStateNative(emulator, path);
    public override int LoadState(nint emulator, string path) => LoadStateNative(emulator, path);
    public override void Touch(nint emulator, int x, int y) => TouchNative(emulator, x, y);

    [LibraryImport(Library, EntryPoint = "nz_open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint OpenNative(string romPath, string savePath);

    [LibraryImport(Library, EntryPoint = "nz_close")]
    private static partial void CloseNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_reset")]
    private static partial void ResetNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_run_frame")]
    private static partial void RunFrameNative(nint emulator, uint keys);

    [LibraryImport(Library, EntryPoint = "nz_width")]
    private static partial int WidthNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_height")]
    private static partial int HeightNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_video")]
    private static partial nint VideoNative(nint emulator);

    [LibraryImport(Library, EntryPoint = "nz_read_audio")]
    private static partial int ReadAudioNative(nint emulator, short* samples, int maxFrames);

    [LibraryImport(Library, EntryPoint = "nz_read_memory")]
    private static partial void ReadMemoryNative(nint emulator, uint address, byte* destination, int length);

    [LibraryImport(Library, EntryPoint = "nz_write_memory")]
    private static partial void WriteMemoryNative(nint emulator, uint address, byte* data, int length);

    [LibraryImport(Library, EntryPoint = "nz_save_state", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SaveStateNative(nint emulator, string path);

    [LibraryImport(Library, EntryPoint = "nz_load_state", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LoadStateNative(nint emulator, string path);

    [LibraryImport(Library, EntryPoint = "nz_touch")]
    private static partial void TouchNative(nint emulator, int x, int y);
}
