using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenNvidia.App.Views;

/// <summary>
/// Themed replacements for the stock Win32 message box, which ignores the app's
/// dark/light theme. The dialog uses the same dynamic theme brushes as the main
/// window and returns <see langword="true"/> for OK/close in information mode
/// and for the confirm button in confirmation mode.
/// </summary>
public partial class ThemedMessageDialog : Window
{
    private enum DialogKind
    {
        Information,
        Warning,
        Error,
    }

    private readonly bool _isConfirm;

    private ThemedMessageDialog(string message, string title, DialogKind kind, string confirmText, bool isConfirm)
    {
        InitializeComponent();

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        OkButton.Content = confirmText;
        CancelButton.Visibility = isConfirm ? Visibility.Visible : Visibility.Collapsed;
        _isConfirm = isConfirm;

        (string glyph, Color background, Color foreground) = kind switch
        {
            DialogKind.Warning => ("!", Color.FromRgb(0xF5, 0xC5, 0x18), Color.FromRgb(0x1A, 0x1A, 0x1A)),
            DialogKind.Error => ("✕", Color.FromRgb(0xD1, 0x34, 0x38), Colors.White),
            _ => ("i", Color.FromRgb(0x76, 0xB9, 0x00), Color.FromRgb(0x0C, 0x0C, 0x0C)),
        };
        IconText.Text = glyph;
        IconText.Foreground = new SolidColorBrush(foreground);
        IconBadge.Background = new SolidColorBrush(background);

        HeaderBar.MouseLeftButtonDown += HeaderBar_MouseLeftButtonDown;

        Window? owner = FindOwner();
        Owner = owner;
        if (owner is not null)
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
    }

    /// <summary>Preferred visible owner: the overlay when shown, otherwise the main window.</summary>
    private static Window? FindOwner()
    {
        Window? main = null;
        foreach (Window window in Application.Current.Windows)
        {
            if (!window.IsVisible)
                continue;
            if (window.Title == "Open NVIDIA App Overlay")
                return window;
            main ??= window;
        }

        Window? fallback = Application.Current.MainWindow;
        return main ?? fallback;
    }

    /// <summary>Information dialog with a single OK button.</summary>
    public static void ShowInformation(string message, string title)
        => Show(message, title, DialogKind.Information, "OK", isConfirm: false);

    /// <summary>Warning dialog with a single OK button.</summary>
    public static void ShowWarning(string message, string title)
        => Show(message, title, DialogKind.Warning, "OK", isConfirm: false);

    /// <summary>Error dialog with a single OK button.</summary>
    public static void ShowError(string message, string title)
        => Show(message, title, DialogKind.Error, "OK", isConfirm: false);

    /// <summary>Confirmation dialog; returns true only when the confirm button was activated.</summary>
    public static bool Confirm(string message, string title, string confirmText = "OK")
        => Show(message, title, DialogKind.Warning, confirmText, isConfirm: true);

    private static bool Show(string message, string title, DialogKind kind, string confirmText, bool isConfirm)
    {
        var dialog = new ThemedMessageDialog(message, title, kind, confirmText, isConfirm);
        bool? result = dialog.ShowDialog();
        return result ?? !isConfirm;
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = !_isConfirm;

    private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        e.Handled = true;
        DialogResult = !_isConfirm;
    }
}
