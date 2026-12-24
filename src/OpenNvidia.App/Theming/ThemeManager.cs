using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace OpenNvidia.App.Theming;

public static class ThemeManager
{
    public const string Dark = "Dark";
    public const string Light = "Light";

    /// <summary>Test hook: redirect settings persistence to an isolated directory.</summary>
    internal static string? SettingsDirectoryOverride { get; set; }

    private static string SettingsPath => Path.Combine(
        SettingsDirectoryOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OpenNvidia"),
        "gui-settings.json");

    private static string SettingsBackupPath => SettingsPath + ".bak";

    private static readonly object SettingsLock = new();

    /// <summary>Raised after <see cref="Apply"/> switches the active theme.</summary>
    public static event Action? ThemeApplied;

    public static string Current { get; private set; } = Dark;

    private static bool _autoSelectGame;

    private static int _trayBehavior = 1;

    private static string _overlayHotkey = "Ctrl+Alt+Z";

    /// <summary>Persisted global overlay hotkey label (e.g. Ctrl+Alt+Z).</summary>
    public static string OverlayHotkey => _overlayHotkey;

    /// <summary>Persists the overlay hotkey label.</summary>
    public static void SetOverlayHotkey(string label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return;
        label = label.Trim();
        if (_overlayHotkey == label)
            return;
        _overlayHotkey = label;
        Save();
    }

    /// <summary>
    /// Remembered title-bar tray behavior: 1 = minimize to tray only,
    /// 2 = close to tray, 3 = normal (minimize to taskbar, close exits).
    /// Persisted in gui-settings.json with the theme.
    /// </summary>
    public static int TrayBehavior => _trayBehavior;

    /// <summary>Current tray behavior order; 2 reordered 1=normal, 2=minimize to tray, 3=exit to tray.</summary>
    public const int CurrentTrayBehaviorOrder = 2;

    /// <summary>Persists the tray-behavior mode (clamped to 1..3).</summary>
    public static void SetTrayBehavior(int value)
    {
        value = value is >= 1 and <= 3 ? value : 1;
        if (_trayBehavior == value)
            return;
        _trayBehavior = value;
        Save();
    }

    private static bool _experimentalFeatures;

    /// <summary>Remembered Experimental toggle (RTX HDR card experimental options).</summary>
    public static bool ExperimentalFeatures => _experimentalFeatures;

    /// <summary>Persists the Experimental toggle so it is restored on the next start.</summary>
    public static void SetExperimentalFeatures(bool value)
    {
        if (_experimentalFeatures == value)
            return;
        _experimentalFeatures = value;
        Save();
    }

    /// <summary>Remembered Games-tab Auto toggle (persisted in gui-settings.json with the theme).</summary>
    public static bool AutoSelectGame => _autoSelectGame;

    /// <summary>Persists the Games-tab Auto toggle so it is restored on the next start.</summary>
    public static void SetAutoSelectGame(bool value)
    {
        if (_autoSelectGame == value)
            return;
        _autoSelectGame = value;
        Save();
    }

    private static Dictionary<string, bool> _liveFiltersByGame = new(StringComparer.OrdinalIgnoreCase);

    private static bool _previewSelectedFilter;

    private static bool _claimNvCamera;

    private static bool _noSplashScreen;

    private static bool _startMinimized;

    private static bool _rtxHdrExpanded = true;

    private static bool _dynamicVibranceExpanded = true;

    private static bool _classicFiltersExpanded = true;

    /// <summary>Remembered RTX HDR section expander state (default expanded).</summary>
    public static bool RtxHdrExpanded => _rtxHdrExpanded;

    public static void SetRtxHdrExpanded(bool value)
    {
        if (_rtxHdrExpanded == value)
            return;
        _rtxHdrExpanded = value;
        Save();
    }

    /// <summary>Remembered RTX Dynamic Vibrance section expander state (default expanded).</summary>
    public static bool DynamicVibranceExpanded => _dynamicVibranceExpanded;

    public static void SetDynamicVibranceExpanded(bool value)
    {
        if (_dynamicVibranceExpanded == value)
            return;
        _dynamicVibranceExpanded = value;
        Save();
    }

