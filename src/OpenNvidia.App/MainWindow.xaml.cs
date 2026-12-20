using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OpenNvidia.App.Theming;
using OpenNvidia.App.ViewModels;

namespace OpenNvidia.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += OnLoaded;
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
