using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using OpenNvidia.App.Theming;

namespace OpenNvidia.App;

public partial class App : Application
{
    private static readonly TimeSpan MinimumSplashTime = TimeSpan.FromMilliseconds(1200);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Load persisted settings before deciding whether to show the splash window.
        ThemeManager.Initialize();

        SplashWindow? splash = null;
        if (!ThemeManager.NoSplashScreen)
        {
            // Show and paint the splash before constructing the heavier main window.
            splash = new SplashWindow();
            MainWindow = splash;
            splash.Show();
            await Dispatcher.Yield(DispatcherPriority.Render);
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Opacity = 0;
        main.ShowInTaskbar = false;

        var started = Stopwatch.StartNew();
        main.Show();

        try
        {
            await main.InitializationTask;
            if (splash is not null)
            {
                TimeSpan remaining = MinimumSplashTime - started.Elapsed;
                if (remaining > TimeSpan.Zero)
                    await Task.Delay(remaining);
            }
        }
        catch
        {
            // MainWindow reports startup failures itself; always reveal the main window.
        }
        finally
        {
            main.Opacity = 1;
            main.ShowInTaskbar = true;
            if (ThemeManager.StartMinimized)
                main.StartHiddenInTray();
            else
                main.Activate();
            if (splash is not null)
                await splash.FadeOutAndCloseAsync();
        }
    }
}
