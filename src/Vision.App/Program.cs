using Avalonia;

using Vision.Core.Localization;
using Vision.Core.Settings;
using Vision.Linux.Desktop;

namespace Vision.App;

internal static class Program
{
    /// <summary>Aberto pelo início automático (<c>--minimized</c>): começa minimizado.</summary>
    public static bool StartMinimizedRequested { get; private set; }

    /// <summary>Nome do lançador instalado pelo .deb (vision.desktop) e da classe da janela no X11.</summary>
    public const string DesktopEntryName = "vision";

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
            // Mesmo nome do StartupWMClass do vision.desktop: o dock junta a janela ao ícone do menu.
            .With(new X11PlatformOptions { WmClass = DesktopEntryName })
            .WithInterFont()
            .LogToTrace();
}
