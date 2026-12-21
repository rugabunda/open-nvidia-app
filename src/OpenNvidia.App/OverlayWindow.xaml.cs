using System.Windows;
using System.Windows.Input;
using OpenNvidia.App.ViewModels;

using System.Windows.Controls;

namespace OpenNvidia.App;

/// <summary>
/// Out-of-process in-game sidebar overlay: a transparent, borderless, topmost
/// window anchored to the left edge of the primary monitor work area, hosting
/// the shared <see cref="Views.LiveFiltersView"/> bound to the same
/// <see cref="LiveFiltersViewModel"/> (and Ansel:NvCameraControl session) as
/// the main window. Nothing is injected into the game.
/// </summary>
public partial class OverlayWindow : Window
{
    public const double PreferredWidth = 420;

    public OverlayWindow(LiveFiltersViewModel filters)
    {
        InitializeComponent();
        DataContext = filters;
    }

    /// <summary>Hotkey hint shown under the overlay title; set to the combo that actually registered.</summary>
    public string HotkeyLabel
    {
        get => HotkeyHint.Text;
        set => HotkeyHint.Text = value;
    }

    /// <summary>Raised when the user asks to dismiss the sidebar (Esc or the close button).</summary>
    public event Action? HideRequested;

    /// <summary>Docks the sidebar at the left of the primary monitor work area, full height.</summary>
    public void AnchorToWorkArea()
    {
        Rect area = SystemParameters.WorkArea;
        Left = area.Left;
        Top = area.Top;
        Height = Math.Max(320, area.Height);
        Width = Math.Min(PreferredWidth, Math.Max(320, area.Width));
    }

    private void HideOverlay_Click(object sender, RoutedEventArgs e) => HideRequested?.Invoke();

    private void Overlay_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            HideRequested?.Invoke();
        }
    }
}
