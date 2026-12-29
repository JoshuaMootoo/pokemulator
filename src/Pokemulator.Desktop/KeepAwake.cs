using System.Runtime.InteropServices;

namespace Pokemulator.Desktop;

/// <summary>Stops Windows turning the screen off while someone plays with a controller, which it does not count as activity.</summary>
internal static partial class KeepAwake
{
    private const uint Continuous = 0x80000000, SystemRequired = 1, DisplayRequired = 2;

    /// <summary>Call from the window's thread, as Windows remembers this for each thread.</summary>
    public static void Set(bool awake)
    {
        if (OperatingSystem.IsWindows())
            SetThreadExecutionState(awake ? Continuous | SystemRequired | DisplayRequired : Continuous);
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);
}