    /// <summary>Remembered Classic filters section expander state (default expanded).</summary>
    public static bool ClassicFiltersExpanded => _classicFiltersExpanded;

    public static void SetClassicFiltersExpanded(bool value)
    {
        if (_classicFiltersExpanded == value)
            return;
        _classicFiltersExpanded = value;
        Save();
    }

    /// <summary>Remembered Live-filters Claim NvCamera checkmark (persisted with the theme/Auto settings).</summary>
    public static bool ClaimNvCamera => _claimNvCamera;

    /// <summary>Persists the Live-filters Claim NvCamera checkmark so it is restored on the next start.</summary>
    public static void SetClaimNvCamera(bool value)
    {
        if (_claimNvCamera == value)
            return;
        _claimNvCamera = value;
        Save();
    }

    /// <summary>Skip the startup splash window when nvoc-gui launches.</summary>
    public static bool NoSplashScreen => _noSplashScreen;

    public static void SetNoSplashScreen(bool value)
    {
        if (_noSplashScreen == value)
            return;
        _noSplashScreen = value;
        Save();
    }

    /// <summary>Start hidden in the notification area instead of showing the main window.</summary>
    public static bool StartMinimized => _startMinimized;

    public static void SetStartMinimized(bool value)
    {
        if (_startMinimized == value)
            return;
        _startMinimized = value;
        Save();
    }

    private static bool _checkForUpdates = true;

    private static DateTimeOffset? _lastUpdateCheckUtc;

    private static int _updateCheckIntervalHours = 3;

    private static bool _autoCheckDrivers = true;

    private static int _driverCheckIntervalHours = 6;

    private static DateTimeOffset? _lastDriverCheckUtc;

    /// <summary>Automatic NVIDIA driver-check interval in hours (default 6).</summary>
    public static int DriverCheckIntervalHours => _driverCheckIntervalHours;

    /// <summary>Persists the automatic NVIDIA driver-check interval (clamped 1..168 hours).</summary>
    public static void SetDriverCheckIntervalHours(int value)
    {
        value = value is >= 1 and <= 168 ? value : 6;
        if (_driverCheckIntervalHours == value)
            return;
        _driverCheckIntervalHours = value;
        Save();
    }

    /// <summary>Automatic anonymous NVIDIA driver-update check (default on).</summary>
    public static bool AutoCheckDrivers => _autoCheckDrivers;

    /// <summary>Persists the automatic NVIDIA driver-update check toggle.</summary>
    public static void SetAutoCheckDrivers(bool value)
    {
        if (_autoCheckDrivers == value)
            return;
        _autoCheckDrivers = value;
        Save();
    }

    /// <summary>When the last NVIDIA driver-feed check completed (UTC).</summary>
    public static DateTimeOffset? LastDriverCheckUtc => _lastDriverCheckUtc;

    /// <summary>Records a driver-feed check completion for the 6-hour auto-check throttle.</summary>
    public static void SetLastDriverCheckUtc(DateTimeOffset value)
    {
        _lastDriverCheckUtc = value.ToUniversalTime();
        Save();
    }

    /// <summary>Automatic release-check interval in hours (default 3).</summary>
    public static int UpdateCheckIntervalHours => _updateCheckIntervalHours;

    /// <summary>Persists the automatic release-check interval (clamped 1..168 hours).</summary>
    public static void SetUpdateCheckIntervalHours(int value)
    {
        value = value is >= 1 and <= 168 ? value : 3;
        if (_updateCheckIntervalHours == value)
            return;
        _updateCheckIntervalHours = value;
        Save();
    }

    /// <summary>Remembered Options toggle for automatic GitHub release checks (default on).</summary>
    public static bool CheckForUpdates => _checkForUpdates;

    /// <summary>Persists the automatic update-check toggle.</summary>
    public static void SetCheckForUpdates(bool value)
    {
        if (_checkForUpdates == value)
            return;
        _checkForUpdates = value;
        Save();
    }

    /// <summary>When the last anonymous release check completed (UTC), if ever.</summary>
    public static DateTimeOffset? LastUpdateCheckUtc => _lastUpdateCheckUtc;

