using System.Windows;
using OpenNvidia.App.Theming;

namespace OpenNvidia.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        ThemeManager.Initialize();
        base.OnStartup(e);
    }
}
