using System.Windows;
using System.Windows.Controls;
using OpenNvidia.App.ViewModels;

namespace OpenNvidia.App.Views;

/// <summary>
/// Shared Live filters panel (Connect/Disconnect, catalogue + add, live stack
/// with Reset/Remove, real-time sliders and booleans). Hosted by the main
/// window and by the in-game overlay window; DataContext must be the shared
/// <see cref="LiveFiltersViewModel"/>.
/// </summary>
public partial class LiveFiltersView : UserControl
{
    public LiveFiltersView()
    {
        InitializeComponent();
    }

    private LiveFiltersViewModel? ViewModel => DataContext as LiveFiltersViewModel;

    private void ClaimInfo_Click(object sender, RoutedEventArgs e)
        => ThemedMessageDialog.ShowInformation(LiveFiltersViewModel.ClaimTooltipText, "Claim NvCamera");

    private async void ToggleLiveFilters_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
            return;

        try
        {
            await ViewModel.ToggleConnectionAsync();
        }
        catch (Exception ex)
        {
            ViewModel.ReportFailure(ViewModel.LiveToggleText, ex);
        }
    }

    private async void AddLiveFilter_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
            return;

        try
        {
            await ViewModel.AddSelectedFilterAsync();
        }
        catch (Exception ex)
        {
            ViewModel.ReportFailure("Add filter", ex);
        }
    }

    private async void RemoveLiveFilter_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null || sender is not Button { DataContext: LiveStackFilter filter })
            return;

        try
        {
            await ViewModel.RemoveFilterAsync(filter);
        }
        catch (Exception ex)
        {
            ViewModel.ReportFailure("Remove filter", ex);
        }
    }

    private async void ResetLiveFilter_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null || sender is not Button { DataContext: LiveStackFilter filter })
            return;

        try
        {
            await ViewModel.ResetFilterAsync(filter);
        }
        catch (Exception ex)
        {
            ViewModel.ReportFailure("Reset filter", ex);
        }
    }

    private void LiveFilterSlider_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Slider { DataContext: LiveFilterControl control })
            control.Arm();
    }
}