    /// <summary>Records a completed release check so automatic checks stay at most once per 3 hours.</summary>
    public static void SetLastUpdateCheckUtc(DateTimeOffset value)
    {
        _lastUpdateCheckUtc = value.ToUniversalTime();
        Save();
    }

    /// <summary>Remembered Live-filters Preview checkmark (persisted with the theme/Auto settings).</summary>
    public static bool PreviewSelectedFilter => _previewSelectedFilter;

    /// <summary>Persists the Live-filters Preview checkmark so it is restored on the next start.</summary>
    public static void SetPreviewSelectedFilter(bool value)
    {
        if (_previewSelectedFilter == value)
            return;
        _previewSelectedFilter = value;
        Save();
    }

    /// <summary>
    /// Whether Live filters were last enabled for the game identified by
    /// <paramref name="key"/> (exe path when known, otherwise exe name), so the
    /// session can reconnect automatically when that game is detected again.
    /// </summary>
    public static bool LiveFiltersEnabledFor(string key)
        => !string.IsNullOrWhiteSpace(key) && (_liveFiltersByGame.TryGetValue(key, out bool enabled) && enabled);

    /// <summary>Remembers the enabled/disabled Live-filters state for one game.</summary>
    public static void SetLiveFiltersEnabled(string key, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;
        if (_liveFiltersByGame.TryGetValue(key, out bool current) && current == enabled)
            return;
        _liveFiltersByGame[key] = enabled;
        Save();
    }

    public static void Initialize()
    {
        Reload();
        ApplyToResources(Current);
    }

    /// <summary>Reloads persisted settings without touching the UI palette (test hook).</summary>
    internal static void Reload()
    {
        Current = Load();
    }

    public static void Apply(string theme)
    {
        Current = string.Equals(theme, Light, StringComparison.OrdinalIgnoreCase) ? Light : Dark;
        ApplyToResources(Current);
        ApplyTitleBarToMainWindow();
        ThemeApplied?.Invoke();
    }

    public static void Save()
    {
        lock (SettingsLock)
        {
            try
            {
                string? directory = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrWhiteSpace(directory))
                    Directory.CreateDirectory(directory);
                string json = JsonSerializer.Serialize(new GuiSettings
                {
                    Theme = Current,
                    AutoSelectGame = _autoSelectGame,
                    ExperimentalFeatures = _experimentalFeatures,
                    PreviewSelectedFilter = _previewSelectedFilter,
                    ClaimNvCamera = _claimNvCamera,
                    NoSplashScreen = _noSplashScreen,
                    StartMinimized = _startMinimized,
                    RtxHdrExpanded = _rtxHdrExpanded,
                    DynamicVibranceExpanded = _dynamicVibranceExpanded,
                    ClassicFiltersExpanded = _classicFiltersExpanded,
                    CheckForUpdates = _checkForUpdates,
                    UpdateCheckIntervalHours = _updateCheckIntervalHours,
                    LastUpdateCheckUtc = _lastUpdateCheckUtc,
                    AutoCheckDrivers = _autoCheckDrivers,
                    DriverCheckIntervalHours = _driverCheckIntervalHours,
                    LastDriverCheckUtc = _lastDriverCheckUtc,
                    TrayBehavior = _trayBehavior,
                    TrayBehaviorOrder = CurrentTrayBehaviorOrder,
                    OverlayHotkey = _overlayHotkey,
                    LiveFiltersEnabledByGame = _liveFiltersByGame,
                });
                string tempPath = SettingsPath + ".tmp";
                File.WriteAllText(tempPath, json);
                if (File.Exists(SettingsPath))
                    File.Copy(SettingsPath, SettingsBackupPath, overwrite: true);
                File.Move(tempPath, SettingsPath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // Settings persistence is best-effort.
            }
        }
    }

    public static void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;

