using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;

namespace OpenNvidia.App;

public partial class SplashWindow : Window
{
    private bool _started;

    public SplashWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started)
            return;
        _started = true;
        ((Storyboard)FindResource("Intro")).Begin(this, isControllable: true);
    }

    /// <summary>Fades the splash card out, closes the window, and completes when done.</summary>
    public Task FadeOutAndCloseAsync()
    {
        if (!IsVisible)
        {
            Close();
            return Task.CompletedTask;
        }

        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var outro = (Storyboard)FindResource("Outro");
        outro.Completed += (_, _) =>
        {
            Close();
            completed.TrySetResult();
        };
        outro.Begin(this);
        return completed.Task;
    }
}
