using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace OpenNvidia.App.Views;

/// <summary>
/// Custom pinned driver-update notification. Appears bottom-right, stays
/// topmost until the user dismisses it or opens a driver link.
/// </summary>
public partial class DriverUpdateNotificationWindow : Window
{
    public const string TechPowerUpDriversUrl = "https://www.techpowerup.com/download/nvidia-geforce-graphics-drivers/";

    private readonly string? _downloadUrl;
    private readonly string? _detailsUrl;

    public DriverUpdateNotificationWindow(
        string title,
        string message,
        string metaText,
        string? downloadUrl,
        string? detailsUrl)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        _downloadUrl = downloadUrl;
        _detailsUrl = detailsUrl;

        MetaText.Text = metaText;
        MetaBadge.Visibility = string.IsNullOrWhiteSpace(metaText) ? Visibility.Collapsed : Visibility.Visible;
        DetailsButton.Visibility = string.IsNullOrWhiteSpace(detailsUrl) ? Visibility.Collapsed : Visibility.Visible;
        DownloadButton.IsEnabled = !string.IsNullOrWhiteSpace(downloadUrl);
        Opacity = 0;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Rect area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 8;
        Top = area.Bottom - ActualHeight - 8;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        e.Handled = true;
        Close();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(_detailsUrl);
        Close();
    }

    private void TechPowerUp_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(TechPowerUpDriversUrl);
        Close();
    }

    private void Download_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(_downloadUrl);
        Close();
    }

    private static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Opening the browser is best-effort.
        }
    }
}
