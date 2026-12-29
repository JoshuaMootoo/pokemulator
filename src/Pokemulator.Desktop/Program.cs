using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Pokemulator.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => AppFolder.LogCrash(e.ExceptionObject);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <remarks>Set POKEMULATOR_SOFTWARE_RENDERING to 1 if a graphics driver leaves the window blank.</remarks>
    public static AppBuilder BuildAvaloniaApp()
    {
        AppBuilder app = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
        return Environment.GetEnvironmentVariable("POKEMULATOR_SOFTWARE_RENDERING") != "1" ? app : app.With(new Win32PlatformOptions
        {
            RenderingMode = [Win32RenderingMode.Software],
            CompositionMode = [Win32CompositionMode.RedirectionSurface],
        });
    }
}

internal sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme { Palettes = { [ThemeVariant.Dark] = new ColorPaletteResources { Accent = Color.Parse("#2F9A72") } } });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = AppFolder.TryClaim() ? new MainWindow() : AlreadyOpen();
        base.OnFrameworkInitializationCompleted();
    }

    private static Window AlreadyOpen() => new()
    {
        Title = "Pokemulator",
        Width = 380,
        Height = 120,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterScreen,
        Background = Ui.Background,
        Content = Ui.Label("Pokemulator is already open.", 15).With(l =>
        {
            l.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            l.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        }),
    };
}
