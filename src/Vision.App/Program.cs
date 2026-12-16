using Avalonia;

using Vision.Core.Localization;
using Vision.Core.Settings;
using Vision.Linux.Desktop;

namespace Vision.App;

internal static class Program
{
    /// <summary>Aberto pelo início automático (<c>--minimized</c>): começa minimizado.</summary>
    public static bool StartMinimizedRequested { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        StartMinimizedRequested = args.Contains(AutostartEntry.MinimizedArgument);
        Loc.Initialize(AppSettings.Load().Language);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
