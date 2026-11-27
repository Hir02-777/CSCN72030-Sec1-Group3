using Avalonia;

namespace NeuroGuard.App;

/// <summary>Desktop entry point for the NeuroGuard Ward dashboard.</summary>
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>Used by the Avalonia designer as well as at runtime.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace()
            // macOS: native popup windows opened behind the active main window, hiding the mode-chip menu.
            .With(new AvaloniaNativePlatformOptions { OverlayPopups = true });
}
