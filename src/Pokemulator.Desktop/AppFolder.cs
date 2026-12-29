namespace Pokemulator.Desktop;

/// <summary>Where the app keeps games, saves and settings.</summary>
internal static class AppFolder
{
    private static FileStream? _claim;

    /// <summary>Set POKEMULATOR_DATA to a folder to keep everything there instead.</summary>
    public static string Path { get; } = Environment.GetEnvironmentVariable("POKEMULATOR_DATA") is { Length: > 0 } chosen ? chosen
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pokemulator");

    /// <summary>False if the app is already open. Two copies playing one game would overwrite each other's save.</summary>
    public static bool TryClaim()
    {
        Directory.CreateDirectory(Path);
        try
        {
            _claim = new FileStream(System.IO.Path.Combine(Path, "open.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public static void LogCrash(object error)
    {
        try
        {
            File.WriteAllText(System.IO.Path.Combine(Path, "crash.txt"), $"{DateTime.Now:u}\n{error}\n");
        }
        catch (Exception)
        {
            // Nothing more can be done, and the first error is the one that matters.
        }
    }
}
