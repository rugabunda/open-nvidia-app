using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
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

    private static readonly HashSet<string> AutoApplyProperties = new(StringComparer.Ordinal)
    {
        nameof(MainViewModel.HdrModeIndex),
        nameof(MainViewModel.SelectedHdrDriverFlagsOption),
        nameof(MainViewModel.HdrAllow),
        nameof(MainViewModel.GameFilters),
        nameof(MainViewModel.PeakBrightness),
        nameof(MainViewModel.MiddleGrey),
        nameof(MainViewModel.Contrast),
        nameof(MainViewModel.Saturation),
        nameof(MainViewModel.DvEnabled),
        nameof(MainViewModel.DvIntensity),
        nameof(MainViewModel.DvSaturation),
    };

    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _autoApplyTimer;

    public OverlayWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        FiltersView.DataContext = viewModel.LiveFilters;

        // Like NVIDIA's overlay, tuning the RTX HDR / Dynamic Vibrance controls
        // here takes effect without a separate Apply button: edits are written
        // (backup + guard + read-back) shortly after the user stops changing them.
        _autoApplyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _autoApplyTimer.Tick += AutoApplyTimer_Tick;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closed += (_, _) =>
        {
            _autoApplyTimer.Stop();
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        };
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsVisible || e.PropertyName is null || !AutoApplyProperties.Contains(e.PropertyName))
            return;

        // Debounce slider drags and coalesce checkbox/combo edits into one write.
        _autoApplyTimer.Stop();
        _autoApplyTimer.Start();
    }

    private async void AutoApplyTimer_Tick(object? sender, EventArgs e)
    {
        _autoApplyTimer.Stop();
        if (!_viewModel.HasPendingP0Changes)
            return;
        if (_viewModel.IsBusy)
        {
            _autoApplyTimer.Start();
            return;
        }

        try
        {
            await _viewModel.ApplyAsync();
        }
        catch
        {
            // ApplyAsync reports its own failures through StatusText and themed dialogs.
        }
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

    private async void ResetRtxHdr_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ResetRtxHdrAsync();

    private async void WindowsHdr_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ToggleWindowsHdrAsync();

    private async void ResetDynamicVibrance_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ResetDynamicVibranceAsync();

    private void Overlay_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            HideRequested?.Invoke();
        }
    }
}
