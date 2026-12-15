using Avalonia;
using Avalonia.Headless;

using Vision.App.Tests;
using Vision.Core.Localization;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace Vision.App.Tests;

/// <summary>O mesmo <see cref="App"/> do programa, sem tela e com o Skia de verdade (para capturar quadros).</summary>
public static class TestApp
{
    /// <summary>Configurações e fundos dos testes ficam numa pasta temporária, nunca no ~/.config de quem roda.</summary>
    public static string ConfigHome { get; } = Path.Combine(Path.GetTempPath(), "vision-app-tests-" + Environment.ProcessId);

    public static AppBuilder BuildAvaloniaApp()
    {
        Directory.CreateDirectory(ConfigHome);
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", ConfigHome);
        Loc.Initialize("en");

        return AppBuilder.Configure<App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
