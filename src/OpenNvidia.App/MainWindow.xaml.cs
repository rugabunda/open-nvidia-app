using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using OpenNvidia.App.Input;
using OpenNvidia.App.Theming;
using OpenNvidia.App.ViewModels;

namespace OpenNvidia.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private readonly DispatcherTimer _autoGameTimer;
    private readonly DispatcherTimer _updateTimer;
    private readonly OverlayWindow _overlayWindow;
    private GlobalHotkey? _overlayHotkey;
    private IntPtr _previousForeground;
    private string _overlayHotkeyLabel = "Ctrl+Alt+Z";
    private string _overlayHotkeyFailure = "";
    private bool _capturingHotkey;
    private string _hotkeyBeforeCapture = "Ctrl+Alt+Z";
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private System.Windows.Forms.ContextMenuStrip? _trayMenu;
    private bool _exitRequested;
    private WindowState _restoreWindowState = WindowState.Normal;
    private bool _closeDisconnectStarted;
    private bool _allowClose;
    private Views.DriverUpdateNotificationWindow? _driverUpdateNotification;
    private Views.AppUpdateNotificationWindow? _appUpdateNotification;
    private readonly TaskCompletionSource _initializationCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes after the first Loaded pass has loaded profiles, games and GPU info.</summary>
    public Task InitializationTask => _initializationCompleted.Task;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.DriverUpdateNotification += OnDriverUpdateNotification;
        _viewModel.AppUpdateNotification += OnAppUpdateNotification;
        ThemeManager.ThemeApplied += OnThemeApplied;
        _overlayWindow = new OverlayWindow(_viewModel);
        _overlayWindow.HideRequested += HideOverlay;
        _autoGameTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _autoGameTimer.Tick += AutoGameTimer_Tick;
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _updateTimer.Tick += UpdateTimer_Tick;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        PreviewKeyDown += HotkeyCapture_PreviewKeyDown;
        Deactivated += MainWindow_Deactivated;
        Closed += (_, _) =>
        {
            _autoGameTimer.Stop();
            _updateTimer.Stop();
            _overlayHotkey?.Dispose();
            _overlayHotkey = null;
            _overlayWindow.HideRequested -= HideOverlay;
            _overlayWindow.Close();
            _driverUpdateNotification?.Close();
            _driverUpdateNotification = null;
            _appUpdateNotification?.Close();
            _appUpdateNotification = null;
            _trayIcon?.Dispose();
            _trayIcon = null;
            _trayMenu?.Dispose();
            _trayMenu = null;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.DriverUpdateNotification -= OnDriverUpdateNotification;
            _viewModel.AppUpdateNotification -= OnAppUpdateNotification;
            ThemeManager.ThemeApplied -= OnThemeApplied;
            _viewModel.LiveFilters.DisposeSession();
        };
        InitializeTrayIcon();
        UpdateTrayCycleButton();
        _autoGameTimer.Start();
    }

    private void InitializeTrayIcon()
    {
        try
        {
            System.Drawing.Icon? icon = null;
            try
            {
                if (!string.IsNullOrEmpty(Environment.ProcessPath))
                    icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            }
            catch
            {
                // Fall back to the embedded application icon resource.
            }

            if (icon is null)
            {
                var stream = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/nvoc-gui;component/icons/nvidia2.ico"))?.Stream;
                if (stream is not null)
                    icon = new System.Drawing.Icon(stream);
            }

            if (icon is null)
                return;

            _trayMenu = new System.Windows.Forms.ContextMenuStrip();
            var openItem = new System.Windows.Forms.ToolStripMenuItem("Open NVIDIA App");
            openItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(RestoreFromTray));
            var exitItem = new System.Windows.Forms.ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ExitFromTray));
            _trayMenu.Items.Add(openItem);
            _trayMenu.Items.Add(exitItem);
            ApplyTrayMenuTheme();

            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = icon,
                Text = "Open NVIDIA App",
                ContextMenuStrip = _trayMenu,
                Visible = true,
            };
            _trayIcon.MouseClick += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left)
                    Dispatcher.BeginInvoke(new Action(RestoreFromTray));
            };
        }
        catch
        {
            // System tray integration is best-effort (e.g. shell not available).
        }
    }

    private void ApplyTrayMenuTheme()
    {
        if (_trayMenu is null)
            return;
        bool dark = !string.Equals(ThemeManager.Current, ThemeManager.Light, StringComparison.OrdinalIgnoreCase);
        TrayMenuTheme.Apply(_trayMenu, dark);
    }

    private void OnThemeApplied() => ApplyTrayMenuTheme();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.TrayBehavior))
            UpdateTrayCycleButton();
        if (e.PropertyName == nameof(MainViewModel.IsOptionsTab) && !_viewModel.IsOptionsTab)
            TelemetryHostsExpander.IsExpanded = false;
    }

    private void UpdateTrayCycleButton()
    {
        int trayBehavior = _viewModel.TrayBehavior;
        switch (trayBehavior)
        {
            case 1:
                TrayCycleButton.Tag = "Mode1";
                TrayCycleButton.ToolTip =
                    "1/3 Normal — minimize to taskbar, Close exits. Click for 2/3 Minimize to tray.";
                break;
            case 2:
                TrayCycleButton.Tag = "Mode2";
                TrayCycleButton.ToolTip =
                    "2/3 Minimize to tray — Minimize hides to tray, Close exits. Click for 3/3 Exit to tray.";
                break;
            default:
                TrayCycleButton.Tag = "Mode3";
                TrayCycleButton.ToolTip =
                    "3/3 Exit to tray — Close/Alt+F4 hides to tray, minimize stays on taskbar. Click for 1/3 Normal.";
                break;
        }

        if (MinimizeButton is not null)
            MinimizeButton.ToolTip = trayBehavior == 2 ? "Minimize to tray" : "Minimize to taskbar";
        if (CloseButton is not null)
            CloseButton.ToolTip = trayBehavior == 3 ? "Exit to tray (Exit from tray menu to quit)" : "Close";
    }

    private void TrayCycle_Click(object sender, RoutedEventArgs e)
        => _viewModel.TrayBehavior = _viewModel.TrayBehavior is >= 1 and <= 2 ? _viewModel.TrayBehavior + 1 : 1;

    private void MinimizeToTray()
    {
        _restoreWindowState = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        if (_overlayWindow.IsVisible)
            HideOverlay();
        Hide();
    }

    /// <summary>Called after startup initialization when Options > Start minimized is enabled.</summary>
    public void StartHiddenInTray() => MinimizeToTray();

    public void RestoreFromTray()
    {
        if (!IsVisible)
        {
            Show();
            WindowState = _restoreWindowState;
            Activate();
        }
        else
        {
            if (WindowState == WindowState.Minimized)
                WindowState = _restoreWindowState;
            Activate();
        }
    }

    private void ExitFromTray()
    {
        _exitRequested = true;
        Close();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        ThemeManager.ApplyTitleBar(this);
        _overlayHotkey = GlobalHotkey.TryRegisterLabel(
            this, ThemeManager.OverlayHotkey, ToggleOverlay, out string normalized, out int error);
        if (_overlayHotkey is not null)
        {
            _overlayHotkeyLabel = normalized;
            _overlayHotkeyFailure = "";
        }
        else
        {
            _overlayHotkey = GlobalHotkey.TryRegisterFirst(this, ToggleOverlay, out _overlayHotkeyLabel, out error);
            _overlayHotkeyFailure = _overlayHotkey is null
                ? error == GlobalHotkey.AlreadyRegisteredError
                    ? $"Could not register {ThemeManager.OverlayHotkey} or a fallback hotkey (already used) - use the Overlay button."
                    : $"No overlay hotkey could be registered (error {error}) - use the Overlay button instead."
                : "";
        }

        UpdateOverlayHotkeyDisplay();
    }

    private void UpdateOverlayHotkeyDisplay()
    {
        OverlayToggleButton.Content = _overlayWindow.IsVisible
            ? $"Hide overlay ({_overlayHotkeyLabel})"
            : $"Overlay ({_overlayHotkeyLabel})";
        _overlayWindow.HotkeyLabel = $"Game filters · {_overlayHotkeyLabel} to toggle";
        OverlayToggleButton.ToolTip = string.IsNullOrEmpty(_overlayHotkeyFailure)
            ? $"Show the in-game filter overlay (global hotkey {_overlayHotkeyLabel})"
            : $"Show the in-game filter overlay. {_overlayHotkeyFailure}";
        _viewModel.SetOverlayHotkeyState(
            _overlayHotkeyLabel,
            _overlayHotkey is not null ? "Active" : _overlayHotkeyFailure);
    }

    private void ChangeHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_capturingHotkey)
        {
            CancelHotkeyCapture();
            return;
        }

        _hotkeyBeforeCapture = _overlayHotkeyLabel;
        _capturingHotkey = true;
        _overlayHotkey?.Dispose();
        _overlayHotkey = null;
        ChangeHotkeyButton.Content = "Cancel (Esc)";
        _viewModel.SetOverlayHotkeyState(_overlayHotkeyLabel, "Press a modifier + key…");
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        if (_capturingHotkey)
            CancelHotkeyCapture();
    }

    private void HotkeyCapture_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
            return;
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            CancelHotkeyCapture();
            return;
        }

        if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        if (!GlobalHotkey.TryFormat(Keyboard.Modifiers, key, out string label, out uint winMods, out uint vk))
        {
            _viewModel.SetOverlayHotkeyState(_hotkeyBeforeCapture, "Use Ctrl/Alt/Shift/Win + a supported key.");
            return;
        }

        GlobalHotkey? registered = GlobalHotkey.TryRegister(
            this, winMods | GlobalHotkey.ModNoRepeat, vk, ToggleOverlay, out int error);
        if (registered is null)
        {
            RestoreOverlayHotkey(_hotkeyBeforeCapture);
            EndHotkeyCapture();
            UpdateOverlayHotkeyDisplay();
            _viewModel.SetOverlayHotkeyState(
                _overlayHotkeyLabel,
                error == GlobalHotkey.AlreadyRegisteredError
                    ? $"{label} is already in use — kept {_overlayHotkeyLabel}."
                    : $"Could not register {label} (error {error}) — kept {_overlayHotkeyLabel}.");
            return;
        }

        _overlayHotkey = registered;
        _overlayHotkeyLabel = label;
        _overlayHotkeyFailure = "";
        ThemeManager.SetOverlayHotkey(label);
        EndHotkeyCapture();
        UpdateOverlayHotkeyDisplay();
    }

    private void CancelHotkeyCapture()
    {
        if (!_capturingHotkey)
            return;
        RestoreOverlayHotkey(_hotkeyBeforeCapture);
        EndHotkeyCapture();
        UpdateOverlayHotkeyDisplay();
    }

    private void RestoreOverlayHotkey(string label)
    {
        _overlayHotkey?.Dispose();
        _overlayHotkey = GlobalHotkey.TryRegisterLabel(this, label, ToggleOverlay, out string normalized, out _);
        if (_overlayHotkey is not null)
        {
            _overlayHotkeyLabel = normalized;
            _overlayHotkeyFailure = "";
            return;
        }

        _overlayHotkey = GlobalHotkey.TryRegisterFirst(this, ToggleOverlay, out _overlayHotkeyLabel, out int error);
        _overlayHotkeyFailure = _overlayHotkey is null
            ? $"No overlay hotkey could be registered (error {error}) - use the Overlay button instead."
            : "";
    }

    private void EndHotkeyCapture()
    {
        _capturingHotkey = false;
        ChangeHotkeyButton.Content = "Change hotkey";
    }

    private void ToggleOverlay_Click(object sender, RoutedEventArgs e) => ToggleOverlay();

    private void ToggleOverlay()
    {
        if (_overlayWindow.IsVisible)
            HideOverlay();
        else
            ShowOverlay();
    }

    private void ShowOverlay()
    {
        if (!_overlayWindow.IsVisible)
        {
            IntPtr foreground = GetForegroundWindow();
            IntPtr self = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            IntPtr overlayHandle = new System.Windows.Interop.WindowInteropHelper(_overlayWindow).Handle;
            _previousForeground = foreground != IntPtr.Zero && foreground != self && foreground != overlayHandle
                ? foreground
                : IntPtr.Zero;

            _overlayWindow.AnchorToWorkArea();
            _overlayWindow.Show();
            _overlayWindow.Topmost = true;
            _overlayWindow.Activate();
        }

        OverlayToggleButton.Content = $"Hide overlay ({_overlayHotkeyLabel})";
        OverlayToggleButton.ToolTip = "Hide the in-game filter overlay";
    }

    private void HideOverlay()
    {
        bool wasVisible = _overlayWindow.IsVisible;
        if (wasVisible)
        {
            _overlayWindow.Hide();
            if (_previousForeground != IntPtr.Zero)
            {
                SetForegroundWindow(_previousForeground);
                _previousForeground = IntPtr.Zero;
            }
        }

        OverlayToggleButton.Content = $"Overlay ({_overlayHotkeyLabel})";
        OverlayToggleButton.ToolTip = string.IsNullOrEmpty(_overlayHotkeyFailure)
            ? $"Show the in-game filter overlay (global hotkey {_overlayHotkeyLabel})"
            : $"Show the in-game filter overlay. {_overlayHotkeyFailure}";
    }

    private void AutoGameTimer_Tick(object? sender, EventArgs e)
    {
        // Runs even with Auto off: detection also honors the remembered
        // per-game Live-filters enabled state (see MainViewModel).
        _viewModel.RefreshWindowsHdr();
        GameListItem? before = _viewModel.SelectedGame;
        _viewModel.AutoSelectRunningGame();
        if (_viewModel.SelectedGame is not null && !ReferenceEquals(before, _viewModel.SelectedGame))
            GamesList.ScrollIntoView(_viewModel.SelectedGame);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
            _viewModel.RefreshWindowsHdr();

            // Automatic checks (persisted intervals): GitHub app releases and NVIDIA driver feed.
            _ = _viewModel.CheckForUpdatesOnStartupAsync();
            _ = _viewModel.CheckDriversOnStartupAsync();
            _updateTimer.Start();

            if (_viewModel.SelectedProfile is not null)
                ProfilesList.ScrollIntoView(_viewModel.SelectedProfile);

            if (_viewModel.SelectedGame is not null)
                GamesList.ScrollIntoView(_viewModel.SelectedGame);
        }
        finally
        {
            _initializationCompleted.TrySetResult();
        }
    }

    private async void CheckDrivers_Click(object sender, RoutedEventArgs e)
        => await _viewModel.CheckDriversAsync();

    private async void RestartDriver_Click(object sender, RoutedEventArgs e)
        => await _viewModel.RestartDriverAsync();

    private void OpenDriverDownload_Click(object sender, RoutedEventArgs e)
        => OpenExternalUrl(_viewModel.DriverDownloadUrl);

    private void OpenDriverDetails_Click(object sender, RoutedEventArgs e)
        => OpenExternalUrl(_viewModel.DriverDetailsUrl);

    private void NvCleanInstallLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        OpenExternalUrl(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    private static void OpenExternalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;
        try
        {
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Opening external pages is best-effort.
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        => await _viewModel.CheckForUpdatesNowAsync();

    private void OpenUpdateRelease_Click(object sender, RoutedEventArgs e)
    {
        string? url = _viewModel.UpdateReleaseUrl;
        if (string.IsNullOrWhiteSpace(url))
            return;
        try
        {
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Opening the release page is best-effort.
        }
    }

    private void UpdateTimer_Tick(object? sender, EventArgs e)
    {
        _ = _viewModel.CheckForUpdatesOnStartupAsync();
        _ = _viewModel.CheckDriversOnStartupAsync();
    }

    private void OnAppUpdateNotification(AppUpdateNotificationInfo info)
    {
        try
        {
            _appUpdateNotification?.Close();
            var notification = new Views.AppUpdateNotificationWindow(
                info.Title,
                info.Message,
                info.MetaText,
                info.ReleaseUrl,
                info.Changelog);
            notification.Closed += (_, _) =>
            {
                if (ReferenceEquals(_appUpdateNotification, notification))
                    _appUpdateNotification = null;
            };
            _appUpdateNotification = notification;
            notification.Show();
        }
        catch
        {
            // In-app update notification is best-effort.
        }
    }

    private void ViewUpdateDetails_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.LatestAppUpdate is { } info)
            OnAppUpdateNotification(info);
    }

    private void OnDriverUpdateNotification(string title, string message)
    {
        try
        {
            _driverUpdateNotification?.Close();
            var notification = new Views.DriverUpdateNotificationWindow(
                title,
                message,
                _viewModel.DriverLatestMeta,
                _viewModel.DriverDownloadUrl,
                _viewModel.DriverDetailsUrl);
            notification.Closed += (_, _) =>
            {
                if (ReferenceEquals(_driverUpdateNotification, notification))
                    _driverUpdateNotification = null;
            };
            _driverUpdateNotification = notification;
            notification.Show();
        }
        catch
        {
            // Tray notifications are best-effort.
            try
            {
                if (_trayIcon is null)
                    return;
                _trayIcon.BalloonTipTitle = title;
                _trayIcon.BalloonTipText = message;
                _trayIcon.BalloonTipIcon = System.Windows.Forms.ToolTipIcon.Info;
                _trayIcon.ShowBalloonTip(10000);
            }
            catch
            {
                // Ignore notification failures.
            }
        }
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ApplyAsync();

    private async void ApplySettings_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ApplyDriverSettingsAsync();

    private async void ToggleFilters_Click(object sender, RoutedEventArgs e)
        => await _viewModel.SetGameFiltersAsync(!_viewModel.ClassicFiltersEnabled);

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_exitRequested && _viewModel.TrayBehavior == 3)
        {
            // Mode 2 (close to tray): the close button / Alt+F4 hides to the tray;
            // only Exit from the tray icon menu really quits.
            e.Cancel = true;
            MinimizeToTray();
            return;
        }

        if (_overlayWindow.IsVisible)
            HideOverlay();

        if (!_allowClose && _viewModel.HasUnsavedChanges && !_viewModel.ConfirmDiscardUnsavedChanges())
        {
            e.Cancel = true;
            _exitRequested = false;
            return;
        }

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

    private async void WindowsHdr_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ToggleWindowsHdrAsync();

    private async void RtxHdrUnlock_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ToggleRtxHdrUnlockAsync();

    private void RtxHdrUnlockLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri)
                {
                    UseShellExecute = true,
                });
        }
        catch
        {
            // Opening the maintainer page is best-effort.
        }

        e.Handled = true;
    }

    private void LaunchGame_Click(object sender, RoutedEventArgs e)
        => _viewModel.LaunchGame();

    private async void ResetDynamicVibrance_Click(object sender, RoutedEventArgs e)
        => await _viewModel.ResetDynamicVibranceAsync();

    private void HdrModeInfo_Click(object sender, RoutedEventArgs e)
        => Views.ThemedMessageDialog.ShowInformation(
            "RTX HDR modes\n\n" +
            "Off - disables RTX HDR.\n\n" +
            "Overlay - applies the four tone rows (Peak brightness, Middle grey, Contrast, Saturation) live to the running game without NVIDIA App, and saves them for the next launch. Live overlay updates require NVIDIA's _nvtopps plugin enabled (Options > NVIDIA _nvtopps plugin).\n\n" +
            "Driver - uses the driver's own tone mapping; takes effect when the game next starts. Two rows need administrator rights, and the four tone rows are ignored by design.",
            "RTX HDR modes");

    private void HdrInfo_Click(object sender, RoutedEventArgs e)
        => Views.ThemedMessageDialog.ShowInformation(
            "RTX HDR and RTX Dynamic Vibrance require HDR enabled in Windows to function.\n\n" +
            "If your monitor is not HDR-capable, RTX HDR has no effect - leave it off.\n\n" +
            "Use the Windows HDR checkbox in the RTX HDR section (same as Win + Alt + B), or enable it in Windows Settings > System > Display > HDR.\n\n" +
            "The game's own in-game HDR must be OFF (SDR output): RTX HDR converts SDR to HDR. With in-game HDR on, the game outputs HDR itself and RTX HDR / Dynamic Vibrance are bypassed.\n\n" +
            "Live changes require NVIDIA's _nvtopps plugin enabled (Options > NVIDIA _nvtopps plugin); if disabled, live RTX HDR / Dynamic Vibrance fail with NVAPI status -132.",
            "RTX HDR requirements");

    private void DvInfo_Click(object sender, RoutedEventArgs e)
        => Views.ThemedMessageDialog.ShowInformation(
            "RTX Dynamic Vibrance requires an HDR-capable monitor and Windows HDR enabled to work.\n\n" +
            "If your monitor is not HDR-capable or Windows HDR is off, RTX Dynamic Vibrance has no effect even when enabled.\n\n" +
            "Enable Windows HDR with the Windows HDR checkbox in the RTX HDR section (or Win + Alt + B), or in Windows Settings > System > Display > HDR.\n\n" +
            "In-game HDR must be OFF: if the game's own HDR is on, RTX Dynamic Vibrance is bypassed.\n\n" +
            "Live changes require NVIDIA's _nvtopps plugin enabled (Options > NVIDIA _nvtopps plugin); if disabled, live Dynamic Vibrance fails with NVAPI status -132.",
            "RTX Dynamic Vibrance requirements");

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

    private void UninstallNvidiaApp_Click(object sender, RoutedEventArgs e)
        => _viewModel.UninstallNvidiaApp();

    private void CreateStartMenuShortcut_Click(object sender, RoutedEventArgs e)
        => _viewModel.CreateStartMenuShortcut();

    private const string NvToppsInfoText =
        "NVIDIA Display Container's power/logging plugin (default: enabled).\n\n" +
        "Disabling it is the workaround for NVIDIA's SSD-write bug (driver 621.47 already includes the fix), " +
        "but it also removes the shared-memory bridge used by Open NVIDIA App's live RTX HDR and RTX Dynamic Vibrance " +
        "(they fail with NVAPI status -132).\n\n" +
        "Changing this restarts the Display Container and requires administrator rights. Enabling applies live " +
        "immediately; disabling takes full effect on the next game launch.\n\n" +
        "If your monitor is not HDR-capable, RTX HDR has no effect - leave it off.";

    private void NvToppsInfo_Click(object sender, RoutedEventArgs e)
        => Views.ThemedMessageDialog.ShowInformation(NvToppsInfoText, "NVIDIA _nvtopps plugin");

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
    {
        if (_viewModel.TrayBehavior == 2)
            MinimizeToTray();
        else
            WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.TrayBehavior == 3)
            MinimizeToTray();
        else
            Close();
    }
}