        var dark = Current == Dark ? 1 : 0;
        var cornerPreference = 2; // DWMWCP_ROUND
        try
        {
            _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            _ = DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
            _ = DwmSetWindowAttribute(handle, 33, ref cornerPreference, sizeof(int));
        }
        catch (DllNotFoundException)
        {
            // Older Windows without dwmapi; title bar keeps the system theme.
        }
        catch (EntryPointNotFoundException)
        {
            // Older dwmapi; title bar keeps the system theme.
        }
    }

    private static void ApplyTitleBarToMainWindow()
    {
        if (Application.Current?.MainWindow is { } window)
            ApplyTitleBar(window);
    }

    private static void ApplyToResources(string theme)
    {
        var resources = Application.Current?.Resources;
        if (resources is null)
            return;

        if (theme == Dark)
        {
            Set(resources, "WindowBackgroundBrush", "#121212");
            Set(resources, "CardBrush", "#1B1B1B");
            Set(resources, "CardBorderBrush", "#2F2F2F");
            Set(resources, "SubtleBrush", "#222222");
            Set(resources, "InkBrush", "#ECECEC");
            Set(resources, "MutedBrush", "#9B9B9B");
            Set(resources, "AccentBrush", "#76B900");
            Set(resources, "AccentHoverBrush", "#8BD000");
            Set(resources, "AccentPressedBrush", "#5E9400");
            Set(resources, "AccentTextBrush", "#0C0C0C");
            Set(resources, "HeaderBrush", "#0E0E0E");
            Set(resources, "HeaderTextBrush", "#F5F5F5");
            Set(resources, "HeaderMutedBrush", "#A0A0A0");
            Set(resources, "InputBrush", "#242424");
            Set(resources, "InputBorderBrush", "#3A3A3A");
            Set(resources, "ButtonBrush", "#2B2B2B");
            Set(resources, "ButtonBorderBrush", "#3A3A3A");
            Set(resources, "ButtonHoverBrush", "#363636");
            Set(resources, "ButtonPressedBrush", "#1F1F1F");
            Set(resources, "SelectionBrush", "#2C3C1C");
            Set(resources, "StatusBarBrush", "#0F0F0F");
            Set(resources, "OrangeBrush", "#F59E0B");
        }
        else
        {
            Set(resources, "WindowBackgroundBrush", "#F3F4F6");
            Set(resources, "CardBrush", "#FFFFFF");
            Set(resources, "CardBorderBrush", "#E5E7EB");
            Set(resources, "SubtleBrush", "#F9FAFB");
            Set(resources, "InkBrush", "#111827");
            Set(resources, "MutedBrush", "#6B7280");
            Set(resources, "AccentBrush", "#2563EB");
            Set(resources, "AccentHoverBrush", "#3B82F6");
            Set(resources, "AccentPressedBrush", "#1D4ED8");
            Set(resources, "AccentTextBrush", "#FFFFFF");
            Set(resources, "HeaderBrush", "#111827");
            Set(resources, "HeaderTextBrush", "#F9FAFB");
            Set(resources, "HeaderMutedBrush", "#9CA3AF");
            Set(resources, "InputBrush", "#FFFFFF");
            Set(resources, "InputBorderBrush", "#D1D5DB");
            Set(resources, "ButtonBrush", "#FFFFFF");
            Set(resources, "ButtonBorderBrush", "#D1D5DB");
            Set(resources, "ButtonHoverBrush", "#F3F4F6");
            Set(resources, "ButtonPressedBrush", "#E5E7EB");
            Set(resources, "SelectionBrush", "#DBEAFE");
            Set(resources, "StatusBarBrush", "#FFFFFF");
            Set(resources, "OrangeBrush", "#D97706");
        }
    }

    private static void Set(ResourceDictionary resources, string key, string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        resources[key] = brush;
    }

    private static string Load()
    {
        ResetDefaults();
        if (!File.Exists(SettingsPath) && !File.Exists(SettingsBackupPath))
            return Dark;

        GuiSettings? settings = ReadSettings(SettingsPath);
        if (settings is null && File.Exists(SettingsBackupPath))
        {
            settings = ReadSettings(SettingsBackupPath);
            if (settings is not null)
            {
                try
                {
                    File.Copy(SettingsBackupPath, SettingsPath, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    // Keep using the recovered backup in memory.
                }
            }
        }

        if (settings is null)
            return Dark;

        _autoSelectGame = settings.AutoSelectGame;
        _experimentalFeatures = settings.ExperimentalFeatures;
        _previewSelectedFilter = settings.PreviewSelectedFilter;
        _claimNvCamera = settings.ClaimNvCamera;
        _noSplashScreen = settings.NoSplashScreen;
        _startMinimized = settings.StartMinimized;
        _rtxHdrExpanded = settings.RtxHdrExpanded;
        _dynamicVibranceExpanded = settings.DynamicVibranceExpanded;
        _classicFiltersExpanded = settings.ClassicFiltersExpanded;
        _checkForUpdates = settings.CheckForUpdates;
        _updateCheckIntervalHours = settings.UpdateCheckIntervalHours is >= 1 and <= 168
            ? settings.UpdateCheckIntervalHours
            : 3;
        _lastUpdateCheckUtc = settings.LastUpdateCheckUtc;
        _autoCheckDrivers = settings.AutoCheckDrivers;
        _driverCheckIntervalHours = settings.DriverCheckIntervalHours is >= 1 and <= 168
            ? settings.DriverCheckIntervalHours
            : 6;
        _lastDriverCheckUtc = settings.LastDriverCheckUtc;
        _overlayHotkey = string.IsNullOrWhiteSpace(settings.OverlayHotkey)
            ? "Ctrl+Alt+Z"
            : settings.OverlayHotkey.Trim();
        int tray = settings.TrayBehavior is >= 1 and <= 3 ? settings.TrayBehavior : 1;
        if (settings.TrayBehaviorOrder < CurrentTrayBehaviorOrder)
        {
            // Order 1 -> 2 migration: old 1 (min trim) -> 2; old 2 (close tray) -> 3; old 3 (normal) -> 1.
            tray = tray switch { 1 => 2, 2 => 3, _ => 1 };
        }
        _trayBehavior = tray;
        _liveFiltersByGame = settings.LiveFiltersEnabledByGame is { } saved
            ? new Dictionary<string, bool>(saved, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        return settings.Theme == Light ? Light : Dark;
    }

    private static GuiSettings? ReadSettings(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            return JsonSerializer.Deserialize<GuiSettings>(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void ResetDefaults()
    {
        _autoSelectGame = false;
        _experimentalFeatures = false;
        _previewSelectedFilter = false;
        _claimNvCamera = false;
        _noSplashScreen = false;
        _startMinimized = false;
        _rtxHdrExpanded = true;
        _dynamicVibranceExpanded = true;
        _classicFiltersExpanded = true;
        _checkForUpdates = true;
        _updateCheckIntervalHours = 3;
        _lastUpdateCheckUtc = null;
        _autoCheckDrivers = true;
        _driverCheckIntervalHours = 6;
        _lastDriverCheckUtc = null;
        _trayBehavior = 1;
        _overlayHotkey = "Ctrl+Alt+Z";
        _liveFiltersByGame = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class GuiSettings
    {
        public string Theme { get; set; } = Dark;

        public bool AutoSelectGame { get; set; }

        public bool ExperimentalFeatures { get; set; }

        public bool PreviewSelectedFilter { get; set; }

        public bool ClaimNvCamera { get; set; }

        public bool NoSplashScreen { get; set; }

        public bool StartMinimized { get; set; }

        public bool RtxHdrExpanded { get; set; } = true;

        public bool DynamicVibranceExpanded { get; set; } = true;

        public bool ClassicFiltersExpanded { get; set; } = true;

        public bool CheckForUpdates { get; set; } = true;

        public int UpdateCheckIntervalHours { get; set; } = 3;

        public DateTimeOffset? LastUpdateCheckUtc { get; set; }

        public bool AutoCheckDrivers { get; set; } = true;

        public int DriverCheckIntervalHours { get; set; } = 6;

        public DateTimeOffset? LastDriverCheckUtc { get; set; }

        public int TrayBehavior { get; set; } = 1;

        public int TrayBehaviorOrder { get; set; } = 1;

        public string OverlayHotkey { get; set; } = "Ctrl+Alt+Z";

        public Dictionary<string, bool> LiveFiltersEnabledByGame { get; set; } = new();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
