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

        // Show and paint the splash before constructing the heavier main window.
        var splash = new SplashWindow();
        MainWindow = splash;
        splash.Show();
        await Dispatcher.Yield(DispatcherPriority.Render);

        ThemeManager.Initialize();
        var main = new MainWindow();
        MainWindow = main;
        main.Opacity = 0;
        main.ShowInTaskbar = false;

        var started = Stopwatch.StartNew();
        main.Show();

        try
        {
            await main.InitializationTask;
            TimeSpan remaining = MinimumSplashTime - started.Elapsed;
            if (remaining > TimeSpan.Zero)
                await Task.Delay(remaining);
        }
        catch
        {
            // MainWindow reports startup failures itself; always reveal the main window.
        }
        finally
        {
            main.Opacity = 1;
            main.ShowInTaskbar = true;
            main.Activate();
            await splash.FadeOutAndCloseAsync();
        }
    }
}
