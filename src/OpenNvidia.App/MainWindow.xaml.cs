using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using OpenNvidia.App.Theming;
using OpenNvidia.App.ViewModels;

namespace OpenNvidia.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private readonly DispatcherTimer _autoGameTimer;
    private bool _closeDisconnectStarted;
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _autoGameTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _autoGameTimer.Tick += AutoGameTimer_Tick;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            _autoGameTimer.Stop();
            _viewModel.LiveFilters.DisposeSession();
        };
        _autoGameTimer.Start();
    }

    private void AutoGameTimer_Tick(object? sender, EventArgs e)
    {
        if (!_viewModel.AutoSelectGame)
            return;

        GameListItem? before = _viewModel.SelectedGame;
        _viewModel.AutoSelectRunningGame();
        if (_viewModel.SelectedGame is not null && !ReferenceEquals(before, _viewModel.SelectedGame))
            GamesList.ScrollIntoView(_viewModel.SelectedGame);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync();

        if (_viewModel.SelectedProfile is not null)
            ProfilesList.ScrollIntoView(_viewModel.SelectedProfile);

        if (_viewModel.SelectedGame is not null)
            GamesList.ScrollIntoView(_viewModel.SelectedGame);
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ApplyAsync();

    private async void ApplySettings_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ApplyDriverSettingsAsync();

    private async void ToggleFilters_Click(object sender, RoutedEventArgs e)
        => await _viewModel.SetGameFiltersAsync(!_viewModel.ClassicFiltersEnabled);

    private async void ConnectLiveFilters_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.LiveFilters.ConnectAsync();
        }
        catch (Exception ex)
        {
            _viewModel.LiveFilters.ReportFailure("Connect", ex);
        }
    }

    private async void DisconnectLiveFilters_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.LiveFilters.DisconnectAsync();
        }
        catch (Exception ex)
        {
            _viewModel.LiveFilters.ReportFailure("Disconnect", ex);
        }
    }

    private async void AddLiveFilter_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.LiveFilters.AddSelectedFilterAsync();
        }
        catch (Exception ex)
        {
            _viewModel.LiveFilters.ReportFailure("Add filter", ex);
        }
    }

    private async void RemoveLiveFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LiveStackFilter filter })
            return;

        try
        {
            await _viewModel.LiveFilters.RemoveFilterAsync(filter);
        }
        catch (Exception ex)
        {
            _viewModel.LiveFilters.ReportFailure("Remove filter", ex);
        }
    }

    private async void ResetLiveFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LiveStackFilter filter })
            return;

        try
        {
            await _viewModel.LiveFilters.ResetFilterAsync(filter);
        }
        catch (Exception ex)
        {
            _viewModel.LiveFilters.ReportFailure("Reset filter", ex);
        }
    }

    private void LiveFilterSlider_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Slider { DataContext: LiveFilterControl control })
            control.Arm();
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || !_viewModel.LiveFilters.HasActiveSession)
            return;

        // Best-effort: disable and dispose the session so the game's NvCamera peer leaves the bus cleanly.
        e.Cancel = true;
        if (_closeDisconnectStarted)
            return;

        _closeDisconnectStarted = true;
        try
        {
            await _viewModel.LiveFilters.DisconnectAsync();
        }
        catch
        {
            // Closing must never be blocked by a failed disconnect; Closed() disposes any leftover session.
        }

        _allowClose = true;
        Close();
    }

    private void ResetSetting_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: SettingRow row })
            row.ResetToDefault();
    }

    private void UseGlobal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: SettingRow row })
            row.UseGlobal();
    }

    private void UndoSetting_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: SettingRow row })
            row.UndoChange();
    }

    private void UndoSettingButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SettingRow row })
            row.UndoChange();
    }

    private async void ResetSettingButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SettingRow row })
            return;

        if (row.IsGlobalTarget)
            row.ResetToDefault();
        else
            row.UseGlobal();

        await _viewModel.ApplyDriverSettingsAsync(confirmWithUser: false);
    }

    private void CopySettingId_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: SettingRow row })
            return;

        try
        {
            Clipboard.SetText(row.HexId);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
        }
    }

    private async void Reload_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ReloadAsync();

    private async void Reset_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ResetAsync();

    private async void ResetRtxHdr_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ResetRtxHdrAsync();

    private async void ResetDynamicVibrance_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ResetDynamicVibranceAsync();

    private void HdrInfo_Click(object sender, RoutedEventArgs e)
        => MessageBox.Show(
            this,
            "RTX HDR and RTX Dynamic Vibrance require HDR enabled in Windows display settings to function.\n\n" +
            "Enable HDR for the display in Windows Settings > System > Display > HDR.",
            "RTX HDR requirements",
            MessageBoxButton.OK,
            MessageBoxImage.Information);

    private async void Scan_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ScanDiscoveryAsync();

    private async void ScanPrograms_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ScanProgramsAsync();

    private void AddLocation_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Add a scan location",
        };

        if (dialog.ShowDialog() == true)
            _viewModel.AddScanLocation(dialog.FolderName);
    }

    private void Elevate_Click(object sender, RoutedEventArgs e)
        => _viewModel.RestartElevated();

    private void GamesList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(GamesList, e.OriginalSource as DependencyObject)
            is ListBoxItem item)
        {
            item.IsSelected = true;
        }
    }

    private void ToggleGameHidden_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: GameListItem game })
            _viewModel.ToggleHidden(game);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e)
        => Close();
}
