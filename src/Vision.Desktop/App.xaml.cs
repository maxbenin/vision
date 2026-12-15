using System.Windows;

using Vision.Core.Localization;
using Vision.Core.Settings;

namespace Vision.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Loc.Initialize(AppSettings.Load().Language);
        base.OnStartup(e);
    }
}
