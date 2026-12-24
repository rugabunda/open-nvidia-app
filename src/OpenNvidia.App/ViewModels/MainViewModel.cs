using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Data;
using OpenNvidia.App.Theming;
using OpenNvidia.Core.Backup;
using OpenNvidia.Core.Display;
using OpenNvidia.Core.Drivers;
using OpenNvidia.Core.Hosts;
using OpenNvidia.Core.Nvapi;
using OpenNvidia.Core.Profiles;
using OpenNvidia.Core.Programs;
using OpenNvidia.Core.Safety;
using OpenNvidia.Core.Settings;
using OpenNvidia.Core.Startup;
using OpenNvidia.Core.Updates;

namespace OpenNvidia.App.ViewModels;

/// <summary>One option in the Options tab's minimize / tray behavior selector.</summary>
public sealed record TrayBehaviorOption(int Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One option in the Options tab's automatic update-check interval selector.</summary>
public sealed record UpdateIntervalOption(int Hours, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Payload for the custom in-app Open NVIDIA App update popup.</summary>
public sealed record AppUpdateNotificationInfo(
    string Title,
    string Message,
    string MetaText,
    string ReleaseUrl,
    string Changelog);

/// <summary>One option in the Drivers tab's driver-type selector.</summary>
public sealed record DriverTypeOption(bool Studio, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Which rows the driver-settings table shows.</summary>
public enum SettingsViewMode
{
    /// <summary>Curated defaults, NVIDIA App style (legacy rows behind a toggle).</summary>
    Default,

    /// <summary>Every setting the driver exposes.</summary>
    All,

    /// <summary>Only the settings stored in the profile.</summary>
    Stored,
}

/// <summary>One entry of the settings-view selector.</summary>
public sealed record SettingsViewModeEntry(string Label, SettingsViewMode Mode)
{
    public override string ToString() => Label;
}

/// <summary>One entry of the RTX HDR driver-flags (debanding) selector.</summary>
public sealed record HdrDriverFlagsOption(uint Raw, string Label)
{
    public override string ToString() => Label;
}

public sealed class MainViewModel : ObservableObject
{
    private const int TabGames = 0;
    private const int TabProfiles = 1;
    private const int TabGlobal = 2;
    private const int TabDrivers = 3;
    private const int TabOptions = 4;

    private static readonly SettingDefinition HdrEnableDef = SettingCatalog.RtxHdrEnable;
    private static readonly SettingDefinition HdrFlagsDef = SettingCatalog.RtxHdrDriverFlags;
    private static readonly SettingDefinition HdrAllowDef = SettingCatalog.RtxHdrAllow;
    private static readonly SettingDefinition GameFiltersDef = SettingCatalog.GameFiltersEnable;
    private static readonly SettingDefinition HdrPeakDef = SettingCatalog.RtxHdrPeakBrightness;
    private static readonly SettingDefinition HdrMiddleGreyDef = SettingCatalog.RtxHdrMiddleGrey;
    private static readonly SettingDefinition HdrContrastDef = SettingCatalog.RtxHdrContrast;
    private static readonly SettingDefinition HdrSaturationDef = SettingCatalog.RtxHdrSaturation;
    private static readonly SettingDefinition DvEnableDef = SettingCatalog.DynamicVibranceEnable;
    private static readonly SettingDefinition DvIntensityDef = SettingCatalog.DynamicVibranceIntensity;
    private static readonly SettingDefinition DvSaturationDef = SettingCatalog.DynamicVibranceSaturation;

    /// <summary>
    /// Named RTX HDR driver-flags values (0x00432F84) matching SettingCatalog.RtxHdrDriverFlags,
    /// with the raw hex suffix shown in the selector.
    /// </summary>
    private static readonly HdrDriverFlagsOption[] KnownHdrDriverFlagsOptions =
    {
        new(0x00, "Off (0x00)"),
        new(0x06, "Enabled via driver (No Debanding) (0x06)"),
        new(0x0A, "Enabled via driver (Medium Debanding) (0x0A)"),
        new(0x02, "Enabled via driver (VeryHigh Debanding) (0x02)"),
        new(0x03, "Enabled + Indicator (VeryHigh) (0x03)"),
        new(0x23, "Enabled + Indicator + Debug (VeryHigh) (0x23)"),
    };

    private readonly Dictionary<uint, SnapshotValue> _snapshot = new();
    private bool _hasSnapshot;
    private string _lastRealtimeSignature = string.Empty;
    private string _lastRealtimeNote = string.Empty;
    private uint _liveOverlayHdrPid;
    private uint _liveDeepDvcPid;
    private int _loadVersion;
    private bool _loading;
    private bool _syncingHdrFlags;
    private bool _isScanning;
    private int _programScanVersion;
    private readonly record struct SnapshotValue(uint Raw, bool Explicit);

    private readonly GlobalTarget _globalTarget = new();
    private readonly NvidiaAppInstall? _nvidiaAppInstall = NvidiaAppUninstaller.FindInstalled();

    /// <summary>Options: status line for the NVIDIA telemetry hosts blocker.</summary>
    public string HostsBlockStatus
    {
        get => _hostsBlockStatus;
        private set
        {
            if (!Set(ref _hostsBlockStatus, value))
                return;
            OnPropertyChanged(nameof(HostsBlockStatusVisibility));
        }
    }

    public Visibility HostsBlockStatusVisibility =>
        string.IsNullOrEmpty(_hostsBlockStatus) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Persisted RTX HDR section expander state.</summary>
    public bool RtxHdrExpanded
    {
        get => _rtxHdrExpanded;
        set
        {
            if (!Set(ref _rtxHdrExpanded, value))
                return;
            ThemeManager.SetRtxHdrExpanded(value);
        }
    }

    /// <summary>Persisted RTX Dynamic Vibrance section expander state.</summary>
    public bool DynamicVibranceExpanded
    {
        get => _dynamicVibranceExpanded;
        set
        {
            if (!Set(ref _dynamicVibranceExpanded, value))
                return;
            ThemeManager.SetDynamicVibranceExpanded(value);
        }
    }

    /// <summary>Persisted Classic filters section expander state.</summary>
    public bool ClassicFiltersExpanded
    {
        get => _classicFiltersExpanded;
        set
        {
            if (!Set(ref _classicFiltersExpanded, value))
                return;
            ThemeManager.SetClassicFiltersExpanded(value);
        }
    }

    /// <summary>Select-all for the core telemetry section (only enabled toggles are selected).</summary>
    public bool SelectAllCoreHosts
    {
        get => _selectAllCoreHosts;
        set
        {
            if (_selectAllCoreHosts == value)
                return;
            if (!EnsureElevatedForHosts()
                || !ApplyHostsGroupSelection(
                    HostsBlockItems, NvidiaTelemetryHosts.CoreDomains, value, "available core telemetry domains"))
            {
                OnPropertyChanged();
                return;
            }
            OnPropertyChanged();
        }
    }

    /// <summary>Select-all for the GeForce Experience / NVIDIA App required-domains section.</summary>
    public bool SelectAllOptionalHosts
    {
        get => _selectAllOptionalHosts;
        set
        {
            if (_selectAllOptionalHosts == value)
                return;
            if (!EnsureElevatedForHosts()
                || !ApplyHostsGroupSelection(
                    OptionalHostsBlockItems, NvidiaTelemetryHosts.OptionalDomains, value,
                    "GeForce Experience / NVIDIA App domains"))
            {
                OnPropertyChanged();
                return;
            }
            OnPropertyChanged();
        }
    }

    private bool EnsureElevatedForHosts()
    {
        if (GameStateGuard.IsElevated)
            return true;
        if (Views.ThemedMessageDialog.Confirm(
                "Changing the Windows hosts file requires administrator rights.\n\nRestart Open NVIDIA App as administrator now?",
                "Administrator required",
                "Restart"))
        {
            RestartElevated();
        }
        return false;
    }

    private bool ApplyHostsGroupSelection(
        ObservableCollection<HostsBlockItem> items,
        IReadOnlyList<string> groupDomains,
        bool blocked,
        string label)
    {
        try
        {
            var selected = new HashSet<string>(
                NvidiaTelemetryHosts.ReadBlockedDomains(), StringComparer.OrdinalIgnoreCase);
            foreach (string domain in groupDomains)
                selected.Remove(domain);
            if (blocked)
            {
                foreach (HostsBlockItem item in items)
                {
                    if (item.CanBlock)
                        selected.Add(item.Domain);
                }
            }
            if (AutoCheckDrivers)
            {
                foreach (string lookupDomain in NvidiaTelemetryHosts.DriverLookupDomains)
                    selected.Remove(lookupDomain);
            }
            NvidiaTelemetryHosts.Save(selected);
            foreach (HostsBlockItem item in items)
                item.SetState(blocked && item.CanBlock, item.CanBlock);
            HostsBlockStatus = blocked
                ? $"Blocked all available {label}."
                : $"Unblocked all {label}.";
            StatusText = HostsBlockStatus;
            RefreshSelectAllStates();
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            HostsBlockStatus = $"Could not update the hosts file: {ex.Message}";
            Views.ThemedMessageDialog.ShowWarning(
                "Could not update the Windows hosts file.\n\n" + ex.Message,
                "Block NVIDIA driver telemetry");
            return false;
        }
    }

    private void RefreshSelectAllStates()
    {
        _selectAllCoreHosts = HostsBlockItems.Any(i => i.CanBlock)
            && HostsBlockItems.Where(i => i.CanBlock).All(i => i.IsBlocked);
        _selectAllOptionalHosts = OptionalHostsBlockItems.Any(i => i.CanBlock)
            && OptionalHostsBlockItems.Where(i => i.CanBlock).All(i => i.IsBlocked);
        OnPropertyChanged(nameof(SelectAllCoreHosts));
        OnPropertyChanged(nameof(SelectAllOptionalHosts));
    }

    private bool ApplyHostsDomainToggle(string domain, bool blocked)
    {
        if (AutoCheckDrivers && NvidiaTelemetryHosts.IsDriverLookupDomain(domain))
            return false;

        if (!EnsureElevatedForHosts())
            return false;

        try
        {
            var selected = new HashSet<string>(
                NvidiaTelemetryHosts.ReadBlockedDomains(), StringComparer.OrdinalIgnoreCase);
            if (blocked)
                selected.Add(domain);
            else
                selected.Remove(domain);
            if (AutoCheckDrivers)
            {
                foreach (string lookupDomain in NvidiaTelemetryHosts.DriverLookupDomains)
                    selected.Remove(lookupDomain);
            }
            NvidiaTelemetryHosts.Save(selected);
            HostsBlockStatus = blocked
                ? $"Blocked {domain} in the hosts file."
                : $"Unblocked {domain} in the hosts file.";
            StatusText = HostsBlockStatus;
            RefreshSelectAllStates();
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            HostsBlockStatus = $"Could not update the hosts file: {ex.Message}";
            Views.ThemedMessageDialog.ShowWarning(
                "Could not update the Windows hosts file.\n\n" + ex.Message,
                "Block NVIDIA driver telemetry");
            return false;
        }
    }

    private void SyncDriverLookupBlockItems(bool driverChecksEnabled)
    {
        if (!driverChecksEnabled)
        {
            foreach (HostsBlockItem item in HostsBlockItems)
            {
                if (NvidiaTelemetryHosts.IsDriverLookupDomain(item.Domain))
                    item.SetState(item.IsBlocked, canBlock: true);
            }
            return;
        }

        var selected = new HashSet<string>(
            NvidiaTelemetryHosts.ReadBlockedDomains(), StringComparer.OrdinalIgnoreCase);
        bool hadLookup = NvidiaTelemetryHosts.DriverLookupDomains.Any(selected.Contains);
        if (!hadLookup)
        {
            foreach (HostsBlockItem item in HostsBlockItems)
            {
                if (NvidiaTelemetryHosts.IsDriverLookupDomain(item.Domain))
                    item.SetState(false, canBlock: false);
            }
            return;
        }

        if (!GameStateGuard.IsElevated)
        {
            foreach (HostsBlockItem item in HostsBlockItems)
            {
                if (NvidiaTelemetryHosts.IsDriverLookupDomain(item.Domain))
                    item.SetState(item.IsBlocked, canBlock: false);
            }
            HostsBlockStatus = "Driver check domains are still blocked in the hosts file; restart as administrator to remove them.";
            return;
        }

        try
        {
            foreach (string lookupDomain in NvidiaTelemetryHosts.DriverLookupDomains)
                selected.Remove(lookupDomain);
            NvidiaTelemetryHosts.Save(selected);
            foreach (HostsBlockItem item in HostsBlockItems)
            {
                if (NvidiaTelemetryHosts.IsDriverLookupDomain(item.Domain))
                    item.SetState(false, canBlock: false);
            }
            HostsBlockStatus = "Driver check domains were unchecked because automatic driver checks are enabled.";
            StatusText = HostsBlockStatus;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            HostsBlockStatus = $"Could not remove driver check domains from the hosts file: {ex.Message}";
            Views.ThemedMessageDialog.ShowWarning(
                "Automatic driver checks are enabled, but the driver check domains could not be removed from the hosts file.\n\n" + ex.Message,
                "Block NVIDIA driver telemetry");
        }
    }
    private readonly List<string> _extraRoots = new();
    private readonly HashSet<string> _hidden = HiddenPrograms.Load();
    private readonly List<SettingRow> _trackedSettings = new();
    private IProfileTarget? _currentTarget;
    private int _selectedTab = TabGames;

    private string _searchText = string.Empty;
    private string _gameSearchText = string.Empty;
    private string _settingsFilter = string.Empty;
    private bool _showLegacySettings;
    private SettingsViewMode _settingsViewMode = SettingsViewMode.Default;
    private string _settingsCountText = string.Empty;
    private bool _showAllMatches;
    private bool _showHidden;
    private bool _includeProgramFiles;
    private bool _isScanningPrograms;
    private ProfileListItem? _selectedProfile;
    private GameListItem? _selectedGame;
    private bool _isBusy;
    private string _driverSummary = "Loading NVAPI...";
    private string _elevationSummary = string.Empty;
    private string _statusText = "Starting...";
    private string _profileCountText = string.Empty;
    private string _gamesCountText = string.Empty;
    private bool _showElevateButton;
    private bool _isElevated;
    private string _hostsBlockStatus = string.Empty;
    private bool _selectAllCoreHosts;
    private bool _selectAllOptionalHosts;
    private bool _rtxHdrExpanded = ThemeManager.RtxHdrExpanded;
    private bool _dynamicVibranceExpanded = ThemeManager.DynamicVibranceExpanded;
    private bool _classicFiltersExpanded = ThemeManager.ClassicFiltersExpanded;

    private int _hdrModeIndex;
    private uint _hdrDriverFlagsRaw;
    private HdrDriverFlagsOption? _selectedHdrDriverFlagsOption;
    private bool _hdrAllow;
    private bool _windowsHdrSupported;
    private bool _windowsHdrEnabled;
    private bool _windowsHdrBusy;
    private bool _rtxHdrUnlockEnabled;
    private bool _rtxHdrUnlockBusy;
    private bool _rtxHdrUnlockSourceAvailable;
    private bool _experimentalFeatures = ThemeManager.ExperimentalFeatures;
    private bool _checkForUpdates = ThemeManager.CheckForUpdates;
    private bool _startWithWindows = StartupRegistration.IsEnabled();
    private string _startWithWindowsNote = StartupRegistration.IsEnabled()
        ? "Registered for the current user under HKCU\\...\\Run; no administrator rights required."
        : "Adds the current nvoc-gui.exe to your user startup under HKCU\\...\\Run; no administrator rights required.";
    private bool _isCheckingForUpdates;
    private int _updateCheckIntervalHours = ThemeManager.UpdateCheckIntervalHours;
    private string _updateStatusText = string.Empty;
    private string _lastCheckedText = ThemeManager.LastUpdateCheckUtc is { } lastCheck
        ? $"Last checked: {lastCheck.ToLocalTime():yyyy-MM-dd HH:mm}"
        : "Last checked: never";
    private string? _updateReleaseUrl;
    private bool _updateAvailable;
    private AppUpdateNotificationInfo? _latestAppUpdate;
    private string? _notifiedAppUpdateVersion;
    private int _trayBehavior = ThemeManager.TrayBehavior;
    private bool _isCheckingDrivers;
    private bool _isRestartingDriver;
    private string _driverRestartStatus = string.Empty;
    private bool _driversLoaded;
    private bool _driverStudio;
    private bool _autoCheckDrivers = ThemeManager.AutoCheckDrivers;
    private int _driverCheckIntervalHours = ThemeManager.DriverCheckIntervalHours;
    private string? _notifiedDriverVersion;
    private string _driverGpuText = "Detecting GPU…";
    private string _driverInstalledText = "—";
    private string _driverLatestName = string.Empty;
    private string _driverLatestMeta = string.Empty;
    private string _driverCheckStatus = "Not checked yet.";
    private string? _driverDownloadUrl;
    private string? _driverDetailsUrl;
    private string _overlayHotkeyLabel = ThemeManager.OverlayHotkey;
    private string _overlayHotkeyStatus = string.Empty;
    private string? _unlockGpuName;
    private string? _unlockDriverVersion;
    private string? _unlockComputeCapability;
    private string _rtxHdrUnlockDetectionText = "Detecting GPU and driver...";
    private string _rtxHdrUnlockInstructions = string.Empty;
    private bool _gameLaunchBusy;
    private bool _autoSelectGame = ThemeManager.AutoSelectGame;
    private string? _autoConnectKey;
    private bool _gameFilters;
    private double _peakBrightness = 1000;
    private double _middleGrey = 50;
    private double _contrast = 25;
    private double _saturation = -25;
    private bool _dvEnabled;
    private double _dvIntensity = 50;
    private double _dvSaturation = 50;

    private bool _allowDirty;
    private bool _hdrFlagsDirty;
    private bool _gameFiltersDirty;
    private bool _peakDirty;
    private bool _middleDirty;
    private bool _contrastDirty;
    private bool _saturationDirty;
    private bool _dvEnabledDirty;
    private bool _dvIntensityDirty;
    private bool _dvSaturationDirty;

    public MainViewModel()
    {
        Profiles = new ObservableCollection<ProfileListItem>();
        ProfilesView = CollectionViewSource.GetDefaultView(Profiles);
        ProfilesView.Filter = item =>
            item is ProfileListItem profile
            && (string.IsNullOrWhiteSpace(SearchText)
                || profile.Name.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));

        Games = new ObservableCollection<GameListItem>();
        LiveFilters.ConnectionToggled += OnLiveFiltersToggled;
        GamesView = CollectionViewSource.GetDefaultView(Games);

        HostsBlockItems = new ObservableCollection<HostsBlockItem>();
        OptionalHostsBlockItems = new ObservableCollection<HostsBlockItem>();
        var blockedDomains = new HashSet<string>(
            NvidiaTelemetryHosts.ReadBlockedDomains(), StringComparer.OrdinalIgnoreCase);
        if (_autoCheckDrivers && blockedDomains.Any(NvidiaTelemetryHosts.IsDriverLookupDomain))
        {
            foreach (string lookupDomain in NvidiaTelemetryHosts.DriverLookupDomains)
                blockedDomains.Remove(lookupDomain);
            try
            {
                NvidiaTelemetryHosts.Save(blockedDomains);
                HostsBlockStatus = "Driver check domains removed from the hosts block because automatic driver checks are enabled.";
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                HostsBlockStatus = $"Could not remove driver check domains from the hosts block: {ex.Message}";
            }
        }
        foreach (string domain in NvidiaTelemetryHosts.CoreDomains)
        {
            bool canBlock = !(_autoCheckDrivers && NvidiaTelemetryHosts.IsDriverLookupDomain(domain));
            HostsBlockItems.Add(new HostsBlockItem(
                domain, blockedDomains.Contains(domain), canBlock,
                NvidiaTelemetryHosts.GetDomainInfo(domain), ApplyHostsDomainToggle));
        }
        foreach (string domain in NvidiaTelemetryHosts.OptionalDomains)
        {
            OptionalHostsBlockItems.Add(new HostsBlockItem(
                domain, blockedDomains.Contains(domain), canBlock: true,
                NvidiaTelemetryHosts.GetDomainInfo(domain), ApplyHostsDomainToggle));
        }
        RefreshSelectAllStates();
        GamesView.Filter = item =>
            item is GameListItem game
            && (ShowHidden || !game.IsHidden)
            && (ShowAllMatches || game.IsStrongMatch)
            && (string.IsNullOrWhiteSpace(GameSearchText)
                || game.Title.Contains(GameSearchText.Trim(), StringComparison.OrdinalIgnoreCase)
                || game.ExeName.Contains(GameSearchText.Trim(), StringComparison.OrdinalIgnoreCase)
                || game.ProfileName.Contains(GameSearchText.Trim(), StringComparison.OrdinalIgnoreCase));

        DiscoveredSettings = new ObservableCollection<DiscoveredSetting>();
        ProfileSettings = new ObservableCollection<SettingRow>();
        SettingsView = CollectionViewSource.GetDefaultView(ProfileSettings);
        SettingsView.Filter = item =>
            item is SettingRow row
            && (SettingsViewMode != SettingsViewMode.Default || ShowLegacySettings || !row.IsLegacy)
            && (string.IsNullOrWhiteSpace(SettingsFilter)
                || row.Name.Contains(SettingsFilter.Trim(), StringComparison.OrdinalIgnoreCase)
                || row.HexId.Contains(SettingsFilter.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public ObservableCollection<ProfileListItem> Profiles { get; }
    public ICollectionView ProfilesView { get; }
    public ObservableCollection<GameListItem> Games { get; }
    public ICollectionView GamesView { get; }
    public ObservableCollection<HostsBlockItem> HostsBlockItems { get; }
    public ObservableCollection<HostsBlockItem> OptionalHostsBlockItems { get; }
    public ObservableCollection<DiscoveredSetting> DiscoveredSettings { get; }
    public ObservableCollection<SettingRow> ProfileSettings { get; }
    public ICollectionView SettingsView { get; }

    /// <summary>Live in-game filter stack driven through NvCamera AnselIpc (Classic filters panel).</summary>
    public LiveFiltersViewModel LiveFilters { get; } = new();

    public string[] HdrModes { get; } = { "Off", "Driver", "Overlay" };

    /// <summary>RTX HDR driver-flags (debanding) choices; grows with a "Custom (0xNN)" entry for unknown stored values.</summary>
    public ObservableCollection<HdrDriverFlagsOption> HdrDriverFlagsOptions { get; } = new(KnownHdrDriverFlagsOptions);

    public string[] Themes { get; } = { ThemeManager.Dark, ThemeManager.Light };

    private string _selectedTheme = ThemeManager.Current;

    public string SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (!Set(ref _selectedTheme, value))
                return;
            ThemeManager.Apply(value);
            ThemeManager.Save();
        }
    }

    public string VersionText { get; } =
        typeof(MainViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "0.1.0";

    public string OptionsVersionText => $"nvoc {VersionText} · MIT · no NVIDIA App required";

    /// <summary>Active overlay hotkey label shown in Options.</summary>
    public string OverlayHotkeyLabel => _overlayHotkeyLabel;

    /// <summary>Active overlay hotkey status / capture hint shown in Options.</summary>
    public string OverlayHotkeyStatus => _overlayHotkeyStatus;

    /// <summary>Updates the Options overlay hotkey state from the window that owns the registration.</summary>
    public void SetOverlayHotkeyState(string label, string status)
    {
        _overlayHotkeyLabel = label;
        _overlayHotkeyStatus = status;
        OnPropertyChanged(nameof(OverlayHotkeyLabel));
        OnPropertyChanged(nameof(OverlayHotkeyStatus));
    }

    /// <summary>Driver type choices for the NVIDIA driver lookup.</summary>
    public DriverTypeOption[] DriverTypeOptions { get; } =
    {
        new(false, "Game Ready Driver"),
        new(true, "Studio Driver"),
    };

    /// <summary>Automatic anonymous NVIDIA driver-update checks (default on).</summary>
    public bool AutoCheckDrivers
    {
        get => _autoCheckDrivers;
        set
        {
            if (!Set(ref _autoCheckDrivers, value))
                return;
            ThemeManager.SetAutoCheckDrivers(value);
            SyncDriverLookupBlockItems(value);
            RefreshSelectAllStates();
            if (value)
                _ = CheckDriversOnStartupAsync();
        }
    }

    /// <summary>Automatic driver-check interval selection (hours).</summary>
    public int DriverCheckIntervalHours
    {
        get => _driverCheckIntervalHours;
        set
        {
            value = value is >= 1 and <= 168 ? value : 6;
            if (!Set(ref _driverCheckIntervalHours, value))
                return;
            ThemeManager.SetDriverCheckIntervalHours(value);
            if (AutoCheckDrivers)
                _ = CheckDriversOnStartupAsync();
        }
    }

    /// <summary>Raised after an automatic check finds a newer NVIDIA driver (title, message).</summary>
    public event Action<string, string>? DriverUpdateNotification;

    /// <summary>Raised after an automatic check finds a newer Open NVIDIA App release.</summary>
    public event Action<AppUpdateNotificationInfo>? AppUpdateNotification;

    /// <summary>Selected driver type (Game Ready or Studio).</summary>
    public DriverTypeOption SelectedDriverTypeOption
    {
        get => DriverTypeOptions[_driverStudio ? 1 : 0];
        set
        {
            bool studio = value is not null && value.Studio;
            if (_driverStudio == studio)
                return;
            _driverStudio = studio;
            OnPropertyChanged(nameof(SelectedDriverTypeOption));
            _driversLoaded = false;
            if (_selectedTab == TabDrivers)
                _ = CheckDriversAsync();
        }
    }

    public bool IsCheckingDrivers
    {
        get => _isCheckingDrivers;
        private set
        {
            if (!Set(ref _isCheckingDrivers, value))
                return;
            OnPropertyChanged(nameof(IsNotCheckingDrivers));
        }
    }

    public bool IsNotCheckingDrivers => !_isCheckingDrivers;

    public bool IsRestartingDriver
    {
        get => _isRestartingDriver;
        private set
        {
            if (!Set(ref _isRestartingDriver, value))
                return;
            OnPropertyChanged(nameof(IsNotRestartingDriver));
        }
    }

    public bool IsNotRestartingDriver => !_isRestartingDriver;

    public string DriverRestartStatus
    {
        get => _driverRestartStatus;
        private set
        {
            if (!Set(ref _driverRestartStatus, value))
                return;
            OnPropertyChanged(nameof(DriverRestartStatusVisibility));
        }
    }

    public Visibility DriverRestartStatusVisibility =>
        string.IsNullOrEmpty(_driverRestartStatus) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// Runs nvidia-smi -r elevated to reset the NVIDIA GPU driver. The UAC
    /// prompt is the elevation indicator; cancelling it is reported inline.
    /// </summary>
    public async Task RestartDriverAsync()
    {
        if (IsRestartingDriver)
            return;

        IsRestartingDriver = true;
        DriverRestartStatus = "Restarting the NVIDIA driver...";
        try
        {
            ProcessStartInfo startInfo = NvidiaDriverRestart.CreateStartInfo();
            using Process? process = Process.Start(startInfo);
            if (process is null)
                throw new InvalidOperationException("nvidia-smi did not start.");
            await process.WaitForExitAsync();
            DriverRestartStatus = process.ExitCode == 0
                ? "NVIDIA driver restarted."
                : $"Driver restart failed (nvidia-smi exit code {process.ExitCode}).";
        }
        catch (Exception ex) when (NvidiaDriverRestart.IsUserCancelled(ex))
        {
            DriverRestartStatus = "Driver restart cancelled.";
        }
        catch (Exception ex)
        {
            DriverRestartStatus = $"Driver restart failed: {ex.Message}";
        }
        finally
        {
            IsRestartingDriver = false;
        }
    }

    public string DriverGpuText
    {
        get => _driverGpuText;
        private set => Set(ref _driverGpuText, value);
    }

    public string DriverInstalledText
    {
        get => _driverInstalledText;
        private set => Set(ref _driverInstalledText, value);
    }

    public string DriverLatestName
    {
        get => _driverLatestName;
        private set => Set(ref _driverLatestName, value);
    }

    public string DriverLatestMeta
    {
        get => _driverLatestMeta;
        private set => Set(ref _driverLatestMeta, value);
    }

    public string DriverCheckStatus
    {
        get => _driverCheckStatus;
        private set => Set(ref _driverCheckStatus, value);
    }

    public string? DriverDownloadUrl => _driverDownloadUrl;

    public string? DriverDetailsUrl => _driverDetailsUrl;

    public Visibility DriverDownloadVisibility =>
        string.IsNullOrWhiteSpace(_driverDownloadUrl) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility DriverDetailsVisibility =>
        string.IsNullOrWhiteSpace(_driverDetailsUrl) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// Startup/timer entry point: queries NVIDIA's public driver service only
    /// when auto-check is enabled and the chosen interval has elapsed.
    /// </summary>
    public async Task CheckDriversOnStartupAsync()
    {
        if (!AutoCheckDrivers || IsCheckingDrivers)
            return;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (ThemeManager.LastDriverCheckUtc is { } last
            && now - last < TimeSpan.FromHours(DriverCheckIntervalHours))
            return;
        await CheckDriversAsync(isAuto: true);
    }

    /// <summary>Queries the installed GPU/driver and NVIDIA's public GFWSL driver endpoint.</summary>
    public async Task CheckDriversAsync(bool isAuto = false)
    {
        if (IsCheckingDrivers)
            return;

        IsCheckingDrivers = true;
        DriverCheckStatus = "Checking NVIDIA driver service…";
        bool studio = _driverStudio;
        try
        {
            (DriverDeviceInfo device, DriverFeedResult result) = await Task.Run(async () =>
            {
                DriverDeviceInfo detected = DriverFeed.DetectDevice();
                DriverFeedResult feed = await DriverFeed.CheckLatestAsync(detected, studio).ConfigureAwait(false);
                return (detected, feed);
            });

            DriverGpuText = string.IsNullOrWhiteSpace(device.GpuName) ? "Not detected" : device.GpuName!;
            DriverInstalledText = string.IsNullOrWhiteSpace(device.InstalledDriverVersion)
                ? "Not detected"
                : device.InstalledDriverVersion!;
            if (!result.Success || result.Driver is not { } driver)
            {
                _driverDownloadUrl = null;
                _driverDetailsUrl = null;
                DriverLatestName = "Latest driver unavailable";
                DriverLatestMeta = string.Empty;
                DriverCheckStatus = $"Check failed: {result.Error ?? "unknown error"}";
            }
            else
            {
                _driversLoaded = true;
                _driverDownloadUrl = driver.DownloadUrl;
                _driverDetailsUrl = driver.DetailsUrl;
                DriverLatestName = driver.Name;
                var meta = new List<string> { $"Version {driver.Version}" };
                if (driver.Released is { } released)
                    meta.Add($"Released {released.UtcDateTime:yyyy-MM-dd}");
                if (driver.IsWhql)
                    meta.Add("WHQL");
                if (driver.IsBeta)
                    meta.Add("Beta");
                DriverLatestMeta = string.Join(" · ", meta);
                string installed = string.IsNullOrWhiteSpace(device.InstalledDriverVersion)
                    ? "unknown"
                    : device.InstalledDriverVersion!;
                DriverCheckStatus = result.UpdateAvailable
                    ? $"Update available: {driver.Version} (installed {installed})"
                    : $"Up to date: {installed}";
                if (isAuto && result.UpdateAvailable
                    && !string.Equals(_notifiedDriverVersion, driver.Version, StringComparison.OrdinalIgnoreCase))
                {
                    _notifiedDriverVersion = driver.Version;
                    DriverUpdateNotification?.Invoke(
                        "NVIDIA driver update available",
                        $"{driver.Name} {driver.Version} is available (installed {installed}).");
                }
            }
        }
        catch (Exception ex)
        {
            _driverDownloadUrl = null;
            _driverDetailsUrl = null;
            DriverCheckStatus = $"Check failed: {ex.Message}";
        }
        finally
        {
            ThemeManager.SetLastDriverCheckUtc(DateTimeOffset.UtcNow);
            OnPropertyChanged(nameof(DriverDownloadUrl));
            OnPropertyChanged(nameof(DriverDownloadVisibility));
            OnPropertyChanged(nameof(DriverDetailsUrl));
            OnPropertyChanged(nameof(DriverDetailsVisibility));
            IsCheckingDrivers = false;
        }
    }

    /// <summary>Minimize / close options matching the top-bar tray-cycle button and persisted setting.</summary>
    public TrayBehaviorOption[] TrayBehaviorOptions { get; } =
    {
        new(1, "1 · Normal"),
        new(2, "2 · Minimize to tray"),
        new(3, "3 · Exit to tray"),
    };

    /// <summary>Available automatic update-check intervals.</summary>
    public UpdateIntervalOption[] UpdateIntervalOptions { get; } =
    {
        new(1, "Every hour"),
        new(3, "Every 3 hours"),
        new(6, "Every 6 hours"),
        new(12, "Every 12 hours"),
        new(24, "Every 24 hours"),
    };

    /// <summary>
    /// Shared with the top-bar tray button: 1 = minimize to tray only,
    /// 2 = close to tray, 3 = normal. Persisted in gui-settings.json.
    /// </summary>
    public int TrayBehavior
    {
        get => _trayBehavior;
        set
        {
            value = value is >= 1 and <= 3 ? value : 1;
            if (!Set(ref _trayBehavior, value))
                return;
            ThemeManager.SetTrayBehavior(value);
        }
    }

    /// <summary>Options: automatic anonymous GitHub release checks (persisted, at most every 3 hours).</summary>
    public bool CheckForUpdates
    {
        get => _checkForUpdates;
        set
        {
            if (!Set(ref _checkForUpdates, value))
                return;
            ThemeManager.SetCheckForUpdates(value);
            if (value)
                _ = CheckForUpdatesOnStartupAsync();
        }
    }

    public bool IsCheckingForUpdates
    {
        get => _isCheckingForUpdates;
        private set
        {
            if (!Set(ref _isCheckingForUpdates, value))
                return;
            OnPropertyChanged(nameof(IsNotCheckingForUpdates));
        }
    }

    public bool IsNotCheckingForUpdates => !_isCheckingForUpdates;

    public int UpdateCheckIntervalHours
    {
        get => _updateCheckIntervalHours;
        set
        {
            value = value is >= 1 and <= 168 ? value : 3;
            if (!Set(ref _updateCheckIntervalHours, value))
                return;
            ThemeManager.SetUpdateCheckIntervalHours(value);
            if (CheckForUpdates)
                _ = CheckForUpdatesOnStartupAsync();
        }
    }

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set
        {
            if (!Set(ref _updateStatusText, value))
                return;
            OnPropertyChanged(nameof(UpdateStatusVisibility));
        }
    }

    public Visibility UpdateStatusVisibility =>
        string.IsNullOrWhiteSpace(_updateStatusText) ? Visibility.Collapsed : Visibility.Visible;

    public string LastCheckedText
    {
        get => _lastCheckedText;
        private set => Set(ref _lastCheckedText, value);
    }

    public string? UpdateReleaseUrl => _updateReleaseUrl;

    public Visibility UpdateReleaseVisibility =>
        string.IsNullOrWhiteSpace(_updateReleaseUrl) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Latest detected app update payload (for reopening the in-app card from Options).</summary>
    public AppUpdateNotificationInfo? LatestAppUpdate => _latestAppUpdate;

    public Visibility UpdateDetailsVisibility =>
        _updateAvailable && _latestAppUpdate is not null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Options: per-user Start with Windows registration (HKCU Run).</summary>
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (_startWithWindows == value)
                return;
            try
            {
                StartupRegistration.SetEnabled(value);
                _startWithWindows = value;
                _startWithWindowsNote = value
                    ? "Registered for the current user under HKCU\\...\\Run; no administrator rights required."
                    : "Adds the current nvoc-gui.exe to your user startup under HKCU\\...\\Run; no administrator rights required.";
            }
            catch (Exception ex)
            {
                _startWithWindows = StartupRegistration.IsEnabled();
                _startWithWindowsNote = $"Could not update Start with Windows: {ex.Message}";
            }

            OnPropertyChanged(nameof(StartWithWindows));
            OnPropertyChanged(nameof(StartWithWindowsNote));
        }
    }

    public string StartWithWindowsNote
    {
        get => _startWithWindowsNote;
        private set => Set(ref _startWithWindowsNote, value);
    }

    private bool _noSplashScreen = ThemeManager.NoSplashScreen;

    /// <summary>Options > Startup: skip the splash window when nvoc-gui launches.</summary>
    public bool NoSplashScreen
    {
        get => _noSplashScreen;
        set
        {
            if (!Set(ref _noSplashScreen, value))
                return;
            ThemeManager.SetNoSplashScreen(value);
        }
    }

    private bool _startMinimized = ThemeManager.StartMinimized;

    /// <summary>Start hidden in the notification area.</summary>
    public bool StartMinimized
    {
        get => _startMinimized;
        set
        {
            if (!Set(ref _startMinimized, value))
                return;
            ThemeManager.SetStartMinimized(value);
        }
    }

    private string _startMenuShortcutStatus = StartMenuShortcut.Exists()
        ? $"Start Menu shortcut exists: {StartMenuShortcut.ShortcutPath}"
        : "Creates a shortcut to Open NVIDIA App in your Start Menu.";

    public string StartMenuShortcutStatus
    {
        get => _startMenuShortcutStatus;
        private set => Set(ref _startMenuShortcutStatus, value);
    }

    private bool _nvToppsPluginEnabled = !NvToppsPlugin.IsDisabled();
    private bool OfferEnableNvToppsIfDisabled(string context)
    {
        if (!NvToppsPlugin.IsDisabled())
            return false;

        string message =
            context + "\n\n" +
            "NVIDIA's _nvtopps plugin is disabled. Open NVIDIA App requires it for live RTX HDR and RTX Dynamic Vibrance; without it those live calls fail with NVAPI status -132.\n\n" +
            "Enable it now? The Display Container restarts and the display may briefly flicker.";
        if (!GameStateGuard.IsElevated)
        {
            if (Views.ThemedMessageDialog.Confirm(
                    message + "\n\nAdministrator rights are required. Restart Open NVIDIA App as administrator now?",
                    "NVIDIA _nvtopps plugin required",
                    "Restart"))
            {
                RestartElevated();
            }

            return false;
        }

        if (!Views.ThemedMessageDialog.Confirm(message, "NVIDIA _nvtopps plugin required", "Enable"))
            return false;

        try
        {
            NvToppsPlugin.SetDisabled(false);
            _nvToppsPluginEnabled = true;
            _lastRealtimeSignature = string.Empty;
            OnPropertyChanged(nameof(NvToppsPluginEnabled));
            StatusText = "NVIDIA _nvtopps plugin enabled; live RTX HDR / Dynamic Vibrance applied.";
            ApplyRealtimeGraphics();
            return true;
        }
        catch (Exception ex)
        {
            OnPropertyChanged(nameof(NvToppsPluginEnabled));
            Views.ThemedMessageDialog.ShowWarning(ex.Message, "NVIDIA _nvtopps plugin");
            return false;
        }
    }

    /// <summary>Options: whether NVIDIA's _nvtopps plugin is loaded (DisableLoad=0).</summary>
    public bool NvToppsPluginEnabled
    {
        get => _nvToppsPluginEnabled;
        set
        {
            if (_nvToppsPluginEnabled == value)
                return;

            if (!GameStateGuard.IsElevated)
            {
                OnPropertyChanged(nameof(NvToppsPluginEnabled));
                if (Views.ThemedMessageDialog.Confirm(
                        "Changing the NVIDIA _nvtopps plugin requires administrator rights.\n\nRestart Open NVIDIA App as administrator now?",
                        "Administrator required",
                        "Restart"))
                {
                    RestartElevated();
                }

                return;
            }

            try
            {
                NvToppsPlugin.SetDisabled(!value);
                _nvToppsPluginEnabled = value;
                _lastRealtimeSignature = string.Empty;
                OnPropertyChanged(nameof(NvToppsPluginEnabled));
                StatusText = value
                    ? "NVIDIA _nvtopps plugin enabled; live RTX HDR / Dynamic Vibrance available."
                    : "NVIDIA _nvtopps plugin disabled; live RTX HDR / Dynamic Vibrance will fail (NVAPI -132) on the next game launch.";
                if (value)
                    ApplyRealtimeGraphics();
            }
            catch (Exception ex)
            {
                OnPropertyChanged(nameof(NvToppsPluginEnabled));
                Views.ThemedMessageDialog.ShowWarning(ex.Message, "NVIDIA _nvtopps plugin");
            }
        }
    }

    /// <summary>Creates or replaces the current user's Start Menu shortcut.</summary>
    public void CreateStartMenuShortcut()
    {
        try
        {
            string path = StartMenuShortcut.Create();
            StartMenuShortcutStatus = $"Start Menu shortcut created: {path}";
        }
        catch (Exception ex)
        {
            StartMenuShortcutStatus = $"Could not create Start Menu shortcut: {ex.Message}";
            Views.ThemedMessageDialog.ShowWarning(ex.Message, "Create Start Menu shortcut failed");
        }
    }

    /// <summary>
    /// Startup/timer entry point: checks GitHub releases only when enabled and
    /// the last completed check is at least 3 hours old.
    /// </summary>
    public async Task CheckForUpdatesOnStartupAsync()
    {
        if (!CheckForUpdates || IsCheckingForUpdates)
            return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        TimeSpan interval = TimeSpan.FromHours(UpdateCheckIntervalHours);
        if (ThemeManager.LastUpdateCheckUtc is { } last && now - last < interval)
            return;

        await RunUpdateCheckAsync(isAuto: true);
    }

    /// <summary>Manual Check now: ignores the 3-hour throttle and the automatic toggle.</summary>
    public async Task CheckForUpdatesNowAsync()
    {
        if (IsCheckingForUpdates)
            return;
        await RunUpdateCheckAsync();
    }

    private AppUpdateNotificationInfo CreateAppUpdateInfo(ReleaseInfo release)
    {
        string installed = UpdateChecker.MajorMinorPatch(VersionText);
        string meta = string.IsNullOrWhiteSpace(release.Name) ? release.Tag : release.Name!.Trim();
        if (!meta.Contains(release.Tag, StringComparison.OrdinalIgnoreCase))
            meta += $" · {release.Tag}";
        string changelog = string.IsNullOrWhiteSpace(release.Body)
            ? "No release notes were published for this version."
            : release.Body!.Trim();
        return new AppUpdateNotificationInfo(
            "Open NVIDIA App update available",
            $"Version {release.Version} is available. You are on {installed}.",
            meta,
            release.Url,
            changelog);
    }

    private async Task RunUpdateCheckAsync(bool isAuto = false)
    {
        IsCheckingForUpdates = true;
        UpdateStatusText = "Checking…";
        try
        {
            UpdateCheckResult result = await UpdateChecker.CheckLatestAsync(VersionText);
            DateTimeOffset checkedAt = DateTimeOffset.UtcNow;
            ThemeManager.SetLastUpdateCheckUtc(checkedAt);
            LastCheckedText = $"Last checked: {checkedAt.ToLocalTime():yyyy-MM-dd HH:mm}";
            if (!result.Success)
            {
                _updateReleaseUrl = null;
                _updateAvailable = false;
                _latestAppUpdate = null;
                UpdateStatusText = $"Check failed: {result.Error ?? "unknown error"}";
            }
            else if (result.Release is { } release)
            {
                _updateReleaseUrl = release.Url;
                _updateAvailable = result.UpdateAvailable;
                UpdateStatusText = result.UpdateAvailable
                    ? $"Update available: {release.Tag}"
                    : $"Up to date: {release.Tag}";
                if (result.UpdateAvailable)
                {
                    _latestAppUpdate = CreateAppUpdateInfo(release);
                    if (isAuto
                        && !string.Equals(_notifiedAppUpdateVersion, release.Version, StringComparison.OrdinalIgnoreCase))
                    {
                        _notifiedAppUpdateVersion = release.Version;
                        AppUpdateNotification?.Invoke(_latestAppUpdate);
                    }
                }
                else
                {
                    _latestAppUpdate = null;
                }
            }
        }
        catch (Exception ex)
        {
            _updateReleaseUrl = null;
            _updateAvailable = false;
            _latestAppUpdate = null;
            UpdateStatusText = $"Check failed: {ex.Message}";
        }
        finally
        {
            OnPropertyChanged(nameof(UpdateReleaseUrl));
            OnPropertyChanged(nameof(UpdateReleaseVisibility));
            OnPropertyChanged(nameof(LatestAppUpdate));
            OnPropertyChanged(nameof(UpdateDetailsVisibility));
            IsCheckingForUpdates = false;
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value))
                return;
            ProfilesView.Refresh();
            UpdateProfileCount();
        }
    }

    public string GameSearchText
    {
        get => _gameSearchText;
        set
        {
            if (!Set(ref _gameSearchText, value))
                return;
            GamesView.Refresh();
            UpdateGamesCount();
        }
    }

    public bool ShowAllMatches
    {
        get => _showAllMatches;
        set
        {
            if (!Set(ref _showAllMatches, value))
                return;
            GamesView.Refresh();
            UpdateGamesCount();
        }
    }

    public bool ShowHidden
    {
        get => _showHidden;
        set
        {
            if (!Set(ref _showHidden, value))
                return;
            GamesView.Refresh();
            UpdateGamesCount();

            if (!value && SelectedGame is { IsHidden: true })
                SelectedGame = GamesView.Cast<GameListItem>().FirstOrDefault();
        }
    }

    public string ShowHiddenLabel => _hidden.Count > 0 ? $"Show hidden ({_hidden.Count})" : "Show hidden";

    public string SettingsFilter
    {
        get => _settingsFilter;
        set
        {
            if (!Set(ref _settingsFilter, value))
                return;
            SettingsView.Refresh();
            UpdateSettingsCount();
        }
    }

    public SettingsViewModeEntry[] SettingsViewModes { get; } =
    {
        new("Default (NVIDIA App style)", SettingsViewMode.Default),
        new("All driver settings", SettingsViewMode.All),
        new("Stored in profile", SettingsViewMode.Stored),
    };

    public SettingsViewMode SettingsViewMode
    {
        get => _settingsViewMode;
        set
        {
            if (!Set(ref _settingsViewMode, value))
                return;

            OnPropertyChanged(nameof(LegacyVisibility));
            if (_currentTarget is not null)
                _ = LoadTargetAsync(_currentTarget);
        }
    }

    public bool ShowLegacySettings
    {
        get => _showLegacySettings;
        set
        {
            if (!Set(ref _showLegacySettings, value))
                return;

            SettingsView.Refresh();
            UpdateSettingsCount();
        }
    }

    public Visibility LegacyVisibility =>
        _settingsViewMode == SettingsViewMode.Default ? Visibility.Visible : Visibility.Collapsed;

    public string SettingsCountText
    {
        get => _settingsCountText;
        private set => Set(ref _settingsCountText, value);
    }

    public int PendingSettingWrites => ProfileSettings.Count(row => row.IsDirty);

    public string ApplySettingsText =>
        PendingSettingWrites > 0 ? $"Apply settings ({PendingSettingWrites})" : "Apply settings";

    public bool CanApplySettings => !IsBusy && _currentTarget is not null && PendingSettingWrites > 0;

    public bool CanUnlockFilters => !IsBusy && _currentTarget is not null;

    /// <summary>True when driver-table or P0 edits have not been applied yet.</summary>
    public bool HasUnsavedChanges => HasPendingP0Changes || PendingSettingWrites > 0;

    /// <summary>Confirmation callback; overridable by tests to avoid a modal window.</summary>
    internal Func<string, string, string, bool> ConfirmDiscardDialog { get; set; } =
        Views.ThemedMessageDialog.Confirm;

    /// <summary>Asks before discarding pending edits; returns true when it is safe to continue.</summary>
    public bool ConfirmDiscardUnsavedChanges()
    {
        if (!HasUnsavedChanges)
            return true;
        return ConfirmDiscardDialog(
            "You have unsaved driver-setting edits. Discard them?",
            "Unsaved changes",
            "Discard");
    }

    /// <summary>Snapshot state of the Game Filters gate for the current profile.</summary>
    public bool ClassicFiltersEnabled => _hasSnapshot && RawOf(GameFiltersDef, 0) != 0;

    public string ToggleFiltersText => ClassicFiltersEnabled ? "Disable filters" : "Enable filters";

    public string ClassicFiltersStateText =>
        !_hasSnapshot ? string.Empty : ClassicFiltersEnabled ? "Enabled" : "Disabled";

    public Visibility ClassicFiltersListVisibility =>
        ClassicFiltersEnabled ? Visibility.Visible : Visibility.Collapsed;

    public IReadOnlyList<ClassicFilters.Info> ClassicFilterNames => ClassicFilters.All;

    public bool IncludeBroadScan
    {
        get => _includeProgramFiles;
        set
        {
            if (!Set(ref _includeProgramFiles, value))
                return;
            _ = ScanProgramsAsync();
        }
    }

    public bool IsScanningPrograms
    {
        get => _isScanningPrograms;
        private set
        {
            if (Set(ref _isScanningPrograms, value))
                OnPropertyChanged(nameof(IsNotScanningPrograms));
        }
    }

    public bool IsNotScanningPrograms => !_isScanningPrograms;

    public bool IsGamesTab
    {
        get => _selectedTab == TabGames;
        set
        {
            if (value)
                SetTab(TabGames);
        }
    }

    public bool IsProfilesTab
    {
        get => _selectedTab == TabProfiles;
        set
        {
            if (value)
                SetTab(TabProfiles);
        }
    }

    public bool IsGlobalTab
    {
        get => _selectedTab == TabGlobal;
        set
        {
            if (value)
                SetTab(TabGlobal);
        }
    }

    public bool IsDriversTab
    {
        get => _selectedTab == TabDrivers;
        set
        {
            if (value)
                SetTab(TabDrivers);
        }
    }

    public bool IsOptionsTab
    {
        get => _selectedTab == TabOptions;
        set
        {
            if (value)
                SetTab(TabOptions);
        }
    }

    public Visibility GamesPanelVisibility => _selectedTab == TabGames ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ProfilesPanelVisibility => _selectedTab == TabProfiles ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LeftPanelVisibility => _selectedTab is TabGames or TabProfiles ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DetailPanelVisibility => _selectedTab is TabDrivers or TabOptions ? Visibility.Collapsed : Visibility.Visible;
    public Visibility DriversPanelVisibility => _selectedTab == TabDrivers ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OptionsPanelVisibility => _selectedTab == TabOptions ? Visibility.Visible : Visibility.Collapsed;
    public int DetailColumn => _selectedTab == TabGlobal ? 0 : 1;
    public int DetailColumnSpan => _selectedTab == TabGlobal ? 2 : 1;

    public ProfileListItem? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (ReferenceEquals(_selectedProfile, value))
                return;
            if (_selectedTab == TabProfiles && !ConfirmDiscardUnsavedChanges())
            {
                OnPropertyChanged(nameof(SelectedProfile));
                return;
            }
            if (Set(ref _selectedProfile, value))
                RefreshCurrentTarget();
        }
    }

    public GameListItem? SelectedGame
    {
        get => _selectedGame;
        set
        {
            if (ReferenceEquals(_selectedGame, value))
                return;
            if (_selectedTab == TabGames && !ConfirmDiscardUnsavedChanges())
            {
                OnPropertyChanged(nameof(SelectedGame));
                return;
            }
            if (Set(ref _selectedGame, value))
                RefreshCurrentTarget();
        }
    }

    /// <summary>
    /// When checked, the Games list follows the running game: a periodic poll
    /// selects the visible game whose executable is currently running, preferring
    /// the foreground window's process and otherwise the most recently started one.
    /// </summary>
    public bool AutoSelectGame
    {
        get => _autoSelectGame;
        set
        {
            if (!Set(ref _autoSelectGame, value))
                return;
            ThemeManager.SetAutoSelectGame(value);
            if (value)
                AutoSelectRunningGame();
            else
                _autoConnectKey = null;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    /// <summary>
    /// One detection poll: finds the running Games-row match (foreground first,
    /// then most recently started). While <see cref="AutoSelectGame"/> is on it
    /// also selects that game; independently, it auto-connects Live filters for
    /// games remembered as enabled (see <see cref="ThemeManager.LiveFiltersEnabledFor"/>).
    /// Safe to call at any time.
    /// </summary>
    public void AutoSelectRunningGame()
    {
        if (Games.Count == 0)
        {
            LiveFilters.NotifyRunningGame(null);
            return;
        }

        uint foregroundPid = 0;
        IntPtr foreground = GetForegroundWindow();
        if (foreground != IntPtr.Zero)
            GetWindowThreadProcessId(foreground, out foregroundPid);

        var candidateNames = GamesView.Cast<GameListItem>()
            .Where(game => !game.IsHidden && !string.IsNullOrWhiteSpace(game.ExeName))
            .Select(game => System.IO.Path.GetFileNameWithoutExtension(game.ExeName))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var running = new List<(string ExeName, int Pid, DateTime Started, string? FileName)>();
        foreach (string candidateName in candidateNames)
        {
            System.Diagnostics.Process[] processes;
            try
            {
                processes = System.Diagnostics.Process.GetProcessesByName(candidateName);
            }
            catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
            {
                continue;
            }

            foreach (System.Diagnostics.Process process in processes)
            {
                try
                {
                    // Ignore exited zombie entries and windowless helpers/services.
                    bool exited;
                    try
                    {
                        exited = process.HasExited;
                    }
                    catch
                    {
                        exited = false;
                    }
                    if (exited)
                        continue;

                    IntPtr windowHandle;
                    try
                    {
                        windowHandle = process.MainWindowHandle;
                    }
                    catch
                    {
                        windowHandle = IntPtr.Zero;
                    }
                    if (windowHandle == IntPtr.Zero)
                        continue;

                    DateTime started;
                    try
                    {
                        started = process.StartTime;
                    }
                    catch
                    {
                        started = DateTime.MinValue;
                    }

                    string? fileName = null;
                    try
                    {
                        fileName = process.MainModule?.FileName;
                    }
                    catch
                    {
                        // Access denied for protected/elevated processes; fall back to the name match.
                    }

                    running.Add((process.ProcessName + ".exe", process.Id, started, fileName));
                }
                finally
                {
                    process.Dispose();
                }
            }
        }

        GameListItem? bestGame = null;
        int bestPid = 0;
        bool bestForeground = false;
        DateTime bestStarted = DateTime.MinValue;
        foreach (GameListItem game in GamesView.Cast<GameListItem>())
        {
            if (game.IsHidden || string.IsNullOrWhiteSpace(game.ExeName))
                continue;

            string expectedPath = game.Path ?? "";
            foreach ((string exeName, int pid, DateTime started, string? fileName) in running)
            {
                if (!string.Equals(exeName, game.ExeName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (expectedPath.Length > 0 && fileName is not null
                    && !string.Equals(fileName, expectedPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool isForeground = foregroundPid != 0 && pid == foregroundPid;
                if (bestGame is null
                    || (isForeground && !bestForeground)
                    || (isForeground == bestForeground && started > bestStarted))
                {
                    bestGame = game;
                    bestPid = pid;
                    bestForeground = isForeground;
                    bestStarted = started;
                }
            }
        }

        if (bestGame is not null && _autoSelectGame && !ReferenceEquals(SelectedGame, bestGame)
            && !HasUnsavedChanges)
            SelectedGame = bestGame;

        if (bestGame is not null)
        {
            AutoConnectLiveFilters(bestGame);
            ApplyRealtimeGraphics();
        }

        string? runningInstance = bestGame is null
            ? null
            : $"{bestGame.Path ?? bestGame.ExeName}#{bestPid}";
        LiveFilters.NotifyRunningGame(runningInstance);
    }

    /// <summary>
    /// Finds the running game process whose profile matches <paramref name="target"/>.
    /// Prefers the foreground process, otherwise the most recently started match.
    /// </summary>
    private bool TryFindRunningGameProcess(IProfileTarget target, out uint processId, out string gameTitle)
    {
        processId = 0;
        gameTitle = string.Empty;

        var candidates = Games
            .Where(game => string.Equals(game.ProfileName, target.ProfileName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (target is GameListItem current && !candidates.Contains(current))
            candidates.Add(current);
        if (candidates.Count == 0)
            return false;

        uint foregroundPid = 0;
        IntPtr foreground = GetForegroundWindow();
        if (foreground != IntPtr.Zero)
            GetWindowThreadProcessId(foreground, out foregroundPid);

        bool bestForeground = false;
        DateTime bestStarted = DateTime.MinValue;
        foreach (Process process in Process.GetProcesses())
        {
            try
            {
                string exeName = process.ProcessName + ".exe";
                GameListItem? match = candidates.FirstOrDefault(game =>
                    string.Equals(game.ExeName, exeName, StringComparison.OrdinalIgnoreCase));
                if (match is null)
                    continue;

                string? fileName = null;
                try
                {
                    fileName = process.MainModule?.FileName;
                }
                catch
                {
                    // Protected/elevated process: fall back to the executable name match.
                }

                if (!string.IsNullOrWhiteSpace(match.Path) && !string.IsNullOrWhiteSpace(fileName)
                    && !string.Equals(System.IO.Path.GetFullPath(match.Path), System.IO.Path.GetFullPath(fileName), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                DateTime started;
                try
                {
                    started = process.StartTime;
                }
                catch
                {
                    started = DateTime.MinValue;
                }

                bool isForeground = foregroundPid != 0 && (uint)process.Id == foregroundPid;
                if (processId == 0
                    || (isForeground && !bestForeground)
                    || (isForeground == bestForeground && started > bestStarted))
                {
                    processId = (uint)process.Id;
                    gameTitle = match.Title;
                    bestForeground = isForeground;
                    bestStarted = started;
                }
            }
            catch
            {
                // Skip processes that exited or cannot be inspected.
            }
            finally
            {
                process.Dispose();
            }
        }

        return processId != 0;
    }

    /// <summary>
    /// Applies the current RTX HDR (Overlay path) and Dynamic Vibrance controls to
    /// the running game process through the same private NVAPI calls NvBackend uses
    /// for the NVIDIA overlay's live sliders. No-ops when the profile has no running
    /// game or the values already match the last live application.
    /// </summary>
    private string ApplyRealtimeGraphics()
    {
        if (!_hasSnapshot || _currentTarget is null
            || !TryFindRunningGameProcess(_currentTarget, out uint processId, out string gameTitle))
        {
            return string.Empty;
        }

        bool overlayHdr = HdrModeIndex == 2;
        int peak = (int)Math.Round(PeakBrightness);
        int middle = (int)Math.Round(MiddleGrey);
        int contrast = (int)Math.Round(Contrast);
        int saturation = (int)Math.Round(Saturation);
        int dvIntensity = (int)Math.Round(DvIntensity);
        int dvSaturation = (int)Math.Round(DvSaturation);
        bool dvEnabled = DvEnabled;
        string signature = string.Join("|",
            processId, overlayHdr, peak, middle, contrast, saturation,
            dvEnabled, dvIntensity, dvSaturation, WindowsHdrEnabled);
        if (string.Equals(signature, _lastRealtimeSignature, StringComparison.Ordinal))
            return _lastRealtimeNote;

        var notes = new List<string>();
        bool appliedCleanly = true;
        try
        {
            if (overlayHdr)
            {
                if (!WindowsHdrEnabled)
                {
                    notes.Add("Windows HDR is off");
                }
                else
                {
                    int status = NvApiGraphics.ApplyTrueHdr(processId, true, peak, middle, contrast, saturation);
                    if (status == 0)
                    {
                        _liveOverlayHdrPid = processId;
                        notes.Add("RTX HDR live");
                    }
                    else
                    {
                        appliedCleanly = false;
                        notes.Add($"RTX HDR live status {status}");
                    }
                }
            }
            else if (_liveOverlayHdrPid == processId)
            {
                int status = NvApiGraphics.ApplyTrueHdr(processId, false, peak, middle, contrast, saturation);
                if (status == 0)
                {
                    _liveOverlayHdrPid = 0;
                    notes.Add("RTX HDR off");
                }
                else
                {
                    appliedCleanly = false;
                    notes.Add($"RTX HDR off status {status}");
                }
            }

            if (dvEnabled || _liveDeepDvcPid == processId)
            {
                int status = NvApiGraphics.ApplyDeepDvc(processId, dvEnabled, dvIntensity, dvSaturation);
                if (status == 0)
                {
                    _liveDeepDvcPid = dvEnabled ? processId : 0;
                    if (dvEnabled)
                        notes.Add("Dynamic Vibrance live");
                    else
                        notes.Add("Dynamic Vibrance off");
                }
                else
                {
                    appliedCleanly = false;
                    notes.Add($"Dynamic Vibrance live status {status}");
                }
            }
        }
        catch (Exception ex)
        {
            appliedCleanly = false;
            notes.Add("live apply failed: " + ex.Message);
        }

        if (appliedCleanly)
            _lastRealtimeSignature = signature;
        _lastRealtimeNote = notes.Count == 0
            ? string.Empty
            : $"Live in {gameTitle}: {string.Join(", ", notes)}.";
        return _lastRealtimeNote;
    }

    /// <summary>
    /// Arms the Live filters once per detected game when either Auto following
    /// is on or this game was last left enabled
    /// (<see cref="ThemeManager.LiveFiltersEnabledFor"/>); the armed state then
    /// connects/retries automatically via <see cref="LiveFiltersViewModel.NotifyRunningGame"/>.
    /// The attempt key is remembered so a manual Disable is not fought by polling
    /// for the same game; a newly detected game (or toggling Auto off/on) re-arms it.
    /// </summary>
    private void AutoConnectLiveFilters(GameListItem game)
    {
        string key = game.Path ?? game.ExeName;
        if (!_autoSelectGame && !ThemeManager.LiveFiltersEnabledFor(key))
            return;
        if (string.Equals(_autoConnectKey, key, StringComparison.OrdinalIgnoreCase))
            return;

        _autoConnectKey = key;
        LiveFilters.Arm();
        if (_autoSelectGame)
            ThemeManager.SetLiveFiltersEnabled(key, true);
    }

    /// <summary>
    /// Remembers manual Enable/Disable choices against the currently selected
    /// game and marks the attempt as handled so polling does not fight a manual
    /// Disable on the next tick.
    /// </summary>
    private void OnLiveFiltersToggled(bool enabled)
    {
        GameListItem? game = SelectedGame;
        if (game is null)
            return;

        string key = game.Path ?? game.ExeName;
        ThemeManager.SetLiveFiltersEnabled(key, enabled);
        _autoConnectKey = key;
    }

    public string CurrentTargetTitle => _currentTarget?.Title ?? "Select a program";
    public string CurrentTargetSubtitle =>
        _currentTarget?.Subtitle ?? "Pick a detected game, a driver profile, or the Global tab.";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value))
                return;
            OnPropertyChanged(nameof(IsNotBusy));
            OnPropertyChanged(nameof(CanReset));
            OnPropertyChanged(nameof(CanResetRtxHdr));
            OnPropertyChanged(nameof(CanResetDynamicVibrance));
            OnPropertyChanged(nameof(CanApplySettings));
            OnPropertyChanged(nameof(CanUnlockFilters));
        }
    }

    public bool IsNotBusy => !_isBusy;

    public bool IsElevated
    {
        get => _isElevated;
        private set
        {
            if (Set(ref _isElevated, value))
            {
                OnPropertyChanged(nameof(CanReset));
                OnPropertyChanged(nameof(CanResetRtxHdr));
                OnPropertyChanged(nameof(CanResetDynamicVibrance));
                OnPropertyChanged(nameof(NotElevatedVisibility));
            }
        }
    }

    public Visibility NotElevatedVisibility => _isElevated ? Visibility.Collapsed : Visibility.Visible;

    public bool CanReset => _isElevated && !_isBusy;

    /// <summary>RTX HDR reset is elevation-gated: two of its rows are driver-owned.</summary>
    public bool CanResetRtxHdr => CanReset && _currentTarget is not null && _hasSnapshot;

    /// <summary>Dynamic Vibrance rows write unelevated, so its reset needs no administrator rights.</summary>
    public bool CanResetDynamicVibrance => !_isBusy && _currentTarget is not null && _hasSnapshot;

    public string DriverSummary
    {
        get => _driverSummary;
        private set => Set(ref _driverSummary, value);
    }

    public string ElevationSummary
    {
        get => _elevationSummary;
        private set => Set(ref _elevationSummary, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public string ProfileCountText
    {
        get => _profileCountText;
        private set => Set(ref _profileCountText, value);
    }

    public string GamesCountText
    {
        get => _gamesCountText;
        private set => Set(ref _gamesCountText, value);
    }

    public bool ShowElevateButton
    {
        get => _showElevateButton;
        private set
        {
            if (Set(ref _showElevateButton, value))
                OnPropertyChanged(nameof(ElevateVisibility));
        }
    }

    public Visibility ElevateVisibility => _showElevateButton ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ProfilePanelVisibility => _currentTarget is null ? Visibility.Collapsed : Visibility.Visible;

    public int HdrModeIndex
    {
        get => _hdrModeIndex;
        set
        {
            if (!Set(ref _hdrModeIndex, value))
                return;
            OnPropertyChanged(nameof(IsDriverMode));
            OnPropertyChanged(nameof(IsOverlayMode));
            OnPropertyChanged(nameof(DriverControlsVisibility));

            if (_loading)
                return;

            _syncingHdrFlags = true;
            try
            {
                if (value == 1)
                {
                    // Entering the driver path: keep a chosen debanding value, otherwise default to 0x06.
                    if (_hdrDriverFlagsRaw == 0)
                        SelectHdrDriverFlagsRaw(0x06);
                }
                else if (value == 2)
                {
                    // The overlay path is defined by driver flags = 0x00.
                    SelectHdrDriverFlagsRaw(0x00);
                }
                else
                {
                    // Off only writes the enable row; show the stored flags value again.
                    SelectHdrDriverFlagsRaw(RawOf(HdrFlagsDef, 0));
                }
            }
            finally
            {
                _syncingHdrFlags = false;
            }

            _hdrFlagsDirty = _hdrModeIndex == LoadedMode() && _hdrDriverFlagsRaw != RawOf(HdrFlagsDef, 0);
            if (value == 2)
                OfferEnableNvToppsIfDisabled("RTX HDR Overlay mode was selected.");
        }
    }

    /// <summary>
    /// Pending RTX HDR driver-flags / debanding choice (0x00432F84). Selecting a
    /// non-zero value switches/keeps the RTX HDR mode on the driver path;
    /// selecting 0x00 switches a driver-mode selection to the overlay path.
    /// Written by Apply.
    /// </summary>
    public HdrDriverFlagsOption? SelectedHdrDriverFlagsOption
    {
        get => _selectedHdrDriverFlagsOption;
        set
        {
            if (value is null || !Set(ref _selectedHdrDriverFlagsOption, value))
                return;

            _hdrDriverFlagsRaw = value.Raw;
            if (_loading)
                return;

            if (!_syncingHdrFlags)
            {
                if (value.Raw != 0 && _hdrModeIndex != 1)
                    HdrModeIndex = 1;
                else if (value.Raw == 0 && _hdrModeIndex == 1)
                    HdrModeIndex = 2;
            }

            _hdrFlagsDirty = _hdrModeIndex == LoadedMode() && value.Raw != RawOf(HdrFlagsDef, 0);
        }
    }

    public bool IsDriverMode => _hdrModeIndex == 1;
    public bool IsOverlayMode => _hdrModeIndex == 2;
    public Visibility DriverControlsVisibility => _hdrModeIndex == 1 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Whether Windows reports HDR as supported on the primary display.</summary>
    public bool WindowsHdrSupported
    {
        get => _windowsHdrSupported;
        private set => Set(ref _windowsHdrSupported, value);
    }

    /// <summary>Whether Windows HDR is currently on for the primary display.</summary>
    public bool WindowsHdrEnabled
    {
        get => _windowsHdrEnabled;
        private set => Set(ref _windowsHdrEnabled, value);
    }

    /// <summary>
    /// Polls the primary display's Windows HDR state (cheap DisplayConfig query)
    /// so the toggle follows changes made outside the app, e.g. Win + Alt + B.
    /// </summary>
    public void RefreshWindowsHdr()
    {
        if (_windowsHdrBusy)
            return;
        try
        {
            WindowsHdrStatus status = WindowsHdr.QueryPrimary();
            if (!status.Ok)
                return;
            bool wasEnabled = WindowsHdrEnabled;
            WindowsHdrSupported = status.Supported;
            WindowsHdrEnabled = status.Enabled;
            if (wasEnabled != WindowsHdrEnabled && _hasSnapshot)
                ApplyRealtimeGraphics();
        }
        catch
        {
            // Best-effort query; keep the last known state.
        }
    }

    /// <summary>
    /// Toggles Windows HDR for the primary display through DisplayConfig
    /// (the same system switch as Win + Alt + B) and refreshes the UI state.
    /// </summary>
    public async Task ToggleWindowsHdrAsync()
    {
        if (_windowsHdrBusy)
            return;

        bool target = !WindowsHdrEnabled;
        _windowsHdrBusy = true;
        try
        {
            StatusText = target
                ? "Turning Windows HDR on for the primary display..."
                : "Turning Windows HDR off for the primary display...";

            WindowsHdrStatus status = await Task.Run(() => WindowsHdr.SetPrimary(target));
            if (status.Ok)
            {
                WindowsHdrSupported = status.Supported;
                WindowsHdrEnabled = status.Enabled;
                _lastRealtimeSignature = string.Empty;
                if (target && status.Enabled)
                    OfferEnableNvToppsIfDisabled("Windows HDR was enabled.");
                string liveNote = ApplyRealtimeGraphics();
                StatusText = (status.Enabled
                    ? "Windows HDR is on for the primary display (same as Win + Alt + B)."
                    : "Windows HDR is off for the primary display (same as Win + Alt + B).")
                    + (liveNote.Length > 0 ? " " + liveNote : string.Empty);
                return;
            }

            // Re-notify even when the value is unchanged so the CheckBox snaps back.
            OnPropertyChanged(nameof(WindowsHdrSupported));
            OnPropertyChanged(nameof(WindowsHdrEnabled));
            StatusText = "Windows HDR toggle failed: " + status.Error;
            Views.ThemedMessageDialog.ShowWarning(
                "Could not toggle Windows HDR.\n\n" + status.Error,
                "Windows HDR");
        }
        catch (Exception ex)
        {
            OnPropertyChanged(nameof(WindowsHdrSupported));
            OnPropertyChanged(nameof(WindowsHdrEnabled));
            StatusText = "Windows HDR toggle failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowWarning(ex.Message, "Windows HDR toggle failed");
        }
        finally
        {
            _windowsHdrBusy = false;
        }
    }

    /// <summary>Current NVIDIA App uninstall detection shown in Options.</summary>
    public string NvidiaAppStatusText => _nvidiaAppInstall is null
        ? "NVIDIA App was not detected. Nothing to uninstall."
        : $"{_nvidiaAppInstall.DisplayName} is installed. Uninstalling removes the official app and overlay hosts; the NVIDIA display driver stays installed.";

    public bool CanUninstallNvidiaApp => _nvidiaAppInstall is not null;

    /// <summary>Launches the registered official NVIDIA App uninstaller after confirmation.</summary>
    public void UninstallNvidiaApp()
    {
        if (_nvidiaAppInstall is null)
        {
            Views.ThemedMessageDialog.ShowInformation(
                "NVIDIA App was not detected in the Windows uninstall registry.",
                "Uninstall NVIDIA App");
            return;
        }

        if (!Views.ThemedMessageDialog.Confirm(
                $"Launch the official uninstaller for {_nvidiaAppInstall.DisplayName}?\n\n" +
                "Only the NVIDIA App is removed; the NVIDIA display driver stays installed. " +
                "Windows will ask for administrator approval, and NVIDIA's uninstaller window will open.",
                "Uninstall NVIDIA App",
                "Uninstall"))
        {
            return;
        }

        try
        {
            using var process = Process.Start(NvidiaAppUninstaller.CreateUninstallStartInfo(_nvidiaAppInstall));
            StatusText = "NVIDIA App uninstaller launched.";
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            StatusText = "NVIDIA App uninstall cancelled.";
        }
        catch (Exception ex)
        {
            Views.ThemedMessageDialog.ShowError(ex.Message, "Uninstall NVIDIA App failed");
        }
    }

    /// <summary>Persisted Experimental toggle in the RTX HDR header.</summary>
    public bool ExperimentalFeatures
    {
        get => _experimentalFeatures;
        set
        {
            if (!Set(ref _experimentalFeatures, value))
                return;
            ThemeManager.SetExperimentalFeatures(value);
            RefreshRtxHdrUnlockState();
        }
    }

    /// <summary>Whether the RtxHdrUnlock proxy is deployed in the selected game's folder.</summary>
    public bool RtxHdrUnlockEnabled
    {
        get => _rtxHdrUnlockEnabled;
        private set => Set(ref _rtxHdrUnlockEnabled, value);
    }

    public Visibility RtxHdrUnlockVisibility =>
        ExperimentalFeatures && GetCurrentGameDirectory() is not null
            ? Visibility.Visible
            : Visibility.Collapsed;

    public bool CanToggleRtxHdrUnlock =>
        ExperimentalFeatures
        && !_rtxHdrUnlockBusy
        && GetCurrentGameDirectory() is not null
        && (RtxHdrUnlockEnabled || _rtxHdrUnlockSourceAvailable);

    public string RtxHdrUnlockInstructions
    {
        get => _rtxHdrUnlockInstructions;
        private set => Set(ref _rtxHdrUnlockInstructions, value);
    }

    public string RtxHdrUnlockDetectionText
    {
        get => _rtxHdrUnlockDetectionText;
        private set => Set(ref _rtxHdrUnlockDetectionText, value);
    }

    public Visibility LaunchGameVisibility =>
        GetCurrentGameExecutable() is not null ? Visibility.Visible : Visibility.Collapsed;

    public bool CanLaunchGame =>
        !_gameLaunchBusy && GetCurrentGameExecutable() is not null;

    private GameListItem? GetCurrentGame()
    {
        if (_currentTarget is null)
            return null;
        if (_currentTarget is GameListItem direct)
            return direct;
        return Games.FirstOrDefault(item =>
            string.Equals(item.ProfileName, _currentTarget.ProfileName, StringComparison.OrdinalIgnoreCase));
    }

    private string? GetCurrentGameExecutable()
    {
        GameListItem? game = GetCurrentGame();
        if (game is null || string.IsNullOrWhiteSpace(game.Path))
            return null;
        try
        {
            string full = System.IO.Path.GetFullPath(game.Path);
            return System.IO.File.Exists(full) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or System.IO.IOException)
        {
            return null;
        }
    }

    private string? GetCurrentGameDirectory()
    {
        string? executable = GetCurrentGameExecutable();
        if (executable is null)
            return null;
        string? directory = System.IO.Path.GetDirectoryName(executable);
        return !string.IsNullOrWhiteSpace(directory) && System.IO.Directory.Exists(directory)
            ? directory
            : null;
    }

    public void RefreshRtxHdrUnlockState()
    {
        string? directory = GetCurrentGameDirectory();
        RtxHdrUnlockBuild? build = RtxHdrUnlock.FindBuild(_unlockComputeCapability);
        string? source = RtxHdrUnlock.FindSourceDll(_unlockComputeCapability);
        _rtxHdrUnlockSourceAvailable = source is not null;
        RtxHdrUnlockEnabled = directory is not null && RtxHdrUnlock.IsEnabled(directory);
        RtxHdrUnlockDetectionText = BuildUnlockDetectionText(build, source);
        RtxHdrUnlockInstructions = BuildUnlockInstructions(build, source);
        OnPropertyChanged(nameof(RtxHdrUnlockVisibility));
        OnPropertyChanged(nameof(CanToggleRtxHdrUnlock));
        OnPropertyChanged(nameof(LaunchGameVisibility));
        OnPropertyChanged(nameof(CanLaunchGame));
    }

    private string BuildUnlockDetectionText(RtxHdrUnlockBuild? build, string? source)
    {
        string gpu = string.IsNullOrWhiteSpace(_unlockGpuName) ? "GPU/driver not detected" : _unlockGpuName!;
        string sm = string.IsNullOrWhiteSpace(_unlockComputeCapability)
            ? string.Empty
            : " · SM " + _unlockComputeCapability;
        string driver = string.IsNullOrWhiteSpace(_unlockDriverVersion)
            ? string.Empty
            : " · driver " + _unlockDriverVersion;

        if (build is null)
        {
            return source is not null
                ? $"{gpu}{sm}{driver} → using custom RtxHdrUnlock DLL override."
                : $"{gpu}{sm}{driver} → no verified proxy build for this GPU yet (bundled: SM 8.6 RTX 30-series, SM 8.9 RTX 40-series); see the RtxHdrUnlock link for updates.";
        }

        return source is null
            ? $"{gpu}{sm}{driver} → {build.Label}; bundled {build.FileName} is missing."
            : $"{gpu}{sm}{driver} → {build.Label} ({build.VerifiedDrivers}).";
    }

    private static string BuildUnlockInstructions(RtxHdrUnlockBuild? build, string? source)
    {
        if (build is null)
        {
            return source is not null
                ? "Custom RtxHdrUnlock DLL override active (NVOC_RTX_HDR_UNLOCK_DLL): tick, restart the game, then set Peak brightness above 1000 (up to 2000). Untick and restart to remove the proxy."
                : "No verified RtxHdrUnlock build exists for this GPU architecture yet, so the unlock is disabled. Use the RtxHdrUnlock proxy link to check upstream for support; bundled builds cover SM 8.6 (RTX 30-series) and SM 8.9 (RTX 40-series).";
        }

        if (source is null)
        {
            return $"Bundled {build.FileName} is missing from the app folder. Reinstall Open NVIDIA App or place {build.FileName} next to nvoc-gui.exe.";
        }

        return "Tick, restart the game, then set Peak brightness above 1000 (up to 2000). Untick and restart to remove the proxy.";
    }

    /// <summary>
    /// Launches the selected game's executable directly. When the app is elevated
    /// the game is launched via Explorer so it stays at normal (medium) integrity
    /// instead of inheriting the app's administrator token.
    /// </summary>
    public void LaunchGame()
    {
        if (_gameLaunchBusy)
            return;
        string? executable = GetCurrentGameExecutable();
        if (executable is null)
            return;

        string directory = System.IO.Path.GetDirectoryName(executable) ?? string.Empty;
        string name = System.IO.Path.GetFileName(executable);
        _gameLaunchBusy = true;
        OnPropertyChanged(nameof(CanLaunchGame));
        try
        {
            if (GameStateGuard.IsElevated)
            {
                string explorer = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                var startInfo = new ProcessStartInfo(explorer) { UseShellExecute = false };
                startInfo.ArgumentList.Add(executable);
                using var launched = Process.Start(startInfo);
                StatusText = $"Launching {name} unelevated via Explorer...";
            }
            else
            {
                using var launched = Process.Start(new ProcessStartInfo(executable)
                {
                    WorkingDirectory = directory,
                    UseShellExecute = true,
                });
                StatusText = $"Launching {name}...";
            }
        }
        catch (Exception ex)
        {
            StatusText = "Launch failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowWarning(
                "Could not launch " + executable + ".\n\n" + ex.Message,
                "Launch game failed");
        }
        finally
        {
            _gameLaunchBusy = false;
            OnPropertyChanged(nameof(CanLaunchGame));
        }
    }

    /// <summary>
    /// Installs or removes the optional RtxHdrUnlock proxy in the selected game's
    /// folder. The proxy lifts the RTX HDR kernel's stock 1000-nit ceiling to 2000
    /// nits and is loaded by the game on its next start (restart required).
    /// </summary>
    public async Task ToggleRtxHdrUnlockAsync()
    {
        if (_rtxHdrUnlockBusy)
            return;
        string? directory = GetCurrentGameDirectory();
        if (directory is null)
            return;

        bool enable = !RtxHdrUnlockEnabled;
        _rtxHdrUnlockBusy = true;
        OnPropertyChanged(nameof(CanToggleRtxHdrUnlock));
        try
        {
            StatusText = enable ? "Deploying RtxHdrUnlock proxy..." : "Removing RtxHdrUnlock proxy...";
            RtxHdrUnlockResult result = await Task.Run(() => enable
                ? RtxHdrUnlock.Enable(directory, null, _unlockComputeCapability)
                : RtxHdrUnlock.Disable(directory));
            if (result.Ok)
            {
                RtxHdrUnlockEnabled = enable && RtxHdrUnlock.IsEnabled(directory);
                StatusText = result.Message + (enable
                    ? " Restart the game to use the raised 2000-nit RTX HDR kernel ceiling."
                    : " Restart the game to return to the stock kernel ceiling.");
            }
            else
            {
                OnPropertyChanged(nameof(RtxHdrUnlockEnabled));
                StatusText = "RtxHdrUnlock: " + result.Message;
                Views.ThemedMessageDialog.ShowWarning(result.Message, "RTX HDR 2000-nit unlock");
            }
        }
        catch (Exception ex)
        {
            OnPropertyChanged(nameof(RtxHdrUnlockEnabled));
            StatusText = "RtxHdrUnlock failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowWarning(ex.Message, "RTX HDR 2000-nit unlock failed");
        }
        finally
        {
            _rtxHdrUnlockBusy = false;
            RefreshRtxHdrUnlockState();
        }
    }

    public bool HdrAllow
    {
        get => _hdrAllow;
        set
        {
            if (Set(ref _hdrAllow, value) && !_loading)
                _allowDirty = true;
        }
    }

    public bool GameFilters
    {
        get => _gameFilters;
        set
        {
            if (Set(ref _gameFilters, value) && !_loading)
                _gameFiltersDirty = true;
        }
    }

    public double PeakBrightness
    {
        get => _peakBrightness;
        set
        {
            if (Set(ref _peakBrightness, value) && !_loading)
                _peakDirty = true;
        }
    }

    public double MiddleGrey
    {
        get => _middleGrey;
        set
        {
            if (Set(ref _middleGrey, value) && !_loading)
                _middleDirty = true;
        }
    }

    public double Contrast
    {
        get => _contrast;
        set
        {
            if (Set(ref _contrast, value) && !_loading)
                _contrastDirty = true;
        }
    }

    public double Saturation
    {
        get => _saturation;
        set
        {
            if (Set(ref _saturation, value) && !_loading)
                _saturationDirty = true;
        }
    }

    public bool DvEnabled
    {
        get => _dvEnabled;
        set
        {
            if (Set(ref _dvEnabled, value) && !_loading)
                _dvEnabledDirty = true;
        }
    }

    public double DvIntensity
    {
        get => _dvIntensity;
        set
        {
            if (Set(ref _dvIntensity, value) && !_loading)
                _dvIntensityDirty = true;
        }
    }

    public double DvSaturation
    {
        get => _dvSaturation;
        set
        {
            if (Set(ref _dvSaturation, value) && !_loading)
                _dvSaturationDirty = true;
        }
    }

    public async Task InitializeAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        StatusText = "Loading NVAPI and profiles...";

        try
        {
            var data = await Task.Run(() =>
            {
                using var session = DrsSession.Open();
                var profiles = session.ListProfiles()
                    .Select(item => new ProfileListItem(
                        item.Info.Name,
                        item.Info.IsPredefined,
                        item.Info.ApplicationCount,
                        item.Info.SettingCount))
                    .OrderBy(item => item.Name.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                return (
                    Profiles: profiles,
                    Driver: session.DriverVersion ?? "unknown",
                    Global: session.GetGlobalProfile().Name,
                    Count: session.ProfileCount);
            });

            Profiles.Clear();
            foreach (var profile in data.Profiles)
                Profiles.Add(profile);

            ProfilesView.Refresh();
            UpdateProfileCount();

            DriverSummary = $"Driver {data.Driver} · {data.Count} profiles · global: {data.Global}";
            IsElevated = GameStateGuard.IsElevated;
            ElevationSummary = IsElevated
                ? "Elevated — driver HDR rows writable"
                : "Not elevated — driver HDR rows need admin";

            var initial = Profiles.FirstOrDefault(profile =>
                              string.Equals(profile.Name, data.Global, StringComparison.OrdinalIgnoreCase))
                          ?? Profiles.FirstOrDefault();

            if (initial is not null)
                SelectedProfile = initial;

            StatusText = "Ready.";
        }
        catch (Exception ex)
        {
            StatusText = "Load failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowError(
                ex.Message,
                "Open NVIDIA App");
        }
        finally
        {
            IsBusy = false;
        }

        try
        {
            GpuComputeInfo gpu = await Task.Run(() => RtxHdrUnlock.DetectGpu());
            _unlockGpuName = gpu.Name;
            _unlockDriverVersion = gpu.DriverVersion;
            _unlockComputeCapability = gpu.ComputeCapability;
        }
        catch
        {
            // nvidia-smi detection is best-effort.
        }

        RefreshRtxHdrUnlockState();
        // The game scan can take several seconds; let the main window reveal once
        // profiles/GPU are ready and fill the Games list when the scan finishes.
        _ = ScanProgramsAsync();
    }

    public async Task ScanProgramsAsync()
    {
        if (IsScanningPrograms)
            return;

        IsScanningPrograms = true;
        var version = ++_programScanVersion;
        StatusText = "Scanning installed programs for driver profiles...";

        try
        {
            var extraRoots = _extraRoots.ToArray();
            var includeProgramFiles = _includeProgramFiles;
            var scan = await Task.Run(() =>
            {
                using var session = DrsSession.Open();
                return ProgramScanner.Detect(session, extraRoots, includeProgramFiles);
            });

            if (version != _programScanVersion)
                return;

            Games.Clear();
            foreach (var program in scan.Programs)
                Games.Add(new GameListItem(program)
                {
                    IsHidden = _hidden.Contains(HiddenPrograms.KeyFor(program)),
                });

            GamesView.Refresh();
            UpdateGamesCount();
            OnPropertyChanged(nameof(ShowHiddenLabel));

            StatusText = $"Detected {scan.Programs.Count} program(s) with driver profiles " +
                         $"({scan.ScannedExecutables} executables scanned).";

            var initial = GamesView.Cast<GameListItem>().FirstOrDefault(game => game.IsStrongMatch)
                          ?? GamesView.Cast<GameListItem>().FirstOrDefault();
            if (initial is not null && (SelectedGame is null || (SelectedGame.IsHidden && !ShowHidden)))
                SelectedGame = initial;
        }
        catch (Exception ex)
        {
            StatusText = "Program scan failed: " + ex.Message;
        }
        finally
        {
            IsScanningPrograms = false;
        }
    }

    public void AddScanLocation(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || _extraRoots.Contains(path, StringComparer.OrdinalIgnoreCase))
            return;

        _extraRoots.Add(path);
        _ = ScanProgramsAsync();
    }

    /// <summary>Hides a Games entry, or brings it back when "Show hidden" is on.</summary>
    public void ToggleHidden(GameListItem game)
    {
        var key = HiddenPrograms.KeyFor(game.Program);
        if (_hidden.Remove(key))
        {
            game.IsHidden = false;
            StatusText = $"“{game.Title}” is back in Games.";
        }
        else
        {
            _hidden.Add(key);
            game.IsHidden = true;
            StatusText = $"Hidden “{game.Title}” from Games · {ShowHiddenLabel}.";
        }

        var storePath = HiddenPrograms.Save(_hidden);
        if (storePath.Length == 0)
            StatusText = "Could not save the hidden list (file access denied).";

        GamesView.Refresh();
        UpdateGamesCount();
        OnPropertyChanged(nameof(ShowHiddenLabel));

        if (!ShowHidden && SelectedGame is { IsHidden: true })
            SelectedGame = GamesView.Cast<GameListItem>().FirstOrDefault();
    }

    /// <summary>
    /// Writes the pending DWORD rows of the driver-settings table to the current
    /// profile, with a DRS backup, the fullscreen guard and read-back checks.
    /// </summary>
    public async Task ApplyDriverSettingsAsync(bool confirmWithUser = true)
    {
        if (IsBusy || _currentTarget is null)
            return;

        var rows = ProfileSettings.Where(row => row.IsDirty).ToList();
        if (rows.Count == 0)
        {
            StatusText = "No driver-setting changes to apply.";
            return;
        }

        var profileName = _currentTarget.ProfileName;
        var title = _currentTarget.Title;
        var writes = rows.Select(row => (row.Id, row.EditRaw, row.Name)).ToList();

        if (confirmWithUser)
        {
            if (!Views.ThemedMessageDialog.Confirm(
                    $"Write {writes.Count} driver setting(s) to “{title}”?\n\n" +
                    "A DRS backup is created first and only DWORD settings are written.",
                    "Apply driver settings"))
                return;
        }

        var (blocked, state) = GameStateGuard.CheckCanWrite();
        if (blocked)
        {
            StatusText = $"Write blocked: {state}";
            Views.ThemedMessageDialog.ShowWarning(
                "Windows reports a fullscreen game or presentation mode. Close it before applying.",
                "Write blocked");
            return;
        }

        IsBusy = true;

        try
        {
            StatusText = $"Backing up and writing {writes.Count} setting(s) to {title}...";

            var (backupDirectory, applied) = await Task.Run(() =>
            {
                var backup = DrsBackupService.CreateBackup($"gui-settings-{profileName}");

                using var session = DrsSession.Open();
                var profile = session.Resolve(profileName);

                foreach (var (id, value, name) in writes)
                {
                    try
                    {
                        if (value is { } raw)
                            session.WriteDword(profile, id, raw);
                        else
                            session.DeleteSetting(profile, id);
                    }
                    catch (NvapiException ex)
                    {
                        throw new InvalidOperationException($"{name}: {ex.Message}", ex);
                    }
                }

                session.Save();

                foreach (var (id, value, name) in writes)
                {
                    var readBack = session.Read(profile, id);
                    var ok = value is { } raw
                        ? readBack is not null && readBack.CurrentRaw == raw
                        : readBack is null || !readBack.IsExplicit;
                    if (!ok)
                        throw new InvalidOperationException($"Read-back mismatch for {name}.");
                }

                return (backup.Directory, writes.Count);
            });

            await LoadTargetAsync(_currentTarget);
            StatusText = $"Wrote {applied} driver setting(s) to {title}. Backup: {backupDirectory}";
        }
        catch (NvapiException ex) when (ex.Status is NvapiStatus.InvalidUserPrivilege or NvapiStatus.AccessDenied)
        {
            ShowElevateButton = true;
            StatusText = "Elevation required to write driver settings.";
            Views.ThemedMessageDialog.ShowWarning(
                ex.Message + "\n\nUse “Restart as administrator” and apply again.",
                "Elevation required");
        }
        catch (Exception ex)
        {
            StatusText = "Driver settings write failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowError(
                ex.Message,
                "Apply failed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Enables Game Filters (0x00980896) for the current profile — the single
    /// DRS gate on the 18 classic overlay filters. Idempotent; backs up first
    /// and verifies by read-back.
    /// </summary>
    public async Task SetGameFiltersAsync(bool enable)
    {
        if (IsBusy || _currentTarget is null)
            return;

        var profileName = _currentTarget.ProfileName;
        var title = _currentTarget.Title;
        var value = enable ? 1u : 0u;
        var verb = enable ? "Enable" : "Disable";

        if (!Views.ThemedMessageDialog.Confirm(
                $"{verb} Game Filters for “{title}”?\n\n" +
                (enable
                    ? "This unlocks the 18 classic overlay filters for this profile (one DRS setting). "
                    : "This blocks the 18 classic overlay filters for this profile (one DRS setting). ") +
                "A DRS backup is created first.",
                enable ? "Unlock filters" : "Disable filters"))
            return;

        var (blocked, state) = GameStateGuard.CheckCanWrite();
        if (blocked)
        {
            StatusText = $"Write blocked: {state}";
            Views.ThemedMessageDialog.ShowWarning(
                "Windows reports a fullscreen game or presentation mode. Close it before applying.",
                "Write blocked");
            return;
        }

        IsBusy = true;

        try
        {
            StatusText = $"Backing up and {(enable ? "enabling" : "disabling")} Game Filters for {title}...";

            var backupDirectory = await Task.Run(() =>
            {
                var backup = DrsBackupService.CreateBackup($"gui-filters-{profileName}");

                using var session = DrsSession.Open();
                var profile = session.Resolve(profileName);
                session.WriteDword(profile, GameFiltersDef.Id, value);
                session.Save();

                var readBack = session.Read(profile, GameFiltersDef.Id);
                if (readBack is null || readBack.CurrentRaw != value)
                    throw new InvalidOperationException("Read-back mismatch for game-filters.");

                return backup.Directory;
            });

            await LoadTargetAsync(_currentTarget);
            StatusText = enable
                ? $"Filters unlocked for {title}. Backup: {backupDirectory}"
                : $"Filters disabled for {title}. Backup: {backupDirectory}";
        }
        catch (NvapiException ex) when (ex.Status is NvapiStatus.InvalidUserPrivilege or NvapiStatus.AccessDenied)
        {
            ShowElevateButton = true;
            StatusText = "Elevation required to unlock filters.";
            Views.ThemedMessageDialog.ShowWarning(
                ex.Message + "\n\nUse the shield at the top right to restart as administrator.",
                "Elevation required");
        }
        catch (Exception ex)
        {
            StatusText = "Unlock failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowError(
                ex.Message,
                "Unlock failed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>True while the loaded snapshot differs from the current RTX HDR / Dynamic Vibrance controls.</summary>
    public bool HasPendingP0Changes => _hasSnapshot && BuildWrites().Count > 0;

    public async Task ApplyAsync()
    {
        if (IsBusy || !_hasSnapshot || _currentTarget is null)
            return;

        var writes = BuildWrites();
        if (writes.Count == 0)
        {
            StatusText = "No changes to apply.";
            return;
        }

        var elevatedRows = writes
            .Where(write => write.Definition.RequiresElevation)
            .Select(write => write.Definition.Key)
            .Distinct()
            .ToList();

        if (elevatedRows.Count > 0 && !GameStateGuard.IsElevated)
        {
            ShowElevateButton = true;
            StatusText = "Elevation required: " + string.Join(", ", elevatedRows);
            Views.ThemedMessageDialog.ShowWarning(
                "These rows require administrator rights:\n\n" + string.Join("\n", elevatedRows) +
                "\n\nUse “Restart as administrator” and apply again.",
                "Elevation required");
            return;
        }

        var (blocked, state) = GameStateGuard.CheckCanWrite();
        if (blocked)
        {
            StatusText = $"Write blocked: {state}";
            Views.ThemedMessageDialog.ShowWarning(
                "Windows reports a fullscreen game or presentation mode. Close it before applying.",
                "Write blocked");
            return;
        }

        IsBusy = true;
        var profileName = _currentTarget.ProfileName;
        var title = _currentTarget.Title;

        try
        {
            StatusText = $"Backing up and writing {writes.Count} row(s) to {title}...";

            var (backupDirectory, applied) = await Task.Run(() =>
            {
                var backup = DrsBackupService.CreateBackup($"gui-{profileName}");

                using var session = DrsSession.Open();
                var profile = session.Resolve(profileName);

                foreach (var (definition, value) in writes)
                    session.WriteDword(profile, definition.Id, value);

                session.Save();

                foreach (var (definition, value) in writes)
                {
                    var readBack = session.Read(profile, definition.Id);
                    if (readBack is null || readBack.CurrentRaw != value)
                        throw new InvalidOperationException($"Read-back mismatch for {definition.Key}.");
                }

                return (backup.Directory, writes.Count);
            });

            await LoadTargetAsync(_currentTarget);
            string realtimeNote = ApplyRealtimeGraphics();
            StatusText = $"Applied {applied} row(s) to {title}. Backup: {backupDirectory}"
                + (realtimeNote.Length > 0 ? " " + realtimeNote : " Takes effect the next time the game starts.");
        }
        catch (Exception ex)
        {
            StatusText = "Apply failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowError(
                ex.Message,
                "Apply failed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ReloadAsync()
    {
        if (_currentTarget is not null)
            await LoadTargetAsync(_currentTarget);
    }

    public Task ResetAsync() => ResetRowsAsync(
        SettingCatalog.All,
        dialogTitle: "Reset P0 rows",
        rowDescription: "every P0 row",
        resultLabel: "P0 rows",
        backupLabel: "gui-reset");

    /// <summary>Restores only the RTX HDR rows (incl. driver flags/debanding and tone rows) to driver defaults.</summary>
    public Task ResetRtxHdrAsync() => ResetRowsAsync(
        SettingCatalog.RtxHdr,
        dialogTitle: "Reset RTX HDR",
        rowDescription: "every RTX HDR row",
        resultLabel: "RTX HDR rows",
        backupLabel: "gui-reset-hdr");

    /// <summary>Restores only the RTX Dynamic Vibrance rows to driver defaults (no elevation needed).</summary>
    public Task ResetDynamicVibranceAsync() => ResetRowsAsync(
        SettingCatalog.DynamicVibrance,
        dialogTitle: "Reset RTX Dynamic Vibrance",
        rowDescription: "every RTX Dynamic Vibrance row",
        resultLabel: "RTX Dynamic Vibrance rows",
        backupLabel: "gui-reset-dv");

    /// <summary>
    /// Shared reset flow: confirm, check elevation (only when a row in the group
    /// needs it), enforce the fullscreen write guard, back up, restore the given
    /// DRS rows to their profile-default values, save, then reload the profile.
    /// </summary>
    private async Task ResetRowsAsync(
        IReadOnlyList<SettingDefinition> definitions,
        string dialogTitle,
        string rowDescription,
        string resultLabel,
        string backupLabel)
    {
        if (IsBusy || _currentTarget is null)
            return;

        if (!_hasSnapshot)
        {
            StatusText = "Load the profile before resetting.";
            return;
        }

        var title = _currentTarget.Title;
        var profileName = _currentTarget.ProfileName;
        var requiresElevation = definitions.Any(definition => definition.RequiresElevation);

        if (!Views.ThemedMessageDialog.Confirm(
                $"Restore {rowDescription} in “{title}” to the driver default?",
                dialogTitle))
            return;

        if (requiresElevation && !GameStateGuard.IsElevated)
        {
            ShowElevateButton = true;
            StatusText = "Elevation required to reset driver-owned rows.";
            return;
        }

        var (blocked, state) = GameStateGuard.CheckCanWrite();
        if (blocked)
        {
            StatusText = $"Write blocked: {state}";
            return;
        }

        IsBusy = true;

        try
        {
            var backupDirectory = await Task.Run(() =>
            {
                var backup = DrsBackupService.CreateBackup($"{backupLabel}-{profileName}");

                using var session = DrsSession.Open();
                var profile = session.Resolve(profileName);

                foreach (var definition in definitions)
                {
                    try
                    {
                        session.ResetSetting(profile, definition.Id);
                    }
                    catch (NvapiException ex) when (ex.Status == NvapiStatus.SettingNotFound)
                    {
                        // Row never existed in this profile; nothing to reset.
                    }
                }

                session.Save();
                return backup.Directory;
            });

            await LoadTargetAsync(_currentTarget);
            StatusText = $"Reset {resultLabel} in {title}. Backup: {backupDirectory}";
        }
        catch (NvapiException ex) when (ex.Status is NvapiStatus.InvalidUserPrivilege or NvapiStatus.AccessDenied)
        {
            ShowElevateButton = true;
            StatusText = "Elevation required to reset driver-owned rows.";
            Views.ThemedMessageDialog.ShowWarning(
                ex.Message + "\n\nUse “Restart as administrator” and reset again.",
                "Elevation required");
        }
        catch (Exception ex)
        {
            StatusText = "Reset failed: " + ex.Message;
            Views.ThemedMessageDialog.ShowError(
                ex.Message,
                "Reset failed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ScanDiscoveryAsync()
    {
        if (_isScanning)
            return;

        _isScanning = true;
        StatusText = "Scanning exposed driver setting IDs...";

        try
        {
            var found = await Task.Run(() => SettingDiscovery.Discover());
            DiscoveredSettings.Clear();
            foreach (var setting in found)
                DiscoveredSettings.Add(setting);

            StatusText = $"Discovery: {found.Count} match(es) for the default terms.";
        }
        catch (Exception ex)
        {
            StatusText = "Discovery failed: " + ex.Message;
        }
        finally
        {
            _isScanning = false;
        }
    }

    public void RestartElevated()
    {
        var path = Environment.ProcessPath;
        if (string.IsNullOrEmpty(path))
        {
            StatusText = "Cannot determine the executable path.";
            return;
        }

        try
        {
            using var elevated = Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "--replace",
            });

            Application.Current.Shutdown();
        }
        catch (Win32Exception)
        {
            StatusText = "Elevation was cancelled.";
        }
    }

    private void RaiseTabSelectionProperties()
    {
        OnPropertyChanged(nameof(IsGamesTab));
        OnPropertyChanged(nameof(IsProfilesTab));
        OnPropertyChanged(nameof(IsGlobalTab));
        OnPropertyChanged(nameof(IsDriversTab));
        OnPropertyChanged(nameof(IsOptionsTab));
    }

    private void SetTab(int tab)
    {
        if (_selectedTab == tab)
            return;

        if (!ConfirmDiscardUnsavedChanges())
        {
            RaiseTabSelectionProperties();
            return;
        }

        _selectedTab = tab;
        RaiseTabSelectionProperties();
        OnPropertyChanged(nameof(GamesPanelVisibility));
        OnPropertyChanged(nameof(ProfilesPanelVisibility));
        OnPropertyChanged(nameof(LeftPanelVisibility));
        OnPropertyChanged(nameof(DetailPanelVisibility));
        OnPropertyChanged(nameof(DriversPanelVisibility));
        OnPropertyChanged(nameof(OptionsPanelVisibility));
        OnPropertyChanged(nameof(DetailColumn));
        OnPropertyChanged(nameof(DetailColumnSpan));
        RefreshCurrentTarget();
        if (tab == TabDrivers && !_driversLoaded)
            _ = CheckDriversAsync();
    }

    private void RefreshCurrentTarget()
    {
        IProfileTarget? target = _selectedTab switch
        {
            TabGames => _selectedGame,
            TabProfiles => _selectedProfile,
            TabDrivers => null,
            TabOptions => null,
            _ => _globalTarget,
        };

        if (ReferenceEquals(target, _currentTarget))
            return;

        _currentTarget = target;
        OnPropertyChanged(nameof(CurrentTargetTitle));
        OnPropertyChanged(nameof(CurrentTargetSubtitle));
        OnPropertyChanged(nameof(ProfilePanelVisibility));
        OnPropertyChanged(nameof(CanUnlockFilters));
        OnPropertyChanged(nameof(CanApplySettings));
        RefreshRtxHdrUnlockState();
        RaiseResetAvailability();
        _ = LoadTargetAsync(target);
    }

    private async Task LoadTargetAsync(IProfileTarget? target)
    {
        var version = ++_loadVersion;
        _hasSnapshot = false;
        ShowElevateButton = false;
        RaiseResetAvailability();

        if (target is null)
        {
            ProfileSettings.Clear();
            SettingsView.Refresh();
            UpdateSettingsCount();
            TrackSettingsRows(Array.Empty<SettingRow>());
            StatusText = _selectedTab == TabGames ? "Select a detected program." : "Select a profile.";
            return;
        }

        var profileName = target.ProfileName;
        var viewMode = _settingsViewMode;
        StatusText = $"Reading {target.Title}...";

        try
        {
            var data = await Task.Run(() =>
            {
                using var session = DrsSession.Open();
                var profile = session.Resolve(profileName);
                var values = new Dictionary<uint, SnapshotValue>();

                foreach (var definition in SettingCatalog.All)
                {
                    var value = session.Read(profile, definition.Id);
                    if (value is not null)
                        values[definition.Id] = new SnapshotValue(value.CurrentRaw, value.IsExplicit);
                }

                var rows = viewMode switch
                {
                    SettingsViewMode.All => DriverSettings.ReadAll(session, profile, includeValueMetadata: true),
                    SettingsViewMode.Stored => DriverSettings.ReadStored(session, profile),
                    _ => DriverSettings.ReadCuratedDefault(session, profile),
                };

                var isGlobalTarget = target is GlobalTarget
                    || string.Equals(
                        profileName,
                        session.GetGlobalProfile().Name,
                        StringComparison.OrdinalIgnoreCase);

                var stored = rows
                    .Select(row => new SettingRow(row, isGlobalTarget))
                    .ToList();

                return (Values: values, Stored: stored);
            });

            if (version != _loadVersion)
                return;

            _snapshot.Clear();
            foreach (var pair in data.Values)
                _snapshot[pair.Key] = pair.Value;
            _hasSnapshot = true;
            RaiseResetAvailability();

            ProfileSettings.Clear();
            foreach (var row in data.Stored)
                ProfileSettings.Add(row);

            SettingsView.Refresh();
            UpdateSettingsCount();
            TrackSettingsRows(data.Stored);

            ApplySnapshotToControls();
            string realtimeNote = ApplyRealtimeGraphics();
            StatusText = $"Loaded {target.Title} ({data.Stored.Count} setting(s))."
                + (realtimeNote.Length > 0 ? " " + realtimeNote : string.Empty);
        }
        catch (Exception ex)
        {
            if (version == _loadVersion)
            {
                StatusText = "Read failed: " + ex.Message;
                Views.ThemedMessageDialog.ShowError(
                ex.Message,
                "Read failed");
            }
        }
    }

    private void ApplySnapshotToControls()
    {
        _loading = true;
        try
        {
            var enable = RawOf(HdrEnableDef, 0);
            var flags = RawOf(HdrFlagsDef, 0);

            HdrModeIndex = enable == 0 ? 0 : flags != 0 ? 1 : 2;
            SelectHdrDriverFlagsRaw(flags);
            HdrAllow = RawOf(HdrAllowDef, 0) != 0;
            GameFilters = RawOf(GameFiltersDef, 0) != 0;

            var peak = RawOf(HdrPeakDef, 0);
            PeakBrightness = ExplicitOf(HdrPeakDef) && peak is >= 400 and <= 2000 ? peak : 1000;

            var middleGrey = RawOf(HdrMiddleGreyDef, 0);
            MiddleGrey = ExplicitOf(HdrMiddleGreyDef) && middleGrey is >= 1 and <= 200
                ? Math.Clamp(middleGrey, 10, 100)
                : 44;

            var contrastRaw = RawOf(HdrContrastDef, 0);
            Contrast = ExplicitOf(HdrContrastDef) && contrastRaw is >= 100 and <= 200 ? contrastRaw - 100 : 25;

            Saturation = ExplicitOf(HdrSaturationDef)
                ? Math.Clamp(ValueCodec.Decode(RawOf(HdrSaturationDef, 0xFFFFFFE7), HdrSaturationDef), -100, 100)
                : -25;

            DvEnabled = RawOf(DvEnableDef, 0) != 0;
            DvIntensity = ExplicitOf(DvIntensityDef) ? Math.Clamp(RawOf(DvIntensityDef, 50), 0, 100) : 50;
            DvSaturation = ExplicitOf(DvSaturationDef) ? Math.Clamp(RawOf(DvSaturationDef, 50), 0, 100) : 50;
        }
        finally
        {
            _loading = false;
            ResetDirty();
            OnPropertyChanged(nameof(ClassicFiltersEnabled));
            OnPropertyChanged(nameof(ToggleFiltersText));
            OnPropertyChanged(nameof(ClassicFiltersStateText));
            OnPropertyChanged(nameof(ClassicFiltersListVisibility));
            OnPropertyChanged(nameof(CanUnlockFilters));
        }
    }

    private List<(SettingDefinition Definition, uint Value)> BuildWrites()
    {
        var writes = new List<(SettingDefinition, uint)>();
        if (!_hasSnapshot)
            return writes;

        var loadedMode = LoadedMode();

        void Add(SettingDefinition definition, uint value)
        {
            if (!_snapshot.TryGetValue(definition.Id, out var current) || current.Raw != value)
                writes.Add((definition, value));
        }

        void AddAlways(SettingDefinition definition, uint value)
            => writes.Add((definition, value));

        void AddToneRows()
        {
            AddAlways(HdrPeakDef, (uint)Math.Round(PeakBrightness));
            AddAlways(HdrMiddleGreyDef, (uint)Math.Round(MiddleGrey));
            AddAlways(HdrContrastDef, (uint)(Math.Round(Contrast) + 100));
            AddAlways(HdrSaturationDef, ValueCodec.Encode((long)Math.Round(Saturation), HdrSaturationDef));
        }

        if (HdrModeIndex != loadedMode)
        {
            switch (HdrModeIndex)
            {
                case 0:
                    AddAlways(HdrEnableDef, 0);
                    break;
                case 1:
                    AddAlways(HdrEnableDef, 1);
                    AddAlways(HdrFlagsDef, _hdrDriverFlagsRaw);
                    AddAlways(HdrAllowDef, 1);
                    AddAlways(GameFiltersDef, 1);
                    break;
                case 2:
                    AddAlways(HdrEnableDef, 1);
                    if (RawOf(HdrFlagsDef, 0) != 0)
                        AddAlways(HdrFlagsDef, 0);
                    AddToneRows();
                    break;
            }
        }
        else if (HdrModeIndex == 1)
        {
            if (_hdrFlagsDirty)
                Add(HdrFlagsDef, _hdrDriverFlagsRaw);
            if (_allowDirty)
                AddAlways(HdrAllowDef, HdrAllow ? 1u : 0u);
            if (_gameFiltersDirty)
                AddAlways(GameFiltersDef, GameFilters ? 1u : 0u);
        }
        else if (HdrModeIndex == 0)
        {
            // Stored non-zero flags can be cleared while RTX HDR stays Off.
            if (_hdrFlagsDirty)
                Add(HdrFlagsDef, _hdrDriverFlagsRaw);
        }
        else if (HdrModeIndex == 2 && (_peakDirty || _middleDirty || _contrastDirty || _saturationDirty))
        {
            AddToneRows();
        }

        if (_dvEnabledDirty)
            Add(DvEnableDef, DvEnabled ? 1u : 0u);
        if (_dvIntensityDirty)
            Add(DvIntensityDef, (uint)Math.Round(DvIntensity));
        if (_dvSaturationDirty)
            Add(DvSaturationDef, (uint)Math.Round(DvSaturation));

        return writes;
    }

    private int LoadedMode()
    {
        var enable = RawOf(HdrEnableDef, 0);
        if (enable == 0)
            return 0;
        return RawOf(HdrFlagsDef, 0) != 0 ? 1 : 2;
    }

    /// <summary>Selects the pending driver-flags option, adding a "Custom (0xNN)" entry when the raw value is unknown.</summary>
    private void SelectHdrDriverFlagsRaw(uint raw)
    {
        var option = HdrDriverFlagsOptions.FirstOrDefault(item => item.Raw == raw);
        if (option is null)
        {
            option = new HdrDriverFlagsOption(raw, $"Custom (0x{raw:X2})");
            HdrDriverFlagsOptions.Add(option);
        }

        _hdrDriverFlagsRaw = raw;
        SelectedHdrDriverFlagsOption = option;
    }

    private void RaiseResetAvailability()
    {
        OnPropertyChanged(nameof(CanResetRtxHdr));
        OnPropertyChanged(nameof(CanResetDynamicVibrance));
    }

    private uint RawOf(SettingDefinition definition, uint fallback)
        => _snapshot.TryGetValue(definition.Id, out var value) ? value.Raw : fallback;

    private bool ExplicitOf(SettingDefinition definition)
        => _snapshot.TryGetValue(definition.Id, out var value) && value.Explicit;

    private void ResetDirty()
    {
        _allowDirty = false;
        _hdrFlagsDirty = false;
        _gameFiltersDirty = false;
        _peakDirty = false;
        _middleDirty = false;
        _contrastDirty = false;
        _saturationDirty = false;
        _dvEnabledDirty = false;
        _dvIntensityDirty = false;
        _dvSaturationDirty = false;
    }

    private void UpdateProfileCount()
    {
        var visible = ProfilesView.Cast<ProfileListItem>().Count();
        ProfileCountText = $"{visible} of {Profiles.Count} profiles";
    }

    private void UpdateGamesCount()
    {
        var visible = GamesView.Cast<GameListItem>().Count();
        var hidden = Games.Count(game => game.IsHidden);
        GamesCountText = hidden == 0
            ? $"{visible} of {Games.Count} programs"
            : ShowHidden
                ? $"{visible} of {Games.Count} programs · showing {hidden} hidden"
                : $"{visible} of {Games.Count} programs · {hidden} hidden";
    }

    private void TrackSettingsRows(IReadOnlyList<SettingRow> rows)
    {
        foreach (var row in _trackedSettings)
            row.PropertyChanged -= OnSettingRowChanged;

        _trackedSettings.Clear();
        foreach (var row in rows)
        {
            row.PropertyChanged += OnSettingRowChanged;
            _trackedSettings.Add(row);
        }

        RaiseSettingsAggregates();
    }

    private void OnSettingRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingRow.IsDirty) or nameof(SettingRow.Invalid) or nameof(SettingRow.EditRaw))
            RaiseSettingsAggregates();
    }

    private void RaiseSettingsAggregates()
    {
        OnPropertyChanged(nameof(PendingSettingWrites));
        OnPropertyChanged(nameof(ApplySettingsText));
        OnPropertyChanged(nameof(CanApplySettings));
    }

    private void UpdateSettingsCount()
    {
        var visible = SettingsView.Cast<SettingRow>().Count();
        SettingsCountText = visible == ProfileSettings.Count
            ? $"{ProfileSettings.Count} setting(s)"
            : $"{visible} of {ProfileSettings.Count} setting(s)";
    }
}
