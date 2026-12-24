using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenNvidia.App.Theming;
using OpenNvidia.App.ViewModels;
using OpenNvidia.Cli;
using OpenNvidia.Core.Display;
using OpenNvidia.Core.Drivers;
using OpenNvidia.Core.Hdr;
using OpenNvidia.Core.Hosts;
using OpenNvidia.Core.NvCamera;
using OpenNvidia.Core.Programs;
using OpenNvidia.Core.Safety;
using OpenNvidia.Core.Settings;
using OpenNvidia.Core.Startup;
using OpenNvidia.Core.Updates;

namespace OpenNvidia.Tests;

internal static class Program
{
    private static int _passed;
    private static readonly List<string> Failures = new();

    [STAThread]
    public static int Main()
    {
        Run("catalog ids", TestCatalogIds);
        Run("catalog lookup", TestCatalogLookup);
        Run("catalog elevation", TestCatalogElevation);
        Run("setting discovery", TestSettingDiscovery);
        Run("codec booleans", TestCodecBooleans);
        Run("codec signed", TestCodecSigned);
        Run("codec hex", TestCodecHex);
        Run("codec ranges", TestCodecRanges);
        Run("codec labels", TestCodecLabels);
        Run("codec formatting", TestCodecFormatting);
        Run("hdr paper white", TestPaperWhite);
        Run("hdr middle grey", TestMiddleGrey);
        Run("hdr contrast mapping", TestContrastMapping);
        Run("hdr peak plateau", TestPeakPlateau);
        Run("hdr tone rows", TestToneRows);
        Run("game guard enum", TestGameGuard);
        Run("scan roots", TestScanRoots);
        Run("scan executables", TestScanExecutables);
        Run("name overlap", TestNameOverlap);
        Run("profile token filter", TestProfileTokenFilter);
        Run("hidden program keys", TestHiddenProgramKeys);
        Run("setting value text", TestSettingValueText);
        Run("driver setting editability", TestDriverSettingEditability);
        Run("curated settings", TestCuratedSettings);
        Run("setting labels", TestSettingLabels);
        Run("leveldb log", TestLevelDbLog);
        Run("classic filter catalog", TestClassicFilterCatalog);
        Run("classic preset slots", TestClassicPresetSlots);
        Run("classic preset add remove", TestClassicPresetAddRemove);
        Run("classic preset reorder", TestClassicPresetReorder);
        Run("classic preset sliders", TestClassicPresetSliders);
        Run("classic preset booleans", TestClassicPresetBooleans);
        Run("classic preset roundtrip", TestClassicPresetRoundTrip);
        Run("filter store io", TestFilterStoreIo);
        Run("bus message roundtrip", TestBusMessageRoundTrip);
        Run("bus message required fields", TestBusMessageRequiredFields);
        Run("bus message unknown fields", TestBusMessageUnknownFields);
        Run("bus message malformed", TestBusMessageMalformed);
        Run("ansel ipc request envelope", TestAnselIpcRequestEnvelope);
        Run("ansel ipc response parse", TestAnselIpcResponseParse);
        Run("windows hdr bitfields", TestWindowsHdrBitfields);
        Run("rtx hdr unlock proxy files", TestRtxHdrUnlock);
        Run("update version compare", TestUpdateVersionCompare);
        Run("update release parse", TestUpdateReleaseParse);
        Run("startup registration quoting", TestStartupRegistrationQuoting);
        Run("driver feed device key", TestDriverFeedDeviceKey);
        Run("driver feed version compare", TestDriverFeedVersionCompare);
        Run("driver feed response parse", TestDriverFeedResponseParse);
        Run("nvidia driver restart command", TestNvidiaDriverRestart);
        Run("cli options parser", TestCliOptionsParser);
        Run("theme settings persistence", TestThemeManagerPersistence);
        Run("view model unsaved-change guards", TestViewModelUnsavedGuards);
        Run("nvidia app uninstaller detection", TestNvidiaAppUninstaller);
        Run("start menu shortcut", TestStartMenuShortcut);
        Run("nvtopps plugin decode", TestNvToppsPlugin);
        Run("nvidia telemetry hosts block", TestNvidiaTelemetryHosts);

        Console.WriteLine();
        Console.WriteLine($"{_passed} passed, {Failures.Count} failed");
        foreach (var failure in Failures)
            Console.WriteLine("FAIL " + failure);
        return Failures.Count == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"ok   {name}");
        }
        catch (Exception ex)
        {
            Failures.Add($"{name}: {ex.Message}");
            Console.WriteLine($"FAIL {name}: {ex.Message}");
        }
    }

    private static void TestWindowsHdrBitfields()
    {
        WindowsHdr.DecodeAdvancedColorInfo2(0x31, out bool supported, out bool enabled);
        True(supported && enabled, "info2 HDR supported + user enabled");

        WindowsHdr.DecodeAdvancedColorInfo2(0x11, out supported, out enabled);
        True(supported && !enabled, "info2 HDR supported + disabled");

        WindowsHdr.DecodeAdvancedColorInfo2(0x01, out supported, out enabled);
        True(!supported && !enabled, "info2 advanced color without HDR support");

        WindowsHdr.DecodeAdvancedColorInfo2(0x39, out supported, out enabled);
        True(supported && enabled, "info2 HDR bits ignore unrelated advanced-color bits");

        WindowsHdr.DecodeAdvancedColorInfo(0x03, out supported, out enabled);
        True(supported && enabled, "legacy advanced color supported + enabled");

        WindowsHdr.DecodeAdvancedColorInfo(0x01, out supported, out enabled);
        True(supported && !enabled, "legacy advanced color supported + disabled");

        WindowsHdr.DecodeAdvancedColorInfo(0x04, out supported, out enabled);
        True(!supported && !enabled, "legacy advanced color unsupported");
    }

    private static void TestUpdateVersionCompare()
    {
        Equal("0.3.0", UpdateChecker.MajorMinorPatch("0.3.0.26+7a0cc53"), "local build normalizes to public version");
        Equal("0.3.0", UpdateChecker.MajorMinorPatch("v0.3.0"), "v-prefix trimmed");
        True(UpdateChecker.IsNewer("0.3.0.26+hash", "0.3.1"), "patch newer");
        True(UpdateChecker.IsNewer("0.3.0.26+hash", "0.4.0"), "minor newer");
        True(UpdateChecker.IsNewer("0.3.0.26+hash", "1.0.0"), "major newer");
        True(!UpdateChecker.IsNewer("0.3.0.26+hash", "0.3.0"), "same release is not newer");
        True(!UpdateChecker.IsNewer("0.3.0.26+hash", "0.2.9"), "older release is not newer");
        True(!UpdateChecker.IsNewer("bad", "0.0.0"), "malformed current does not crash");
        Equal("https://api.github.com/repos/rugabunda/open-nvidia-app/releases/latest",
            UpdateChecker.LatestReleaseApiUrl, "anonymous public releases endpoint");
    }

    private static void TestUpdateReleaseParse()
    {
        const string json = """
        {
          "tag_name": "v0.3.1",
          "html_url": "https://github.com/rugabunda/open-nvidia-app/releases/tag/v0.3.1",
          "name": "Open NVIDIA App 0.3.1",
          "body": "## What's new\n- Update card changelog",
          "draft": false,
          "prerelease": false
        }
        """;
        ReleaseInfo? info = UpdateChecker.ParseLatestRelease(json);
        True(info is not null, "release parsed");
        Equal("v0.3.1", info!.Tag, "tag");
        Equal("0.3.1", info.Version, "version");
        Equal("https://github.com/rugabunda/open-nvidia-app/releases/tag/v0.3.1", info.Url, "url");
        Equal("Open NVIDIA App 0.3.1", info.Name, "name");
        Equal("## What's new\n- Update card changelog", info.Body, "release body changelog");
        True(UpdateChecker.ParseLatestRelease("""{"tag_name":""}""") is null, "missing url rejected");
        True(UpdateChecker.ParseLatestRelease("[]") is null, "array rejected");
        Throws<JsonException>(() => UpdateChecker.ParseLatestRelease("not json"), "malformed json rejected");
    }

    private static void TestStartupRegistrationQuoting()
    {
        Equal("\"C:\\Program Files\\Open NVIDIA App\\nvoc-gui.exe\"",
            StartupRegistration.QuoteExecutable(@"C:\Program Files\Open NVIDIA App\nvoc-gui.exe"), "path with spaces quoted");
        Equal("\"D:\\games\\nvoc-gui.exe\"",
            StartupRegistration.QuoteExecutable(@"D:\games\nvoc-gui.exe"), "simple path quoted");
        Equal("\"D:\\games\\nvoc-gui.exe\" --startup",
            StartupRegistration.BuildCommand(@"D:\games\nvoc-gui.exe"), "startup argument appended");
        Equal("OpenNvidiaApp", StartupRegistration.ValueName, "Run value name");
        Equal(@"Software\Microsoft\Windows\CurrentVersion\Run", StartupRegistration.RunKeyPath, "Run key path");
    }

    private static void TestStartMenuShortcut()
    {
        string root = Path.Combine(Path.GetTempPath(), "nvoc-shortcut-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string link = Path.Combine(root, StartMenuShortcut.ShortcutFileName);
            string target = typeof(StartMenuShortcut).Assembly.Location;
            string created = StartMenuShortcut.Create(link, target, description: "Open NVIDIA App test");
            Equal(link, created, "shortcut path returned");
            True(File.Exists(link), "start menu shortcut file created");
            True(new FileInfo(link).Length > 0, "shortcut file non-empty");
            string overwritten = StartMenuShortcut.Create(link, target, "--startup", "Open NVIDIA App test");
            Equal(link, overwritten, "shortcut can be replaced");
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
            }
        }
    }

    private static void TestDriverFeedDeviceKey()
    {
        Equal("2208_10DE_3955_3842",
            DriverFeed.BuildDeviceKey("0x220810DE", "0x39553842"), "RTX 3080 Ti PCI key");
        Equal("1B80_10DE_119E_10DE",
            DriverFeed.BuildDeviceKey("0x1B8010DE", "0x119E10DE"), "laptop PCI key");
        True(DriverFeed.BuildDeviceKey("bad", "0x39553842") is null, "malformed device id rejected");
        True(DriverFeed.BuildDeviceKey(null, null) is null, "missing PCI ids rejected");
    }

    private static void TestDriverFeedVersionCompare()
    {
        True(DriverFeed.IsNewer("621.47", "621.48"), "patch part newer");
        True(DriverFeed.IsNewer("621.47", "622.00"), "minor version newer");
        True(DriverFeed.IsNewer("620.99", "621.47"), "version newer");
        True(!DriverFeed.IsNewer("621.47", "621.47"), "same version not newer");
        True(!DriverFeed.IsNewer("621.47", "620.99"), "older not newer");
        True(DriverFeed.IsNewer(null, "621.47"), "unknown installed is treated as update available");
    }

    private static void TestDriverFeedResponseParse()
    {
        const string json = """
        {
          "DriverAttributes": {
            "NameLocalized": "GeForce Game Ready Driver",
            "Version": "621.47",
            "ReleaseDateTime": "2026-12-01T00:00:00+0000",
            "DownloadURL": "https://example.invalid/621.47.exe",
            "DetailsURL": "https://example.invalid/details/288950/",
            "IsWHQL": 1,
            "IsBeta": 0
          }
        }
        """;
        NvidiaDriverInfo? driver = DriverFeed.ParseResponse(json);
        True(driver is not null, "driver response parsed");
        Equal("GeForce Game Ready Driver", driver!.Name, "driver name");
        Equal("621.47", driver.Version, "driver version");
        True(driver.Released is not null && driver.Released.Value.Year == 2026, "release date parsed");
        Equal("https://example.invalid/621.47.exe", driver.DownloadUrl, "download url");
        Equal("https://example.invalid/details/288950/", driver.DetailsUrl, "details url");
        True(driver.IsWhql && !driver.IsBeta && !driver.IsStudio, "badges");
        NvidiaDriverInfo? studio = DriverFeed.ParseResponse(json, studio: true);
        True(studio is not null && studio.IsStudio, "studio flag retained");
        True(DriverFeed.ParseResponse("""{"DriverAttributes":{}}""") is null, "missing fields rejected");
        True(DriverFeed.ParseResponse("""{"Status":"error"}""") is null, "missing DriverAttributes rejected");
    }

    private static void TestCliOptionsParser()
    {
        Options withPositional = Options.Parse(new[] { "--json", "profile1" });
        Equal(1, withPositional.Positionals.Count, "boolean flag does not consume positional");
        Equal("profile1", withPositional.Positionals[0], "positional preserved");
        True(withPositional.Bool("json"), "bare boolean flag true");

        True(!Options.Parse(new[] { "--json=false" }).Bool("json"), "boolean false value honored");
        True(!Options.Parse(new[] { "--all=off" }).Bool("all"), "boolean off value honored");
        Equal(5, Options.Parse(new[] { "--index=5" }).IntValue("index", 0), "--flag=value parsed");
        Equal(-1, Options.Parse(new[] { "--index", "-1" }).IntValue("index", 0), "negative integer consumed");
        Throws<ArgumentException>(() => Options.Parse(new[] { "--index", "nope" }).IntValue("index", 0),
            "invalid integer rejected");
        Throws<ArgumentException>(() => Options.Parse(new[] { "--gamma", "nope" }).DoubleValue("gamma", 2.2),
            "invalid number rejected");
        True(Options.Parse(new[] { "--label" }).Value("label") is null, "missing value left null");
        Equal(0, Options.Parse(new[] { "--flag-only" }).Positionals.Count, "unknown flag does not eat next token");
    }

    private static void TestThemeManagerPersistence()
    {
        string root = Path.Combine(Path.GetTempPath(), "nvoc-theme-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            ThemeManager.SettingsDirectoryOverride = root;
            ThemeManager.Reload();
            Equal(ThemeManager.Dark, ThemeManager.Current, "default theme");
            Equal(3, ThemeManager.UpdateCheckIntervalHours, "default update interval");
            Equal(6, ThemeManager.DriverCheckIntervalHours, "default driver interval");
            True(!ThemeManager.ClaimNvCamera, "Claim NvCamera defaults off");
            True(!ThemeManager.NoSplashScreen, "No splash defaults off");
            True(!ThemeManager.StartMinimized, "Start minimized defaults off");
            True(ThemeManager.RtxHdrExpanded, "RTX HDR section defaults expanded");
            True(ThemeManager.DynamicVibranceExpanded, "Dynamic Vibrance section defaults expanded");
            True(ThemeManager.ClassicFiltersExpanded, "Classic filters section defaults expanded");

            ThemeManager.Apply(ThemeManager.Light);
            ThemeManager.SetAutoSelectGame(true);
            string settings = Path.Combine(root, "gui-settings.json");
            string backup = settings + ".bak";
            True(File.Exists(settings), "settings file written");
            True(!File.Exists(settings + ".tmp"), "temp file moved");
            True(!File.Exists(backup), "first save has no backup yet");
            ThemeManager.SetExperimentalFeatures(true);
            True(File.Exists(backup), "second save creates backup");
            ThemeManager.SetPreviewSelectedFilter(true);
            var liveFilters = new LiveFiltersViewModel();
            liveFilters.ClaimNvCamera = true;
            True(ThemeManager.ClaimNvCamera, "Live filters Claim NvCamera persists through ThemeManager");
            True(liveFilters.ClaimNvCamera, "Live filters Claim NvCamera reflected on view model");
            ThemeManager.SetCheckForUpdates(false);
            ThemeManager.SetUpdateCheckIntervalHours(12);
            ThemeManager.SetAutoCheckDrivers(false);
            ThemeManager.SetDriverCheckIntervalHours(24);
            ThemeManager.SetTrayBehavior(3);
            ThemeManager.SetOverlayHotkey("Ctrl+Shift+F9");
            ThemeManager.SetLiveFiltersEnabled(@"C:\Games\Test\game.exe", true);
            var updateStamp = new DateTimeOffset(2026, 12, 24, 1, 2, 3, TimeSpan.Zero);
            var driverStamp = new DateTimeOffset(2026, 12, 24, 4, 5, 6, TimeSpan.Zero);
            ThemeManager.SetLastUpdateCheckUtc(updateStamp);
            ThemeManager.SetLastDriverCheckUtc(driverStamp);
            ThemeManager.SetNoSplashScreen(true);
            ThemeManager.SetStartMinimized(true);
            ThemeManager.SetRtxHdrExpanded(false);
            ThemeManager.SetDynamicVibranceExpanded(false);
            ThemeManager.SetClassicFiltersExpanded(false);

            ThemeManager.Apply(ThemeManager.Dark);
            ThemeManager.Reload();
            Equal(ThemeManager.Light, ThemeManager.Current, "theme reloaded");
            True(ThemeManager.AutoSelectGame, "auto-select reloaded");
            True(ThemeManager.ExperimentalFeatures, "experimental flag reloaded");
            True(ThemeManager.PreviewSelectedFilter, "preview flag reloaded");
            True(ThemeManager.ClaimNvCamera, "Claim NvCamera reloaded");
            True(ThemeManager.NoSplashScreen, "No splash reloaded");
            True(ThemeManager.StartMinimized, "Start minimized reloaded");
            True(!ThemeManager.RtxHdrExpanded, "RTX HDR section state reloaded");
            True(!ThemeManager.DynamicVibranceExpanded, "Dynamic Vibrance section state reloaded");
            True(!ThemeManager.ClassicFiltersExpanded, "Classic filters section state reloaded");
            True(!ThemeManager.CheckForUpdates, "update toggle reloaded");
            Equal(12, ThemeManager.UpdateCheckIntervalHours, "update interval reloaded");
            True(!ThemeManager.AutoCheckDrivers, "driver toggle reloaded");
            Equal(24, ThemeManager.DriverCheckIntervalHours, "driver interval reloaded");
            Equal(3, ThemeManager.TrayBehavior, "tray mode reloaded");
            Equal("Ctrl+Shift+F9", ThemeManager.OverlayHotkey, "hotkey reloaded");
            True(ThemeManager.LiveFiltersEnabledFor(@"C:\Games\Test\game.exe"), "live filter game reloaded");
            Equal(updateStamp, ThemeManager.LastUpdateCheckUtc, "update timestamp reloaded");
            Equal(driverStamp, ThemeManager.LastDriverCheckUtc, "driver timestamp reloaded");

            // Corrupt the main file; the previous save's backup should be restored.
            File.WriteAllText(settings, "{ broken json");
            ThemeManager.Apply(ThemeManager.Dark);
            ThemeManager.Reload();
            Equal(ThemeManager.Light, ThemeManager.Current, "backup recovered after corrupt main");
            True(File.ReadAllText(settings).Contains("\"Theme\":\"Light\"", StringComparison.Ordinal),
                "recovered main rewritten from backup");

            // Old tray order 1 migrates: 1->2, 2->3, 3->1.
            string migrated = """
            {"Theme":"Dark","TrayBehavior":2,"TrayBehaviorOrder":1,"UpdateCheckIntervalHours":0}
            """;
            File.WriteAllText(settings, migrated);
            ThemeManager.Reload();
            Equal(3, ThemeManager.TrayBehavior, "legacy tray mode migrated");
            Equal(3, ThemeManager.UpdateCheckIntervalHours, "invalid interval reset to default");
        }
        finally
        {
            ThemeManager.SettingsDirectoryOverride = null;
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
            }
        }
    }

    private static void TestViewModelUnsavedGuards()
    {
        var viewModel = new MainViewModel();
        True(!viewModel.HasUnsavedChanges, "fresh view model has no unsaved edits");
        Equal(0, viewModel.PendingSettingWrites, "no pending writes initially");
        True(viewModel.ConfirmDiscardUnsavedChanges(), "clean confirmation returns true without prompt");

        int prompts = 0;
        string? lastMessage = null;
        bool answer = false;
        viewModel.ConfirmDiscardDialog = (message, _, _) =>
        {
            prompts++;
            lastMessage = message;
            return answer;
        };

        viewModel.IsProfilesTab = true;
        True(viewModel.IsProfilesTab, "clean tab switch allowed");
        Equal(0, prompts, "clean tab switch does not prompt");

        var row = new DriverSettingRow(
            0x12345678u,
            "Test setting",
            CurrentRaw: 0,
            PredefinedRaw: 0,
            IsExplicit: true,
            IsCurrentPredefined: false,
            Type: 0,
            DefaultRaw: 0);
        var editable = new SettingRow(row, isGlobalTarget: true);
        editable.EditRaw = 1;
        True(editable.IsDirty, "setting row is dirty");
        viewModel.ProfileSettings.Add(editable);
        True(viewModel.HasUnsavedChanges, "pending row counts as unsaved changes");
        Equal(1, viewModel.PendingSettingWrites, "pending write counted");

        answer = false;
        viewModel.IsOptionsTab = true;
        True(viewModel.IsProfilesTab && !viewModel.IsOptionsTab, "cancelled tab switch stays put");
        Equal(1, prompts, "dirty tab switch prompts once");
        True(lastMessage is not null && lastMessage.Contains("unsaved", StringComparison.OrdinalIgnoreCase),
            "prompt explains unsaved edits");

        answer = true;
        viewModel.IsOptionsTab = true;
        True(viewModel.IsOptionsTab, "confirmed tab switch proceeds");
        Equal(2, prompts, "confirmed switch prompted again");

        var profileVm = new MainViewModel();
        prompts = 0;
        profileVm.ConfirmDiscardDialog = (_, _, _) =>
        {
            prompts++;
            return false;
        };
        profileVm.IsProfilesTab = true;
        profileVm.ProfileSettings.Add(editable);
        var profile = new ProfileListItem("Test Profile", isPredefined: false, applicationCount: 0, settingCount: 1);
        profileVm.SelectedProfile = profile;
        True(profileVm.SelectedProfile is null, "cancelled profile switch keeps prior selection");
        Equal(1, prompts, "dirty profile switch prompts");
    }

    private static void TestNvidiaDriverRestart()
    {
        var info = NvidiaDriverRestart.CreateStartInfo();
        Equal("nvidia-smi", info.FileName, "driver restart executable");
        Equal("-r", info.Arguments, "driver restart arguments");
        True(info.UseShellExecute, "driver restart uses shell execute");
        Equal("runas", info.Verb, "driver restart requests elevation");
        True(NvidiaDriverRestart.IsUserCancelled(new Win32Exception(1223)), "UAC cancel detected");
        True(!NvidiaDriverRestart.IsUserCancelled(new Win32Exception(2)), "other errors not treated as cancel");
    }

    private static void TestNvidiaTelemetryHosts()
    {
        Equal(36, NvidiaTelemetryHosts.Domains.Count, "telemetry domain count");
        Equal(25, NvidiaTelemetryHosts.CoreDomains.Count, "core domain count");
        Equal(11, NvidiaTelemetryHosts.OptionalDomains.Count, "required app domain count");
        True(NvidiaTelemetryHosts.OptionalDomains.Contains("gfe.geforce.com"), "gfe.geforce.com in required app group");
        True(NvidiaTelemetryHosts.OptionalDomains.Contains("services.gfe.nvidia.com"), "services.gfe.nvidia.com in required app group");
        True(!NvidiaTelemetryHosts.CoreDomains.Contains("gfe.geforce.com"), "gfe.geforce.com not in core group");
        True(!NvidiaTelemetryHosts.CoreDomains.Contains("services.gfe.nvidia.com"), "services.gfe.nvidia.com not in core group");
        True(NvidiaTelemetryHosts.IsKnownDomain("gfswl.geforce.com"), "gfswl known");
        True(NvidiaTelemetryHosts.IsKnownDomain("gfwsl.geforce.com"), "gfwsl known");
        True(NvidiaTelemetryHosts.IsKnownDomain("events.telemetry.data.nvidia.com"), "new telemetry endpoint known");
        True(NvidiaTelemetryHosts.IsKnownDomain("accounts.nvgs.nvidia.com"), "optional account endpoint known");
        True(NvidiaTelemetryHosts.IsDriverLookupDomain("gfe.nvidia.com"), "gfe is driver check");
        True(NvidiaTelemetryHosts.IsDriverLookupDomain("gfswl.geforce.com"), "gfswl is driver check");
        True(NvidiaTelemetryHosts.IsDriverLookupDomain("gfwsl.geforce.com"), "gfwsl is driver check");
        True(!NvidiaTelemetryHosts.IsDriverLookupDomain("telemetry.nvidia.com"), "telemetry not driver check");
        True(!NvidiaTelemetryHosts.IsKnownDomain("ngx.download.nvidia.com"), "DLSS update host not in block list");
        True(!NvidiaTelemetryHosts.IsKnownDomain("example.com"), "unknown domain rejected");
        foreach (string domain in NvidiaTelemetryHosts.Domains)
            True(!string.IsNullOrWhiteSpace(NvidiaTelemetryHosts.GetDomainInfo(domain)), $"info for {domain}");
        True(NvidiaTelemetryHosts.GetDomainInfo("gfe.nvidia.com").Contains("driver", StringComparison.OrdinalIgnoreCase), "gfe info mentions driver checks");
        True(NvidiaTelemetryHosts.GetDomainInfo("login.nvgs.nvidia.com").Contains("login", StringComparison.OrdinalIgnoreCase), "account info mentions login");
        Equal(string.Empty, NvidiaTelemetryHosts.GetDomainInfo(" "), "blank info");

        string original = "127.0.0.1 localhost\r\n# user entry\r\n10.0.0.5 example.com\r\n";
        string withTwo = NvidiaTelemetryHosts.Apply(original, new[] { "telemetry.nvidia.com", "gfwsl.geforce.com" });
        True(withTwo.Contains("127.0.0.1 localhost"), "original hosts content preserved");
        True(withTwo.Contains("# user entry"), "user comment preserved");
        True(withTwo.Contains("0.0.0.0 telemetry.nvidia.com"), "selected domain written");
        True(withTwo.Contains("0.0.0.0 gfwsl.geforce.com"), "second selected domain written");
        True(withTwo.Contains("\r\n"), "CRLF line endings preserved");
        True(!withTwo.Replace("\r\n", string.Empty).Contains('\n'), "no stray LF endings");
        Equal(2, NvidiaTelemetryHosts.ParseBlockedDomains(withTwo).Count, "two domains parsed");
        True(NvidiaTelemetryHosts.ParseBlockedDomains(withTwo).SequenceEqual(new[] { "telemetry.nvidia.com", "gfwsl.geforce.com" }), "parsed in canonical order");

        string idempotent = NvidiaTelemetryHosts.Apply(withTwo, new[] { "gfwsl.geforce.com", "telemetry.nvidia.com" });
        Equal(withTwo, idempotent, "apply is idempotent");
        string oneRemoved = NvidiaTelemetryHosts.Apply(withTwo, new[] { "gfwsl.geforce.com" });
        True(!oneRemoved.Contains("0.0.0.0 telemetry.nvidia.com"), "removed domain absent from block");
        True(oneRemoved.Contains("0.0.0.0 gfwsl.geforce.com"), "remaining domain stays");
        string cleared = NvidiaTelemetryHosts.Apply(withTwo, Array.Empty<string>());
        True(!cleared.Contains(NvidiaTelemetryHosts.BeginMarker), "empty selection removes managed block");
        True(!cleared.Contains(NvidiaTelemetryHosts.EndMarker), "end marker removed");
        True(cleared.Contains("10.0.0.5 example.com"), "user content survives block removal");
        Equal(0, NvidiaTelemetryHosts.ParseBlockedDomains(cleared).Count, "no blocked domains after clear");
        Equal("", NvidiaTelemetryHosts.BuildBlock(Array.Empty<string>()), "empty block text");

        string noTrailing = "127.0.0.1 localhost";
        string noTrailBlocked = NvidiaTelemetryHosts.Apply(noTrailing, new[] { "telemetry.nvidia.com" });
        True(!noTrailBlocked.EndsWith('\n'), "no-trailing-newline hosts keeps that style");
        Equal(noTrailing, NvidiaTelemetryHosts.Apply(noTrailBlocked, Array.Empty<string>()), "no-trailing roundtrip restores exact content");
        Equal(original, NvidiaTelemetryHosts.Apply(withTwo, Array.Empty<string>()), "trailing-newline roundtrip restores exact content");
    }

    private static void TestNvidiaAppUninstaller()
    {
        True(NvidiaAppUninstaller.IsNvidiaAppDisplayName("NVIDIA App"), "bare NVIDIA App name");
        True(NvidiaAppUninstaller.IsNvidiaAppDisplayName("NVIDIA App 11.0.9.585"), "versioned NVIDIA App name");
        True(!NvidiaAppUninstaller.IsNvidiaAppDisplayName("NVIDIA App driver settings"), "component excluded");
        True(!NvidiaAppUninstaller.IsNvidiaAppDisplayName("NVIDIA MessageBus 3 for NvApp"), "messagebus excluded");
        True(!NvidiaAppUninstaller.IsNvidiaAppDisplayName("NVIDIA Graphics Driver 621.47"), "driver excluded");
        True(!NvidiaAppUninstaller.IsNvidiaAppDisplayName(""), "empty name excluded");

        string vendorCommand =
            "\"C:\\WINDOWS\\SysWOW64\\RunDll32.EXE\" " +
            "\"C:\\Program Files\\NVIDIA Corporation\\Installer2\\InstallerCore\\NVI2.DLL\",UninstallPackage Display.NvApp";
        var parsed = NvidiaAppUninstaller.ParseUninstallCommand(vendorCommand);
        Equal("C:\\WINDOWS\\SysWOW64\\RunDll32.EXE", parsed.FileName, "quoted vendor uninstaller executable");
        Equal(
            "\"C:\\Program Files\\NVIDIA Corporation\\Installer2\\InstallerCore\\NVI2.DLL\",UninstallPackage Display.NvApp",
            parsed.Arguments,
            "vendor uninstaller arguments preserved");

        var simple = NvidiaAppUninstaller.ParseUninstallCommand("\"C:\\Program Files\\Foo\\unins000.exe\" /SILENT");
        Equal("C:\\Program Files\\Foo\\unins000.exe", simple.FileName, "quoted simple executable");
        Equal("/SILENT", simple.Arguments, "simple arguments");
        var unquoted = NvidiaAppUninstaller.ParseUninstallCommand("C:\\Program Files\\Foo\\unins000.exe /SILENT");
        Equal("C:\\Program Files\\Foo\\unins000.exe", unquoted.FileName, "unquoted exe path");
        Equal("/SILENT", unquoted.Arguments, "unquoted arguments");
        Throws<ArgumentException>(() => NvidiaAppUninstaller.ParseUninstallCommand("   "), "empty uninstall string rejected");
        Throws<FormatException>(() => NvidiaAppUninstaller.ParseUninstallCommand("\"C:\\broken"), "unterminated quote rejected");

        var install = new NvidiaAppInstall("NVIDIA App 11.0.9.585", "11.0.9.585", vendorCommand);
        var info = NvidiaAppUninstaller.CreateUninstallStartInfo(install);
        True(info.UseShellExecute, "uninstaller uses shell execute");
        Equal("runas", info.Verb, "uninstaller requests elevation");
        Equal(parsed.FileName, info.FileName, "start info file name");
        Equal(parsed.Arguments, info.Arguments, "start info arguments");
    }

    private static void TestNvToppsPlugin()
    {
        True(NvToppsPlugin.IsDisabledValue(1), "DisableLoad=1 disables");
        True(NvToppsPlugin.IsDisabledValue(-1), "non-zero disables");
        True(!NvToppsPlugin.IsDisabledValue(0), "DisableLoad=0 enables");
        True(!NvToppsPlugin.IsDisabledValue(null), "missing DisableLoad enables by default");
        Equal(
            @"SYSTEM\CurrentControlSet\Services\NVDisplay.ContainerLocalSystem\Parameters\LocalSystem\_nvtopps",
            NvToppsPlugin.KeyPath,
            "nvtopps registry key path");
        Equal("DisableLoad", NvToppsPlugin.ValueName, "nvtopps value name");
    }

    private static void TestRtxHdrUnlock()
    {
        string root = Path.Combine(Path.GetTempPath(), "nvoc-unlock-test-" + Guid.NewGuid().ToString("N"));
        string game = Path.Combine(root, "game");
        Directory.CreateDirectory(game);
        try
        {
            string source = Path.Combine(root, "RtxHdrUnlock.dll");
            var payload = new byte[120_000];
            Encoding.ASCII.GetBytes("DLL_LOADED").CopyTo(payload, 0);
            Encoding.ASCII.GetBytes("RtxHdrUnlock").CopyTo(payload, 16);
            File.WriteAllBytes(source, payload);

            True(RtxHdrUnlock.IsProxyFile(source), "proxy marker detection");
            Equal("RtxHdrUnlock-sm86.dll", RtxHdrUnlock.FindBuild("8.6")?.FileName ?? string.Empty, "SM 8.6 build");
            Equal("RtxHdrUnlock-sm89.dll", RtxHdrUnlock.FindBuild("8.9")?.FileName ?? string.Empty, "SM 8.9 build");
            True(RtxHdrUnlock.FindBuild("7.5") is null, "unverified SM has no bundled build");
            string? previous = Environment.GetEnvironmentVariable("NVOC_RTX_HDR_UNLOCK_DLL");
            Environment.SetEnvironmentVariable("NVOC_RTX_HDR_UNLOCK_DLL", source);
            try
            {
                Equal(source, RtxHdrUnlock.FindSourceDll() ?? string.Empty, "source dll via env");
            }
            finally
            {
                Environment.SetEnvironmentVariable("NVOC_RTX_HDR_UNLOCK_DLL", previous);
            }

            var enable = RtxHdrUnlock.Enable(game, source);
            True(enable.Ok && enable.FileName == "dxgi.dll", "enable chooses dxgi.dll");
            True(RtxHdrUnlock.IsEnabled(game), "proxy detected after enable");
            True(File.Exists(Path.Combine(game, "dxgi.dll")), "proxy copied");

            var disable = RtxHdrUnlock.Disable(game);
            True(disable.Ok && !RtxHdrUnlock.IsEnabled(game), "disable removes proxy");
            True(!File.Exists(Path.Combine(game, "dxgi.dll")), "proxy file removed");

            File.WriteAllText(Path.Combine(game, "dxgi.dll"), "not our proxy");
            var fallback = RtxHdrUnlock.Enable(game, source);
            True(fallback.Ok && fallback.FileName == "winmm.dll", "skips existing foreign dxgi.dll");
            True(File.ReadAllText(Path.Combine(game, "dxgi.dll")) == "not our proxy", "foreign dxgi untouched");
            var disable2 = RtxHdrUnlock.Disable(game);
            True(disable2.Ok && !RtxHdrUnlock.IsEnabled(game), "disable removes fallback proxy");
            True(File.Exists(Path.Combine(game, "dxgi.dll")), "foreign dxgi still present");
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
            }
        }
    }

    private static void TestCatalogIds()
    {
        Equal(0x00DD48FBu, SettingCatalog.RtxHdrEnable.Id, "hdr.enable");
        Equal(0x00432F84u, SettingCatalog.RtxHdrDriverFlags.Id, "hdr.driver-flags");
        Equal(0x1077A11Au, SettingCatalog.RtxHdrAllow.Id, "hdr.allow");
        Equal(0x00980896u, SettingCatalog.GameFiltersEnable.Id, "game-filters");
        Equal(0x00DD48FCu, SettingCatalog.RtxHdrPeakBrightness.Id, "hdr.peak");
        Equal(0x00DD48FDu, SettingCatalog.RtxHdrMiddleGrey.Id, "hdr.middle-grey");
        Equal(0x00DD48FEu, SettingCatalog.RtxHdrContrast.Id, "hdr.contrast");
        Equal(0x00DD48FFu, SettingCatalog.RtxHdrSaturation.Id, "hdr.saturation");
        Equal(0x00980880u, SettingCatalog.DynamicVibranceEnable.Id, "dv.enable");
        Equal(0x00ABAB13u, SettingCatalog.DynamicVibranceSaturation.Id, "dv.saturation");
        Equal(0x00ABAB22u, SettingCatalog.DynamicVibranceIntensity.Id, "dv.intensity");
        Equal(11, SettingCatalog.All.Count, "catalog count");
    }

    private static void TestCatalogLookup()
    {
        Same(SettingCatalog.RtxHdrEnable, SettingCatalog.Find("HDR.ENABLE"), "key case-insensitive");
        Same(SettingCatalog.RtxHdrEnable, SettingCatalog.Find("0x00DD48FB"), "id hex");
        Same(SettingCatalog.DynamicVibranceIntensity, SettingCatalog.Find("11250466"), "id decimal");
        True(SettingCatalog.Find("nope") is null, "unknown key");
        True(SettingCatalog.TryParseId("0xABCDEF01", out var id) && id == 0xABCDEF01, "parse hex id");
    }

    private static void TestCatalogElevation()
    {
        True(SettingCatalog.RtxHdrDriverFlags.RequiresElevation, "driver flags elevation");
        True(SettingCatalog.RtxHdrAllow.RequiresElevation, "allow elevation");
        True(!SettingCatalog.RtxHdrEnable.RequiresElevation, "enable unelevated");
        True(!SettingCatalog.GameFiltersEnable.RequiresElevation, "game filters unelevated");
        True(SettingCatalog.RtxHdrSaturation.Encoding == ValueEncoding.Signed, "saturation signed");
    }

    private static void TestSettingDiscovery()
    {
        var entries = new[]
        {
            new DiscoveredSetting(0x00DD48FB, "RTX HDR - Enable"),
            new DiscoveredSetting(0x1077A11A, "RTX HDR Allow"),
            new DiscoveredSetting(0x1077A11A, "RTX HDR Allow (duplicate)"),
            new DiscoveredSetting(0x00980880, "RTX Dynamic Vibrance - Enable"),
            new DiscoveredSetting(0x99999999, "Unrelated Setting"),
        };

        var hdrMatches = SettingDiscovery.Match(entries, new[] { "TrueHDR", "RTX HDR" });
        Equal(2, hdrMatches.Count, "hdr match count after id dedupe");
        True(hdrMatches.All(m => m.Id is 0x00DD48FB or 0x1077A11A), "hdr ids");

        var vibranceMatches = SettingDiscovery.Match(entries, new[] { "Vibrance" });
        Equal(1, vibranceMatches.Count, "vibrance count");
        Equal(0x00980880u, vibranceMatches[0].Id, "vibrance id");

        Equal(0, SettingDiscovery.Match(entries, Array.Empty<string>()).Count, "empty terms");
    }

    private static void TestCodecBooleans()
    {
        Equal(1L, ValueCodec.Parse("on", SettingCatalog.RtxHdrEnable), "on");
        Equal(0L, ValueCodec.Parse("off", SettingCatalog.DynamicVibranceEnable), "off");
        Equal(1L, ValueCodec.Parse("true", SettingCatalog.RtxHdrEnable), "true");
        Equal(0L, ValueCodec.Parse("false", SettingCatalog.RtxHdrEnable), "false");
        Throws<FormatException>(() => ValueCodec.Parse("2", SettingCatalog.RtxHdrEnable), "bool range");
    }

    private static void TestCodecSigned()
    {
        Equal(-25L, ValueCodec.Parse("-25", SettingCatalog.RtxHdrSaturation), "negative decimal");
        Equal(0xFFFFFFE7u, ValueCodec.Encode(-25, SettingCatalog.RtxHdrSaturation), "encode -25");
        Equal(-25L, ValueCodec.Decode(0xFFFFFFE7, SettingCatalog.RtxHdrSaturation), "decode -25");
        Equal(-25L, ValueCodec.Parse("0xFFFFFFE7", SettingCatalog.RtxHdrSaturation), "hex signed");
    }

    private static void TestCodecHex()
    {
        Equal(6L, ValueCodec.Parse("0x06", SettingCatalog.RtxHdrDriverFlags), "hex flags");
        Equal(0x23L, ValueCodec.Parse("0x23", SettingCatalog.RtxHdrDriverFlags), "hex debug flags");
    }

    private static void TestCodecRanges()
    {
        Equal(50L, ValueCodec.Parse("50%", SettingCatalog.DynamicVibranceIntensity), "percent");
        Throws<FormatException>(() => ValueCodec.Parse("101", SettingCatalog.DynamicVibranceIntensity), "percent range");
        Throws<FormatException>(() => ValueCodec.Parse("399", SettingCatalog.RtxHdrPeakBrightness), "peak low");
        Throws<FormatException>(() => ValueCodec.Parse("2001", SettingCatalog.RtxHdrPeakBrightness), "peak high");
        Throws<FormatException>(() => ValueCodec.Parse("-101", SettingCatalog.RtxHdrSaturation), "saturation low");
    }

    private static void TestCodecLabels()
    {
        Equal(6L, ValueCodec.Parse("Enabled via driver (No Debanding)", SettingCatalog.RtxHdrDriverFlags), "label");
        True(ValueCodec.IsKnownLabel(6, SettingCatalog.RtxHdrDriverFlags), "known label");
        True(!ValueCodec.IsKnownLabel(7, SettingCatalog.RtxHdrDriverFlags), "unknown label");
    }

    private static void TestCodecFormatting()
    {
        Equal("0x00000006 (Enabled via driver (No Debanding))",
            ValueCodec.Format(6, SettingCatalog.RtxHdrDriverFlags), "flags format");
        Equal("0xFFFFFFE7 (-25)", ValueCodec.Format(0xFFFFFFE7, SettingCatalog.RtxHdrSaturation), "signed format");
        Equal("0x00000001 (On)", ValueCodec.Format(1, SettingCatalog.RtxHdrEnable), "bool format");
    }

    private static void TestPaperWhite()
    {
        Near(100, HdrCalculator.PaperWhiteBt2408(400), 0.001, "400 nits");
        Near(203, HdrCalculator.PaperWhiteBt2408(1000), 0.001, "1000 nits");
        Near(203, HdrCalculator.PaperWhiteBt2408(2000), 0.001, "2000 nits");
        Near(134.3333333, HdrCalculator.PaperWhiteBt2408(600), 0.001, "600 nits");
        Near(203.2, HdrCalculator.PaperWhiteHlg(1000), 1.5, "HLG 1000");
    }

    private static void TestMiddleGrey()
    {
        Equal(44L, HdrCalculator.MiddleGrey(203, 2.2), "203 paper white gamma 2.2");
        Equal(51L, HdrCalculator.MiddleGrey(203, 2.0), "203 paper white gamma 2.0");
        Equal(50L, HdrCalculator.MiddleGrey(200, 2.0), "200 paper white gamma 2.0");
    }

    private static void TestContrastMapping()
    {
        Equal(2.0, HdrCalculator.GammaFromOverlayContrast(0), "gamma +0");
        Near(2.2, HdrCalculator.GammaFromOverlayContrast(25), 0.0001, "gamma +25");
        Near(2.4, HdrCalculator.GammaFromOverlayContrast(50), 0.0001, "gamma +50");
        Equal(100, HdrCalculator.ContrastRawFromOverlay(0), "raw +0");
        Equal(125, HdrCalculator.ContrastRawFromOverlay(25), "raw +25");
        Equal(150, HdrCalculator.ContrastRawFromOverlay(50), "raw +50");
        Equal(50, HdrCalculator.OverlayContrastFromRaw(150), "inverse");
    }

    private static void TestPeakPlateau()
    {
        Near(398.08, HdrCalculator.ActualPeakOutput(400), 0.01, "400 peak");
        Near(996.59, HdrCalculator.ActualPeakOutput(1000), 0.01, "1000 peak");
        Near(998.93, HdrCalculator.ActualPeakOutput(1100), 0.01, "1100 peak");
        Near(998.93, HdrCalculator.ActualPeakOutput(2000), 0.01, "2000 peak");
    }

    private static void TestToneRows()
    {
        var rows = HdrCalculator.OverlayToneRows(1000, 2.2, -25);
        Equal(1000u, rows.Peak, "peak row");
        Equal(44u, rows.MiddleGrey, "middle grey row");
        Equal(125u, rows.Contrast, "contrast row");
        Equal(0xFFFFFFE7u, rows.Saturation, "saturation row");
    }

    private static void TestGameGuard()
    {
        True(Enum.IsDefined(typeof(ForegroundState), GameStateGuard.QueryForegroundState()), "foreground state defined");
        var (_, state) = GameStateGuard.CheckCanWrite();
        True(Enum.IsDefined(typeof(ForegroundState), state), "gate state defined");
    }

    private static void TestScanRoots()
    {
        var roots = ProgramScanner.DefaultRoots();
        True(roots.Count > 0, "roots present");
        True(roots.All(root => root.Depth > 0), "depths positive");
        True(roots.All(root => !string.IsNullOrWhiteSpace(root.Source)), "every root has a source");

        var paths = roots.Select(root => root.Path).ToList();
        Equal(paths.Count, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count(), "no duplicate roots");

        True(!roots.Any(root => root.Source == "Program Files"),
            "broad Program Files sweep is opt-in");

        var broad = ProgramScanner.DefaultRoots(true);
        True(broad.Count >= roots.Count, "broad sweep adds roots");
        True(broad.Any(root => root.Source == "Program Files"), "broad sweep includes Program Files");
    }

    private static void TestScanExecutables()
    {
        var root = Path.Combine(Path.GetTempPath(), "nvoc-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Game", "bin", "x64"));
        File.WriteAllText(Path.Combine(root, "Game", "game.exe"), string.Empty);
        File.WriteAllText(Path.Combine(root, "Game", "bin", "helper.exe"), string.Empty);
        File.WriteAllText(Path.Combine(root, "Game", "bin", "x64", "deep.exe"), string.Empty);
        File.WriteAllText(Path.Combine(root, "Game", "readme.txt"), string.Empty);

        try
        {
            var shallow = ProgramScanner.ScanExecutables(new[] { new ScanRoot(root, 2, "Test", "Game") });
            True(shallow.Any(item => item.Name == "game.exe"), "depth 2 keeps root-level exe");
            True(shallow.Any(item => item.Name == "helper.exe"), "depth 2 keeps two levels down");
            True(!shallow.Any(item => item.Name == "deep.exe"), "depth 2 drops three levels down");
            True(!shallow.Any(item => item.Name == "readme.txt"), "non-exe ignored");

            var deep = ProgramScanner.ScanExecutables(new[] { new ScanRoot(root, 4, "Test", "Game") });
            Equal(3, deep.Count, "all three exes indexed");

            var first = deep.First(item => item.Name == "game.exe");
            Equal("Test", first.Source, "source carried");
            Equal("Game", first.Title ?? string.Empty, "root title carried");
            Equal(root, first.Root, "root path carried");
            True(first.Path.EndsWith("game.exe", StringComparison.OrdinalIgnoreCase), "full path stored");

            var missing = ProgramScanner.ScanExecutables(new[] { new ScanRoot(Path.Combine(root, "nope"), 2, "Test") });
            Equal(0, missing.Count, "missing root ignored");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static void TestNameOverlap()
    {
        True(ProgramScanner.HasNameOverlap(
            @"D:\Games\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe", "Cyberpunk 2077", "Cyberpunk2077.exe"),
            "profile token match");
        True(ProgramScanner.HasNameOverlap(
            @"D:\Games\Some Folder\bin\game.exe", "Unrelated Profile", "SomeFolderGame.exe"),
            "executable name match");
        True(!ProgramScanner.HasNameOverlap(
            @"C:\Program Files\Git\usr\bin\wc.exe", "BAE Systems SOCET SET", "wc.exe"),
            "git name collision rejected");
        True(ProgramScanner.HasNameOverlap(
            @"C:\Program Files\BraveSoftware\Brave-Browser-Beta\Application\brave.exe", "Brave", "brave.exe"),
            "substring match");
        True(!ProgramScanner.HasNameOverlap(
            @"C:\Program Files\Adobe\Adobe Photoshop 2027\convert.exe", "Harris GScribe", "convert.exe"),
            "no shared token");
        True(!ProgramScanner.HasNameOverlap(null, "x", "y.exe"), "null path");
    }

    private static void TestProfileTokenFilter()
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Cyberpunk", "Witcher", "Stellar" };

        True(ProgramScanner.MatchesProfileTokens(
            new InstalledApplication("Cyberpunk 2077", @"D:\Games\Cyberpunk 2077"), tokens),
            "display name token");
        True(ProgramScanner.MatchesProfileTokens(
            new InstalledApplication(null, @"D:\Games\Stellar Blade\"), tokens),
            "folder token");
        True(!ProgramScanner.MatchesProfileTokens(
            new InstalledApplication("7-Zip 24.09", @"C:\Program Files\7-Zip"), tokens),
            "unrelated program rejected");
        True(!ProgramScanner.MatchesProfileTokens(
            new InstalledApplication("Game Launcher", @"C:\Program Files\Game Launcher"), tokens),
            "generic words do not match");
    }

    private static void TestHiddenProgramKeys()
    {
        var canonical = HiddenPrograms.KeyFor(@"D:\Games\A\bin\a.exe", "a.exe", "Profile A");
        Equal(@"d:\games\a\bin\a.exe", canonical, "path key lower-cased");
        Equal(canonical, HiddenPrograms.KeyFor(@"  D:/Games/A/bin/a.exe ", "a.exe", "Profile A"),
            "forward slashes and padding normalized");
        Equal(canonical, HiddenPrograms.KeyFor(new InstalledProgram(
            "A", "a.exe", @"d:\GAMES\a\bin\A.EXE", "Profile A", false, string.Empty, true, "Games", "A")),
            "program record maps to the same key");

        var fallback = HiddenPrograms.KeyFor(null, " A.exe ", "Profile A");
        Equal("exe:a.exe|profile:profile a", fallback, "fallback key trimmed and lower-cased");
        Equal(fallback, HiddenPrograms.KeyFor(string.Empty, "a.exe", "Profile A"), "empty path uses fallback");
    }

    private static void TestSettingValueText()
    {
        Equal("0x0000000F (15)", SettingValueText.Format(15), "format");
        True(SettingValueText.TryParse("0x0000000F", out var hex) && hex == 15, "hex parse");
        True(SettingValueText.TryParse("15", out var dec) && dec == 15, "decimal parse");
        True(SettingValueText.TryParse("0x0000000F (15)", out var combined) && combined == 15,
            "display form parse");
        True(SettingValueText.TryParse("  4294967295 ", out var max) && max == uint.MaxValue,
            "max decimal");
        True(!SettingValueText.TryParse("abc", out _), "reject junk");
        True(!SettingValueText.TryParse("0xZZ", out _), "reject bad hex");
        True(!SettingValueText.TryParse("", out _), "reject empty");
        True(!SettingValueText.TryParse("70000000000", out _), "reject overflow");
        Equal("On", SettingValueText.FormatOption(1, true), "boolean option on");
        Equal("Off", SettingValueText.FormatOption(0, true), "boolean option off");
        Equal("0x0000002A (42)", SettingValueText.FormatOption(42, false), "enum option raw");
    }

    private static void TestDriverSettingEditability()
    {
        var boolean = new DriverSettingRow(0x1, "Bool", 5, 0, true, false, 0, 0, new uint[] { 0, 1 });
        True(boolean.IsBoolean, "boolean detected");
        True(boolean.IsDword, "dword type");
        True(boolean.IsEditable, "stored dword editable");
        True(boolean.DiffersFromDefault, "differs from driver default");

        var stringSetting = new DriverSettingRow(0x2, "Text", 5, 0, true, false, 2, null, null);
        True(!stringSetting.IsEditable, "string setting not editable");
        True(!stringSetting.IsBoolean, "string not boolean");

        var inherited = new DriverSettingRow(0x3, "Inherited", null, null, false, false, 0, 7, null);
        Equal(7u, inherited.EffectiveRaw, "falls back to the driver default");
        True(inherited.IsEditable, "default-only dword editable");
        True(!inherited.DiffersFromDefault, "default-only row equals default");
    }

    private static void TestCuratedSettings()
    {
        var rows = new[]
        {
            new DriverSettingRow(0x1, "Vertical Sync", 1, 0, true, false, 0, 0, null),
            new DriverSettingRow(0x2, "Power management mode", 0, 0, false, true, 0, 0, new uint[] { 0, 1 }),
            new DriverSettingRow(0x3, "Frame Rate Limiter", 0, 0, false, true, 0, 0, null),
            new DriverSettingRow(0x4, "Frame Rate Limiter", 5, 0, true, false, 0, 0, null),
            new DriverSettingRow(0x5, "Ansel flags for enabled applications", 0, 0, false, true, 0, 0, null),
            new DriverSettingRow(0x6, "Texture filtering - Quality", 0, 0, false, true, 0, 0, null),
        };

        True(CuratedSettings.IsCurated(rows[0]), "Vertical Sync curated");
        True(CuratedSettings.IsLegacy(rows[5]), "texture filtering quality is legacy");
        True(!CuratedSettings.IsCurated(rows[4]), "unlisted row not curated");
        True(!CuratedSettings.IsLegacy(rows[1]), "power mode not legacy");

        var ordered = CuratedSettings.OrderAndFilter(rows);
        Equal(4, ordered.Count, "curated rows only, duplicate names collapsed");
        Equal("Frame Rate Limiter", ordered[0].Name, "frame rate first in curated order");
        Equal("Power management mode", ordered[1].Name, "power mode second");
        Equal("Vertical Sync", ordered[2].Name, "vsync third");
        Equal("Texture filtering - Quality", ordered[3].Name, "legacy rows last");
        Equal(0x3u, ordered[0].Id, "first duplicate row wins");
    }

    private static void TestSettingLabels()
    {
        var vsync = new DriverSettingRow(
            0x00A879CF, "Vertical Sync", 0x60925292, 0x60925292, true, false, 0, 0x60925292,
            new uint[] { 0x60925292, 0x08416747, 0x47814940, 0x18888888, 0x32610244, 0x71271021, 0x13245256 });
        Equal("Use the 3D application setting", SettingLabels.LabelFor(vsync, 0x60925292), "vsync app-controlled label");
        Equal("Force on", SettingLabels.Format(vsync, 0x47814940), "vsync force on");
        Equal("Force off", SettingLabels.Format(vsync, 0x08416747), "vsync force off");
        Equal("Fast Sync", SettingLabels.Format(vsync, 0x18888888), "vsync fast");
        Equal("1/2 Refresh Rate", SettingLabels.Format(vsync, 0x32610244), "vsync half refresh");
        Equal("0x00001234 (4660)", SettingLabels.Format(vsync, 0x1234), "unknown raw falls back to hex");

        var gsyncInherited = new DriverSettingRow(
            0x109DB0D3, "G-SYNC Compatibility", 1, 1, false, true, 0, 1, new uint[] { 0, 1 });
        Equal("Global - G-SYNC Compatible", SettingLabels.DisplayValue(gsyncInherited, false),
            "inherited value gets the Global prefix");
        Equal("G-SYNC Compatible", SettingLabels.DisplayValue(gsyncInherited, true),
            "global profile shows no prefix");
        True(vsync.Detail.Contains("Use the 3D application setting"), "detail tooltip carries labels");

        var af = new DriverSettingRow(
            0x10D2BB16, "Anisotropic filtering mode", 0, 0, true, false, 0, 0, null);
        Equal("Application-controlled", SettingLabels.Format(af, 0), "anisotropic app-controlled");
        Equal("User-defined / Off", SettingLabels.Format(af, 1), "anisotropic user-defined");

        var fxaa = new DriverSettingRow(
            0x00432C7C, "Enable FXAA", 1, 0, true, false, 0, 0, new uint[] { 0, 1 });
        Equal("On", SettingLabels.Format(fxaa, 1), "boolean falls back to On");

        var prf = new DriverSettingRow(
            0x007BA09E, "Maximum pre-rendered frames", 0, 0, false, true, 0, 0,
            new uint[] { 0, 0xFF, 0 });
        var merged = SettingLabels.OptionRaws(prf);
        Equal(10, merged.Count, "known values merged and deduplicated");
        Equal(0u, merged[0], "app-setting first after merge");
        True(merged.Contains(8u), "frame counts merged in");
        True(merged.Contains(0xFFu), "driver-only value kept");
        Equal(merged.Count, merged.Distinct().Count(), "option raws unique");

        var tfQuality = new DriverSettingRow(
            0x00CE2691, "Texture filtering - Quality", 0, 0, true, false, 0, 0, null);
        Equal("High quality", SettingLabels.Format(tfQuality, 0xFFFFFFF6), "tf quality high");
        Equal("Quality", SettingLabels.Format(tfQuality, 0), "tf quality default");

        var mfr = new DriverSettingRow(
            0x10835002, "Frame Rate Limiter", 0, 0, true, false, 0, 0, new uint[] { 0 });
        True(SettingLabels.IsNumeric(mfr), "frame rate limiter stays a numeric field");

        var sr = new DriverSettingRow(
            0x10E41DF3, "Override DLSS-SR presets", 0, 0, true, false, 0, 0, null);
        Equal("Use 3D application setting", SettingLabels.Format(sr, 0), "dlss-sr off label");
        Equal("Preset A", SettingLabels.Format(sr, 1), "dlss-sr preset A");
        Equal("Preset O", SettingLabels.Format(sr, 15), "dlss-sr preset O");
        Equal("Recommended", SettingLabels.Format(sr, 0x00FFFFFF), "dlss-sr recommended");
        Equal(17, SettingLabels.OptionRaws(sr).Count, "dlss-sr known option count");

        var fg = new DriverSettingRow(
            0x10E41DF1, "Override DLSS-FG preset", 0, 0, true, false, 0, 0, null);
        Equal("Recommended", SettingLabels.Format(fg, 0x00FFFFFE), "dlss-fg recommended");
        Equal("Preset Z", SettingLabels.Format(fg, 26), "dlss-fg preset Z");

        var modelProfile = new DriverSettingRow(
            0x00634291, "DLSS Model Preset Profile", 0, 0, true, false, 0, 0, null);
        Equal("Custom", SettingLabels.Format(modelProfile, 2), "dlss model profile custom");
    }

    private static void TestLevelDbLog()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nvoc-leveldb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var log = Path.Combine(dir, "000003.log");

        try
        {
            var key = System.Text.Encoding.UTF8.GetBytes("FilterPresets_v1");
            var smallValue = new byte[] { 0xFF, 0x0F, 0x22, 3, (byte)'a', (byte)'b', (byte)'c' };
            var bigValue = new byte[40_000];
            for (var i = 0; i < bigValue.Length; i++)
                bigValue[i] = (byte)(i % 251);

            LevelDbLog.AppendBatch(log, LevelDbLog.BuildWriteBatch(7, new[] { (key, (byte[]?)smallValue) }));
            LevelDbLog.AppendBatch(log, LevelDbLog.BuildWriteBatch(8, new[] { (key, (byte[]?)bigValue) }));

            Equal(8uL, LevelDbLog.MaxSequence(log), "max sequence tracked");
            var batches = LevelDbLog.ReadBatches(log);
            Equal(2, batches.Count, "two batches read back");

            var ops1 = LevelDbLog.ParseWriteBatch(batches[0]);
            Equal(1, ops1.Count, "first batch op count");
            Equal("abc", FilterStore.DecodeCloneValue(ops1[0].Value!), "clone payload decodes");

            var ops2 = LevelDbLog.ParseWriteBatch(batches[1]);
            Equal(40_000, ops2[0].Value!.Length, "fragmented payload reassembles");
            True(ops2[0].Value!.SequenceEqual(bigValue), "fragmented payload intact");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private const string TestExe = @"C:\Games\Example\Example.exe";
    private const string TestShaderDir = @"C:\Windows\system32\DriverStore\FileRepository\nvmdi.inf_amd64_test\NvCamera";

    private static JsonObject SlotNode(int id, string altText) => new()
    {
        ["filterStack"] = new JsonObject
        {
            ["filters"] = new JsonArray(),
            ["selectedFilterCount"] = 0,
            ["upButtonDisabled"] = true,
            ["downButtonDisabled"] = true,
        },
        ["id"] = id,
        ["altText"] = altText,
    };

    private static JsonObject SliderControl(
        int id,
        string name,
        double rawMin,
        double rawMax,
        double step,
        double uiMin,
        double uiMax,
        double uiStep,
        double uiValue,
        double defaultValue,
        string unit = "%")
    {
        double raw = (rawMax - rawMin) * (uiValue - uiMin) / (uiMax - uiMin) + rawMin;
        return new JsonObject
        {
            ["controlType"] = "slider",
            ["displayName"] = name,
            ["currentValueArray"] = new JsonArray(raw),
            ["id"] = id,
            ["dataType"] = "float",
            ["dimension"] = 0,
            ["measureUnit"] = unit,
            ["minValue"] = rawMin,
            ["maxValue"] = rawMax,
            ["stepSize"] = step,
            ["currentValue"] = raw,
            ["uiMinValue"] = uiMin,
            ["uiMaxValue"] = uiMax,
            ["uiStepSize"] = uiStep,
            ["currentUIValue"] = uiValue,
            ["defaultValue"] = defaultValue,
        };
    }

    /// <summary>Synthetic preset document: slot 0 (None) and slot 3 (Details) only, plus unknown fields.</summary>
    private static JsonObject NewPresetDocument()
    {
        var details = new JsonObject
        {
            ["id"] = TestShaderDir + @"\Details.fx",
            ["name"] = "Details",
            ["isSelected"] = true,
            ["stackIdx"] = 0,
            ["controls"] = new JsonArray(
                SliderControl(0, "Sharpen", 0, 1, 0.01, 0, 100, 1, 10, 50),
                SliderControl(1, "Clarity", -1, 1, 0.02, -100, 100, 2, 10, 70)),
            ["isPPEFilter"] = false,
            ["isExpanded"] = true,
            ["errorCodes"] = new JsonArray(),
            ["isVisible"] = false,
        };

        JsonObject slot0 = SlotNode(0, "settings.None");
        JsonObject slot3 = SlotNode(3, "3");
        slot3["customSlotField"] = "keep";
        var stack3 = slot3["filterStack"]!.AsObject();
        stack3["customStackField"] = 7;
        stack3["filters"]!.AsArray().Add(details);

        var mods = new JsonObject
        {
            ["lastSlotIdx"] = 3,
            ["slots"] = new JsonArray(slot0, slot3),
        };
        var ansel = new JsonObject
        {
            ["lastSlotIdx"] = 1,
            ["slots"] = new JsonArray(),
        };
        var game = new JsonObject
        {
            ["anselSlotsInfo"] = ansel,
            ["modsSlotsInfo"] = mods,
        };
        return new JsonObject
        {
            ["filterPresets"] = new JsonObject { [TestExe] = game },
            ["futureTopLevel"] = new JsonObject { ["nested"] = new JsonArray(1, 2, 3) },
        };
    }

    private static JsonObject TestSlot(JsonObject document, int slotId)
    {
        var game = ClassicFilterPresets.FindGame(document, TestExe)!;
        var mods = ClassicFilterPresets.GetSlotGroup(game, SlotGroupKind.GameFilters)!;
        ClassicFilterPresets.EnsureSlots(mods, SlotGroupKind.GameFilters);
        return ClassicFilterPresets.GetSlot(mods, slotId)!;
    }

    private static JsonObject TestControl(JsonObject document, int slotId, string shader, int controlId)
    {
        var game = ClassicFilterPresets.FindGame(document, TestExe)!;
        var mods = ClassicFilterPresets.GetSlotGroup(game, SlotGroupKind.GameFilters)!;
        var slot = ClassicFilterPresets.GetSlot(mods, slotId)!;
        return ClassicFilterPresets.FindControl(slot, shader, controlId)!;
    }

    private static JsonObject ProbeSlot()
    {
        var probe = new JsonObject
        {
            ["id"] = TestShaderDir + @"\Probe.fx",
            ["name"] = "Probe",
            ["isSelected"] = true,
            ["stackIdx"] = 0,
            ["controls"] = new JsonArray(SliderControl(0, "probe", 0, 5, 0.01, -50, 250, 7, 0, 0)),
            ["isPPEFilter"] = false,
            ["isExpanded"] = true,
            ["errorCodes"] = new JsonArray(),
            ["isVisible"] = false,
        };
        JsonObject slot = SlotNode(1, "1");
        slot["filterStack"]!.AsObject()["filters"]!.AsArray().Add(probe);
        return slot;
    }

    private static JsonObject FlagSlot()
    {
        var flag = new JsonObject
        {
            ["controlType"] = "boolean",
            ["displayName"] = "Flag",
            ["id"] = 0,
            ["dataType"] = "bool",
            ["currentValue"] = false,
        };
        var filter = new JsonObject
        {
            ["id"] = TestShaderDir + @"\Flag.fx",
            ["name"] = "Flag",
            ["isSelected"] = true,
            ["stackIdx"] = 0,
            ["controls"] = new JsonArray(flag),
        };
        JsonObject slot = SlotNode(1, "1");
        slot["filterStack"]!.AsObject()["filters"]!.AsArray().Add(filter);
        return slot;
    }

    private static string[] Shaders(JsonObject slot) =>
        [.. ClassicFilterPresets.GetFilters(slot).Select(filter => Path.GetFileName(filter["id"]!.GetValue<string>()))];

    private static void TestClassicFilterCatalog()
    {
        Equal(18, ClassicFilterCatalog.FilterCount, "filter count constant");
        Equal(18, ClassicFilterCatalog.All.Count, "filter count");
        Equal(73, ClassicFilterCatalog.ControlCount, "control count constant");
        Equal(73, ClassicFilterCatalog.All.Sum(filter => filter.Controls.Count), "control total");
        Equal(18, ClassicFilterCatalog.MaxFiltersPerStack, "stack cap");
        Equal(18, ClassicFilters.All.Count, "existing identity list count");

        var expectedControlCounts = new Dictionary<string, int>
        {
            ["Adjustments.fx"] = 5,
            ["BeautifyDOF.fx"] = 4,
            ["BlacknWhite.fx"] = 5,
            ["Color.fx"] = 4,
            ["Colorblind.fx"] = 3,
            ["DOF.fx"] = 6,
            ["Details.fx"] = 4,
            ["Letterbox.fx"] = 2,
            ["NightMode.fx"] = 1,
            ["NvNewSharpen.fx"] = 2,
            ["NvTiltShift.fx"] = 3,
            ["NvVignette.fx"] = 1,
            ["OldFilm.fx"] = 6,
            ["Painterly.fx"] = 4,
            ["Sharpen.fx"] = 2,
            ["SpecialFX.fx"] = 4,
            ["Splitscreen.fx"] = 7,
            ["Watercolor.fx"] = 10,
        };
        Equal(18, expectedControlCounts.Count, "expected table complete");

        int booleans = 0;
        int ints = 0;
        foreach (ClassicFilterDefinition filter in ClassicFilterCatalog.All)
        {
            True(expectedControlCounts.TryGetValue(filter.Shader, out int expectedCount), $"{filter.Shader} known");
            Equal(expectedCount, filter.Controls.Count, $"{filter.Shader} control count");
            True(filter.Controls.Select(control => control.Id).SequenceEqual(Enumerable.Range(0, expectedCount)),
                $"{filter.Shader} ids contiguous from 0");
            Equal(filter.Shader, Path.GetFileName(filter.Shader), $"{filter.Shader} is a basename");
            True(!string.IsNullOrWhiteSpace(filter.DisplayName), $"{filter.Shader} display name");

            foreach (ClassicFilterControl control in filter.Controls)
            {
                True(!string.IsNullOrWhiteSpace(control.DisplayName), $"{filter.Shader} {control.Id} label");
                Equal(0, control.Dimension, $"{filter.Shader} {control.Id} dimension");
                if (control.IsBoolean)
                {
                    booleans++;
                    Equal(FilterControlType.Boolean, control.ControlType, $"{filter.Shader} {control.Id} controlType");
                    Equal(FilterDataType.Bool, control.DataType, $"{filter.Shader} {control.Id} dataType");
                    True(control.MinValue is null && control.MaxValue is null && control.StepSize is null &&
                         control.UiMinValue is null && control.UiMaxValue is null && control.UiStepSize is null &&
                         control.DefaultValue is null, $"{filter.Shader} {control.Id} boolean has no numeric metadata");
                    True(control.InitialBoolValue is not null, $"{filter.Shader} {control.Id} initial boolean recorded");
                }
                else
                {
                    True(control.ControlType == FilterControlType.Slider, $"{filter.Shader} {control.Id} slider type");
                    True(control.MinValue is not null && control.MaxValue is not null && control.StepSize is not null &&
                         control.UiMinValue is not null && control.UiMaxValue is not null && control.UiStepSize is not null &&
                         control.DefaultValue is not null, $"{filter.Shader} {control.Id} numeric metadata complete");
                    True(control.MaxValue > control.MinValue, $"{filter.Shader} {control.Id} raw bounds ordered");
                    True(control.UiMaxValue > control.UiMinValue, $"{filter.Shader} {control.Id} ui bounds ordered");
                    True(control.StepSize > 0 && control.UiStepSize > 0, $"{filter.Shader} {control.Id} steps positive");
                    True(control.DefaultValue >= control.UiMinValue && control.DefaultValue <= control.UiMaxValue,
                        $"{filter.Shader} {control.Id} default in range");
                    True(control.InitialBoolValue is null, $"{filter.Shader} {control.Id} slider has no initial bool");
                    if (control.DataType == FilterDataType.Int)
                    {
                        ints++;
                        True(control.MinValue == control.UiMinValue && control.MaxValue == control.UiMaxValue &&
                             control.StepSize == 1 && control.UiStepSize == 1,
                            $"{filter.Shader} {control.Id} int is identity-mapped");
                        Equal(string.Empty, control.MeasureUnit, $"{filter.Shader} {control.Id} int unit");
                    }
                    else
                    {
                        Equal(FilterDataType.Float, control.DataType, $"{filter.Shader} {control.Id} slider dataType");
                    }
                }

                Same(control, filter.FindControl(control.Id), $"{filter.Shader} FindControl {control.Id}");
            }

            True(filter.FindControl(expectedCount) is null, $"{filter.Shader} unknown control id");
        }

        Equal(9, booleans, "boolean control count");
        Equal(5, ints, "int control count");

        int index = 0;
        foreach (ClassicFilters.Info info in ClassicFilters.All)
        {
            Equal(info.Shader, ClassicFilterCatalog.All[index].Shader, $"identity order {index}");
            Equal(info.DisplayName, ClassicFilterCatalog.All[index].DisplayName, $"identity name {index}");
            index++;
        }

        var exposure = ClassicFilterCatalog.Get("Adjustments.fx").FindControl(0)!;
        Equal("Exposure", exposure.DisplayName, "exposure label");
        Equal(-1.0, exposure.MinValue!.Value, "exposure raw min");
        Equal(1.0, exposure.MaxValue!.Value, "exposure raw max");
        Equal(0.02, exposure.StepSize!.Value, "exposure raw step");
        Equal(-100.0, exposure.UiMinValue!.Value, "exposure ui min");
        Equal(100.0, exposure.UiMaxValue!.Value, "exposure ui max");
        Equal(2.0, exposure.UiStepSize!.Value, "exposure ui step");
        Equal(10.0, exposure.DefaultValue!.Value, "exposure default");
        Equal(-10.0, ClassicFilterCatalog.Get("Adjustments.fx").FindControl(3)!.DefaultValue!.Value, "shadows default");

        var speed = ClassicFilterCatalog.Get("BeautifyDOF.fx").FindControl(0)!;
        Equal(0.05, speed.MinValue!.Value, "auto dof speed raw min");
        Equal(1.0, speed.MaxValue!.Value, "auto dof speed raw max");
        Equal(5.0, speed.UiMinValue!.Value, "auto dof speed ui min");
        Equal(100.0, speed.UiMaxValue!.Value, "auto dof speed ui max");
        True(ClassicFilterCatalog.Get("BeautifyDOF.fx").FindControl(2)!.InitialBoolValue == true, "auto dof invert z initial");
        True(ClassicFilterCatalog.Get("BeautifyDOF.fx").FindControl(3)!.InitialBoolValue == false, "auto dof invert y initial");

        Equal(70.0, ClassicFilterCatalog.Get("Details.fx").FindControl(1)!.DefaultValue!.Value, "clarity default");
        Equal("HDRToning", ClassicFilterCatalog.Get("Details.fx").FindControl(2)!.DisplayName, "hdr toning label");

        var horizontal = ClassicFilterCatalog.Get("Letterbox.fx").FindControl(0)!;
        Equal(FilterDataType.Int, horizontal.DataType, "letterbox int");
        Equal(21.0, horizontal.DefaultValue!.Value, "letterbox horizontal default");
        Equal(9.0, ClassicFilterCatalog.Get("Letterbox.fx").FindControl(1)!.DefaultValue!.Value, "letterbox vertical default");

        var iteration = ClassicFilterCatalog.Get("Painterly.fx").FindControl(0)!;
        Equal(FilterDataType.Int, iteration.DataType, "painterly iterations int");
        Equal(8.0, iteration.MaxValue!.Value, "painterly iterations max");
        Equal(4.0, ClassicFilterCatalog.Get("Painterly.fx").FindControl(1)!.MinValue!.Value, "painterly sample directions min");

        var rotation = ClassicFilterCatalog.Get(@"C:\Windows\system32\DriverStore\FileRepository\nvmdi.inf_amd64_x\NvCamera\Splitscreen.fx").FindControl(2)!;
        Equal("Rotation", rotation.DisplayName, "rotation label");
        Equal(1.01, rotation.StepSize!.Value, "rotation raw step");
        Equal(-180.0, rotation.UiMinValue!.Value, "rotation ui min");
        Equal("°", rotation.MeasureUnit, "rotation unit");
        True(ClassicFilterCatalog.Get("Splitscreen.fx").FindControl(0)!.IsBoolean, "split and compare boolean");
        True(ClassicFilterCatalog.Get("Splitscreen.fx").FindControl(5)!.IsBoolean, "gradient fade boolean");
        Equal(100.0, ClassicFilterCatalog.Get("Splitscreen.fx").FindControl(6)!.DefaultValue!.Value, "zoom default");

        var tiltAxis = ClassicFilterCatalog.Get("NvTiltShift.fx").FindControl(0)!;
        Equal(180.0, tiltAxis.UiMaxValue!.Value, "tilt axis ui max");
        Equal(0.3, ClassicFilterCatalog.Get("NvTiltShift.fx").FindControl(1)!.StepSize!.Value, "blur size raw step");

        Equal("#", ClassicFilterCatalog.Get("Color.fx").FindControl(2)!.MeasureUnit, "temperature unit");
        Equal(100.0, ClassicFilterCatalog.Get("OldFilm.fx").FindControl(4)!.DefaultValue!.Value, "old film filter strength default");
        Equal(100.0, ClassicFilterCatalog.Get("Colorblind.fx").FindControl(1)!.DefaultValue!.Value, "deuteranopia default");
        Equal(30.0, ClassicFilterCatalog.Get("NightMode.fx").FindControl(0)!.DefaultValue!.Value, "night mode default");
        Equal(10, ClassicFilterCatalog.Get("Watercolor.fx").Controls.Count, "watercolor count");

        Same(ClassicFilterCatalog.Get("Details.fx"), ClassicFilterCatalog.Find("details.FX"), "case-insensitive lookup");
        Same(ClassicFilterCatalog.Get("Details.fx"), ClassicFilterCatalog.Find(@"C:\x\NvCamera\Details.fx"), "path lookup");
        True(ClassicFilterCatalog.Find("Nope.fx") is null, "unknown lookup");
        True(ClassicFilterCatalog.Find("  ") is null, "blank lookup");
        Throws<ClassicFilterException>(() => ClassicFilterCatalog.Get("Nope.fx"), "unknown get throws");
    }

    private static void TestClassicPresetSlots()
    {
        JsonObject doc = NewPresetDocument();
        SeqEqual(new[] { TestExe }, ClassicFilterPresets.GameExePaths(doc), "game keys");

        var game = ClassicFilterPresets.FindGame(doc, TestExe);
        True(game is not null, "exact game lookup");
        Same(game!, ClassicFilterPresets.FindGameByPath(doc, @"c:/games/example/EXAMPLE.exe"), "normalised path lookup");
        Same(game!, ClassicFilterPresets.FindGameByExecutable(doc, "example.EXE"), "executable lookup");
        True(ClassicFilterPresets.FindGame(doc, @"C:\Games\Nope\Nope.exe") is null, "missing exact game");
        True(ClassicFilterPresets.FindGameByExecutable(doc, "Other.exe") is null, "missing executable");

        var mods = ClassicFilterPresets.GetSlotGroup(game!, SlotGroupKind.GameFilters)!;
        Equal(4, ClassicFilterPresets.SlotCountFor(SlotGroupKind.GameFilters), "mods slot count constant");
        Equal(2, ClassicFilterPresets.SlotCountFor(SlotGroupKind.Ansel), "ansel slot count constant");
        Equal("modsSlotsInfo", ClassicFilterPresets.GroupProperty(SlotGroupKind.GameFilters), "mods property");
        Equal("anselSlotsInfo", ClassicFilterPresets.GroupProperty(SlotGroupKind.Ansel), "ansel property");

        Equal(3, ClassicFilterPresets.GetSelectedSlotId(mods), "lastSlotIdx is selected slot");
        Equal(3, ClassicFilterPresets.GetSlotId(ClassicFilterPresets.GetSelectedSlot(mods)!), "selected slot object");
        Equal(2, ClassicFilterPresets.GetSlots(mods).Count, "fixture holds slots 0 and 3 only");
        True(ClassicFilterPresets.GetSlot(mods, 1) is null, "missing slot is null");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.GetSlotId(new JsonObject()), "slot without id");

        ClassicFilterPresets.EnsureSlots(mods, SlotGroupKind.GameFilters);
        var slots = ClassicFilterPresets.GetSlots(mods);
        Equal(4, slots.Count, "mods slots materialised");
        SeqEqual(new[] { 0, 1, 2, 3 }, slots.Select(ClassicFilterPresets.GetSlotId), "slot ids 0..3");
        Equal("settings.None", slots[0]["altText"]!.GetValue<string>(), "none label");
        Equal("1", slots[1]["altText"]!.GetValue<string>(), "slot 1 label");
        Equal("2", slots[2]["altText"]!.GetValue<string>(), "slot 2 label");
        Equal("keep", slots[3]["customSlotField"]!.GetValue<string>(), "existing unknown slot field preserved");
        Equal(1, ClassicFilterPresets.GetFilters(slots[3]).Count, "existing slot filters preserved");
        Equal(0, ClassicFilterPresets.GetFilters(slots[1]).Count, "new slot empty");
        var slot1Stack = slots[1]["filterStack"]!.AsObject();
        True(slot1Stack["filters"] is JsonArray, "new slot stack shape");
        Equal(0, slot1Stack["selectedFilterCount"]!.GetValue<int>(), "new slot selected count");
        True(slot1Stack["upButtonDisabled"]!.GetValue<bool>(), "new slot up disabled");

        string before = ClassicFilterPresets.Serialize(doc);
        ClassicFilterPresets.EnsureSlots(mods, SlotGroupKind.GameFilters);
        Equal(before, ClassicFilterPresets.Serialize(doc), "EnsureSlots idempotent");

        Throws<ClassicFilterException>(() => ClassicFilterPresets.AddFilter(slots[0], "NvVignette.fx", TestShaderDir), "slot 0 cannot take filters");
        Equal(0, ClassicFilterPresets.GetSlotId(slots[0]), "slot 0 id");

        ClassicFilterPresets.SetSelectedSlot(mods, 0, SlotGroupKind.GameFilters);
        Equal(0, ClassicFilterPresets.GetSelectedSlotId(mods), "None selected");
        True(ClassicFilterPresets.GetSelectedSlot(mods) is null, "None selected maps to null");
        ClassicFilterPresets.SetSelectedSlot(mods, 2);
        Equal(2, ClassicFilterPresets.GetSelectedSlotId(mods), "slot 2 selected");
        Equal(2, ClassicFilterPresets.GetSlotId(ClassicFilterPresets.GetSelectedSlot(mods)!), "slot 2 object");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSelectedSlot(mods, 4), "slot id out of range");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSelectedSlot(mods, -1), "negative slot id");

        var ansel = ClassicFilterPresets.EnsureSlotGroup(game!, SlotGroupKind.Ansel);
        Equal(2, ClassicFilterPresets.GetSlots(ansel).Count, "ansel slots materialised");
        SeqEqual(new[] { 0, 1 }, ClassicFilterPresets.GetSlots(ansel).Select(ClassicFilterPresets.GetSlotId), "ansel slot ids 0,1");
        Equal(1, ClassicFilterPresets.GetSelectedSlotId(ansel), "ansel selection 1");
        ClassicFilterPresets.SetSelectedSlot(ansel, 1, SlotGroupKind.Ansel);
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSelectedSlot(ansel, 0, SlotGroupKind.Ansel), "ansel pins selection to 1");
        Same(ansel, ClassicFilterPresets.GetSlotGroup(game!, SlotGroupKind.Ansel), "group lookup");

        var fresh = ClassicFilterPresets.EnsureGame(doc, @"C:\Games\New\new.exe");
        Same(fresh, ClassicFilterPresets.EnsureGame(doc, @"C:\Games\New\new.exe"), "EnsureGame idempotent");
        var freshMods = ClassicFilterPresets.EnsureSlotGroup(fresh, SlotGroupKind.GameFilters);
        Equal(4, ClassicFilterPresets.GetSlots(freshMods).Count, "fresh group gets 4 slots");
        Equal(1, ClassicFilterPresets.GetSelectedSlotId(freshMods), "fresh group selects slot 1");
    }

    private static void TestClassicPresetAddRemove()
    {
        JsonObject doc = NewPresetDocument();
        var game = ClassicFilterPresets.FindGame(doc, TestExe)!;
        var mods = ClassicFilterPresets.GetSlotGroup(game, SlotGroupKind.GameFilters)!;
        ClassicFilterPresets.EnsureSlots(mods, SlotGroupKind.GameFilters);
        var slot1 = ClassicFilterPresets.GetSlot(mods, 1)!;
        var slot2 = ClassicFilterPresets.GetSlot(mods, 2)!;
        var slot3 = ClassicFilterPresets.GetSlot(mods, 3)!;

        Equal(1, ClassicFilterPresets.GetFilters(slot3).Count, "fixture has Details in slot 3");
        True(ClassicFilterPresets.FindFilter(slot3, "Details.fx") is not null, "find existing filter");
        True(ClassicFilterPresets.FindFilter(slot3, "Nope.fx") is null, "find missing filter");

        JsonObject color = ClassicFilterPresets.AddFilter(slot3, "Color.fx");
        Equal(TestShaderDir + @"\Color.fx", color["id"]!.GetValue<string>(), "inherits slot DriverStore directory");
        Equal("Color", color["name"]!.GetValue<string>(), "display name stamped");
        Equal(1, color["stackIdx"]!.GetValue<int>(), "appended stack index");
        Equal(4, color["controls"]!.AsArray().Count, "Color has 4 controls");
        True(color["isSelected"]!.GetValue<bool>(), "new filter selected");
        True(!color["isExpanded"]!.GetValue<bool>(), "new filter collapsed");
        True(!color["isPPEFilter"]!.GetValue<bool>(), "not a PPE filter");
        Equal(0, color["errorCodes"]!.AsArray().Count, "no error codes");
        True(!color["isVisible"]!.GetValue<bool>(), "isVisible false");

        var tintColor = color["controls"]!.AsArray().OfType<JsonObject>().First(c => c["id"]!.GetValue<int>() == 0);
        Equal("TintColor", tintColor["displayName"]!.GetValue<string>(), "tint color label");
        Equal("slider", tintColor["controlType"]!.GetValue<string>(), "tint color controlType");
        Equal("float", tintColor["dataType"]!.GetValue<string>(), "tint color dataType");
        Equal(0.2, tintColor["currentValue"]!.GetValue<double>(), "tint color default raw");
        Equal(20.0, tintColor["currentUIValue"]!.GetValue<double>(), "tint color default ui");
        Equal(20.0, tintColor["defaultValue"]!.GetValue<double>(), "tint color recorded default");
        Equal(0.2, tintColor["currentValueArray"]![0]!.GetValue<double>(), "tint color array default");

        var stack3 = slot3["filterStack"]!.AsObject();
        Equal(2, stack3["selectedFilterCount"]!.GetValue<int>(), "selectedFilterCount updated");
        Equal(false, stack3["upButtonDisabled"]!.GetValue<bool>(), "up enabled with two filters");
        Equal(false, stack3["downButtonDisabled"]!.GetValue<bool>(), "down enabled with two filters");
        Equal("keep", slot3["customSlotField"]!.GetValue<string>(), "slot unknown field kept");
        Equal(7, stack3["customStackField"]!.GetValue<int>(), "stack unknown field kept");

        Throws<ClassicFilterException>(() => ClassicFilterPresets.AddFilter(slot3, "color.FX"), "duplicate shader");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.AddFilter(slot3, TestShaderDir + @"\Color.fx", TestShaderDir), "duplicate by path");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.AddFilter(slot3, "Nope.fx", TestShaderDir), "unknown shader");
        Equal(2, ClassicFilterPresets.GetFilters(slot3).Count, "rejected adds changed nothing");

        JsonObject vignette = ClassicFilterPresets.AddFilter(slot1, "NvVignette.fx", document: doc);
        Equal(TestShaderDir + @"\NvVignette.fx", vignette["id"]!.GetValue<string>(), "inherits document DriverStore directory");
        var stack1 = slot1["filterStack"]!.AsObject();
        Equal(1, stack1["selectedFilterCount"]!.GetValue<int>(), "slot 1 count");
        Equal(true, stack1["upButtonDisabled"]!.GetValue<bool>(), "single filter disables up");
        Equal(true, stack1["downButtonDisabled"]!.GetValue<bool>(), "single filter disables down");
        Equal(1, vignette["controls"]!.AsArray().Count, "Vignette has 1 control");
        Equal("Intensity", vignette["controls"]!.AsArray()[0]!["displayName"]!.GetValue<string>(), "vignette control label");

        JsonObject sharpen = ClassicFilterPresets.AddFilter(slot2, "Sharpen.fx", @"D:\Other\NvCamera");
        Equal(@"D:\Other\NvCamera\Sharpen.fx", sharpen["id"]!.GetValue<string>(), "explicit directory base");
        JsonObject details = ClassicFilterPresets.AddFilter(slot2, "Details.fx", @"E:\Template\NvCamera\OldFilm.fx");
        Equal(@"E:\Template\NvCamera\Details.fx", details["id"]!.GetValue<string>(), "template .fx path base");
        Equal(1, details["stackIdx"]!.GetValue<int>(), "second filter stackIdx 1");

        JsonObject bareDoc = ClassicFilterPresets.Parse(
            "{\"filterPresets\":{\"C:\\\\g.exe\":{\"modsSlotsInfo\":{\"lastSlotIdx\":1,\"slots\":[{\"id\":1,\"filterStack\":{\"filters\":[]}}]}}}}");
        var bareSlot = ClassicFilterPresets.GetSlot(
            ClassicFilterPresets.GetSlotGroup(ClassicFilterPresets.FindGame(bareDoc, @"C:\g.exe")!, SlotGroupKind.GameFilters)!,
            1)!;
        Throws<ClassicFilterException>(() => ClassicFilterPresets.AddFilter(bareSlot, "NvVignette.fx"), "no template refuses");
        True(ClassicFilterPresets.FindShaderDirectory(bareDoc) is null, "bare document has no shader directory");
        Equal(TestShaderDir, ClassicFilterPresets.FindShaderDirectory(doc), "document template directory");
        Equal(TestShaderDir, ClassicFilterPresets.FindShaderDirectoryInSlot(slot3), "slot template directory");

        JsonObject removed = ClassicFilterPresets.RemoveFilter(slot3, "Color.fx");
        Equal("Color.fx", Path.GetFileName(removed["id"]!.GetValue<string>()), "removed node returned");
        Equal(1, ClassicFilterPresets.GetFilters(slot3).Count, "one filter left");
        Equal("Details.fx", Path.GetFileName(ClassicFilterPresets.GetFilters(slot3)[0]["id"]!.GetValue<string>()), "remaining filter");
        Equal(0, ClassicFilterPresets.GetFilters(slot3)[0]["stackIdx"]!.GetValue<int>(), "renumbered to 0");
        Equal(1, slot3["filterStack"]!.AsObject()["selectedFilterCount"]!.GetValue<int>(), "selected count after remove");
        Equal(true, slot3["filterStack"]!.AsObject()["upButtonDisabled"]!.GetValue<bool>(), "up disabled again");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.RemoveFilter(slot3, "Color.fx"), "remove missing throws");

        JsonObject allSlot = SlotNode(1, "1");
        foreach (ClassicFilterDefinition definition in ClassicFilterCatalog.All)
            ClassicFilterPresets.AddFilter(allSlot, definition.Shader, TestShaderDir);
        var all = ClassicFilterPresets.GetFilters(allSlot);
        Equal(18, all.Count, "all 18 filters added");
        SeqEqual(Enumerable.Range(0, 18), all.Select(filter => filter["stackIdx"]!.GetValue<int>()), "indices 0..17");
        SeqEqual(ClassicFilterCatalog.All.Select(definition => definition.Shader), Shaders(allSlot), "catalog order kept");
        Equal(18, allSlot["filterStack"]!.AsObject()["selectedFilterCount"]!.GetValue<int>(), "all selected count");

        JsonObject cappedSlot = SlotNode(1, "1");
        var capFilters = cappedSlot["filterStack"]!.AsObject()["filters"]!.AsArray();
        for (int i = 0; i < 18; i++)
        {
            capFilters.Add(new JsonObject
            {
                ["id"] = TestShaderDir + @"\Unknown" + i + ".fx",
                ["name"] = "Unknown " + i,
                ["isSelected"] = false,
                ["stackIdx"] = i,
                ["controls"] = new JsonArray(),
            });
        }

        ThrowsContaining<ClassicFilterException>(
            () => ClassicFilterPresets.AddFilter(cappedSlot, "NvVignette.fx", TestShaderDir),
            "stack cap", "stack cap enforced");
    }

    private static void TestClassicPresetReorder()
    {
        JsonObject doc = NewPresetDocument();
        var slot = TestSlot(doc, 3);
        ClassicFilterPresets.AddFilter(slot, "Color.fx");
        ClassicFilterPresets.AddFilter(slot, "Sharpen.fx");
        ClassicFilterPresets.AddFilter(slot, "NvVignette.fx");

        SeqEqual(new[] { "Details.fx", "Color.fx", "Sharpen.fx", "NvVignette.fx" }, Shaders(slot), "initial order");

        ClassicFilterPresets.MoveFilter(slot, "NvVignette.fx", 0);
        SeqEqual(new[] { "NvVignette.fx", "Details.fx", "Color.fx", "Sharpen.fx" }, Shaders(slot), "moved to front");
        SeqEqual(new[] { 0, 1, 2, 3 }, ClassicFilterPresets.GetFilters(slot).Select(filter => filter["stackIdx"]!.GetValue<int>()), "stackIdx stamped 0..3");
        SeqEqual(Shaders(slot), ((JsonArray)slot["filterStack"]!.AsObject()["filters"]!).Select(node => Path.GetFileName(node!["id"]!.GetValue<string>())), "array rewritten in stack order");

        ClassicFilterPresets.MoveFilter(slot, "NvVignette.fx", 2);
        SeqEqual(new[] { "Details.fx", "Color.fx", "NvVignette.fx", "Sharpen.fx" }, Shaders(slot), "moved to middle");

        ClassicFilterPresets.MoveFilter(slot, "Details.fx", 3);
        SeqEqual(new[] { "Color.fx", "NvVignette.fx", "Sharpen.fx", "Details.fx" }, Shaders(slot), "moved to end");
        SeqEqual(new[] { 0, 1, 2, 3 }, ClassicFilterPresets.GetFilters(slot).Select(filter => filter["stackIdx"]!.GetValue<int>()), "stackIdx contiguous");
        True(ClassicFilterPresets.FindControl(slot, "Color.fx", 0) is not null, "control lookup survives reorder");

        Throws<ClassicFilterException>(() => ClassicFilterPresets.MoveFilter(slot, "Color.fx", 4), "target out of range");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.MoveFilter(slot, "Color.fx", -1), "negative target");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.MoveFilter(slot, "Nope.fx", 0), "unknown shader move");

        var filters = slot["filterStack"]!.AsObject()["filters"]!.AsArray();
        filters[0]!["stackIdx"] = 40;
        filters[1]!["stackIdx"] = 7;
        filters[2]!["stackIdx"] = 7;
        filters[3]!["stackIdx"] = 1;
        ClassicFilterPresets.NormalizeStack(slot);
        SeqEqual(new[] { "Details.fx", "NvVignette.fx", "Sharpen.fx", "Color.fx" }, Shaders(slot), "normalised by stackIdx, ties stable");
        SeqEqual(new[] { 0, 1, 2, 3 }, ClassicFilterPresets.GetFilters(slot).Select(filter => filter["stackIdx"]!.GetValue<int>()), "normalised indices");

        ClassicFilterPresets.ClearSlot(slot);
        Equal(0, ClassicFilterPresets.GetFilters(slot).Count, "slot cleared");
        Equal(0, slot["filterStack"]!.AsObject()["selectedFilterCount"]!.GetValue<int>(), "count reset");
        Equal(true, slot["filterStack"]!.AsObject()["upButtonDisabled"]!.GetValue<bool>(), "empty stack buttons disabled");
        Equal("keep", slot["customSlotField"]!.GetValue<string>(), "slot fields survive edits");
    }

    private static void TestClassicPresetSliders()
    {
        Near(48, ClassicFilterPresets.SnapSliderValue(50, -50, 250, 7), 1e-9, "snap 50 -> 48");
        Near(48, ClassicFilterPresets.SnapSliderValue(48, -50, 250, 7), 1e-9, "on-grid value unchanged");
        Near(-50, ClassicFilterPresets.SnapSliderValue(-9999, -50, 250, 7), 1e-9, "clamped low");
        Near(244, ClassicFilterPresets.SnapSliderValue(9999, -50, 250, 7), 1e-9, "grid max is last point at or below uiMax");
        Near(-43, ClassicFilterPresets.SnapSliderValue(-46, -50, 250, 7), 1e-9, "rounds to nearest grid point");
        Near(250, ClassicFilterPresets.SnapSliderValue(9999, 0, 250, 0), 1e-9, "zero step clamps only");
        Near(37, ClassicFilterPresets.SnapSliderValue(37, 0, 250, double.NaN), 1e-9, "NaN step clamps only");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SnapSliderValue(double.NaN, 0, 1, 1), "NaN value rejected");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SnapSliderValue(0, 1, 1, 1), "empty range rejected");

        Near(0.3, ClassicFilterPresets.UiToRaw(30, -100, 100, -1, 1), 1e-12, "raw from ui");
        Near(0.5, ClassicFilterPresets.UiToRaw(50, 0, 100, 0, 1), 1e-12, "raw 0..1");
        Near(50, ClassicFilterPresets.RawToUi(0.5, 0, 1, 0, 100), 1e-12, "ui from raw");
        Near(14, ClassicFilterPresets.RawToUi(14, 1, 30, 1, 30), 1e-12, "int identity");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.UiToRaw(1, 0, 0, 0, 1), "zero ui span rejected");

        JsonObject doc = NewPresetDocument();
        var slot = TestSlot(doc, 3);
        ClassicFilterPresets.AddFilter(slot, "Adjustments.fx");

        Equal(54.0, ClassicFilterPresets.SetSliderValue(slot, "Adjustments.fx", 0, 53.2), "snapped 53.2 -> 54");
        JsonObject exposure = ClassicFilterPresets.FindControl(slot, "Adjustments.fx", 0)!;
        Equal(54.0, exposure["currentUIValue"]!.GetValue<double>(), "currentUIValue written");
        Near(0.54, exposure["currentValue"]!.GetValue<double>(), 1e-12, "currentValue mapped");
        Near(0.54, exposure["currentValueArray"]![0]!.GetValue<double>(), 1e-12, "currentValueArray synced");
        Equal(54.0, ClassicFilterPresets.GetSliderUiValue(exposure), "ui value read back");
        Equal(10.0, ClassicFilterPresets.GetDefaultUiValue(exposure)!.Value, "default value exposed");
        Equal(1, exposure["currentValueArray"]!.AsArray().Count, "array length preserved");

        Equal(37.0, ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 0, 37), "sharpen snapped");
        JsonObject sharpen = ClassicFilterPresets.FindControl(slot, "Details.fx", 0)!;
        Equal(37.0, sharpen["currentUIValue"]!.GetValue<double>(), "sharpen ui");
        Near(0.37, sharpen["currentValue"]!.GetValue<double>(), 1e-12, "sharpen raw");
        Near(0.37, sharpen["currentValueArray"]![0]!.GetValue<double>(), 1e-12, "sharpen array");

        ClassicFilterPresets.AddFilter(slot, "Letterbox.fx");
        Equal(14.0, ClassicFilterPresets.SetSliderValue(slot, "Letterbox.fx", 0, 14), "int slider accepted");
        JsonObject horizontal = ClassicFilterPresets.FindControl(slot, "Letterbox.fx", 0)!;
        Equal("int", horizontal["dataType"]!.GetValue<string>(), "letterbox dataType");
        Equal(14.0, horizontal["currentValue"]!.GetValue<double>(), "int raw identity");
        Equal(14.0, horizontal["currentUIValue"]!.GetValue<double>(), "int ui");
        Equal(14.0, horizontal["currentValueArray"]![0]!.GetValue<double>(), "int array");
        True(!ClassicFilterPresets.Serialize(doc).Contains("14.0", StringComparison.Ordinal), "integral doubles serialise without .0");
        Equal(ControlResetResult.Reset, ClassicFilterPresets.ResetControl(slot, "Letterbox.fx", 0), "int reset");
        Equal(21.0, horizontal["currentUIValue"]!.GetValue<double>(), "letterbox default 21");

        ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 1, 0);
        Equal(ControlResetResult.Reset, ClassicFilterPresets.ResetControl(slot, "Details.fx", 1), "clarity reset");
        JsonObject clarity = ClassicFilterPresets.FindControl(slot, "Details.fx", 1)!;
        Equal(70.0, clarity["currentUIValue"]!.GetValue<double>(), "clarity default ui");
        Near(0.7, clarity["currentValue"]!.GetValue<double>(), 1e-12, "clarity default raw");
        Near(0.7, clarity["currentValueArray"]![0]!.GetValue<double>(), 1e-12, "clarity default array");

        JsonObject probeSlot = ProbeSlot();
        Equal(48.0, ClassicFilterPresets.SetSliderValue(probeSlot, "Probe.fx", 0, 50), "probe snaps 50 -> 48");
        JsonObject probe = ClassicFilterPresets.FindControl(probeSlot, "Probe.fx", 0)!;
        Near(5.0 * (48.0 + 50.0) / 300.0, probe["currentValue"]!.GetValue<double>(), 1e-12, "probe normalised");
        Near(probe["currentValue"]!.GetValue<double>(), probe["currentValueArray"]![0]!.GetValue<double>(), 0.0, "probe array synced");
        Equal(244.0, ClassicFilterPresets.SetSliderValue(probeSlot, "Probe.fx", 0, 250), "probe max reachable 244");
        Near(5.0 * (244.0 + 50.0) / 300.0, probe["currentValue"]!.GetValue<double>(), 1e-12, "probe max raw");
        Equal(ControlResetResult.Reset, ClassicFilterPresets.ResetControl(probeSlot, "Probe.fx", 0), "probe reset");
        Equal(-1.0, probe["currentUIValue"]!.GetValue<double>(), "probe reset snaps off-grid default 0 to -1");
        Near(5.0 * 49.0 / 300.0, probe["currentValue"]!.GetValue<double>(), 1e-12, "probe reset raw follows snapped default");

        ClassicFilterPresets.SetSliderValue(probeSlot, "Probe.fx", 0, 48);
        probe.Remove("defaultValue");
        Equal(ControlResetResult.NoRecordedDefault, ClassicFilterPresets.ResetControl(probeSlot, "Probe.fx", 0), "missing default is explicit");
        Equal(48.0, probe["currentUIValue"]!.GetValue<double>(), "value untouched without default");
        True(ClassicFilterPresets.GetDefaultUiValue(probe) is null, "no default readable");

        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 0, 101), "above uiMax");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 0, -1), "below uiMin");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 0, double.NaN), "NaN rejected");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 0, double.PositiveInfinity), "infinity rejected");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 99, 10), "unknown control id");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "Nope.fx", 0, 10), "unknown shader");
        ClassicFilterPresets.AddFilter(slot, "BeautifyDOF.fx");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "BeautifyDOF.fx", 2, 1), "slider setter rejects boolean");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetBooleanValue(slot, "Details.fx", 0, true), "boolean setter rejects slider");

        JsonObject brokenSlot = ProbeSlot();
        JsonObject broken = ClassicFilterPresets.FindControl(brokenSlot, "Probe.fx", 0)!;
        broken.Remove("uiStepSize");
        ThrowsContaining<ClassicFilterException>(
            () => ClassicFilterPresets.SetSliderValue(brokenSlot, "Probe.fx", 0, 10),
            "uiStepSize", "missing stored uiStepSize refuses");

        JsonObject noArraySlot = ProbeSlot();
        JsonObject noArray = ClassicFilterPresets.FindControl(noArraySlot, "Probe.fx", 0)!;
        noArray.Remove("currentValueArray");
        ClassicFilterPresets.SetSliderValue(noArraySlot, "Probe.fx", 0, 20);
        Equal(1, noArray["currentValueArray"]!.AsArray().Count, "missing array created for slider");
        Near(noArray["currentValue"]!.GetValue<double>(), noArray["currentValueArray"]![0]!.GetValue<double>(), 0.0, "created array synced");

        JsonObject dimSlot = ProbeSlot();
        JsonObject dimControl = ClassicFilterPresets.FindControl(dimSlot, "Probe.fx", 0)!;
        dimControl["dimension"] = 1;
        dimControl["currentValueArray"] = new JsonArray(0.0, 0.0);
        ClassicFilterPresets.SetSliderValue(dimSlot, "Probe.fx", 0, 48);
        Near(0.0, dimControl["currentValueArray"]![0]!.GetValue<double>(), 0.0, "other dimension untouched");
        Near(dimControl["currentValue"]!.GetValue<double>(), dimControl["currentValueArray"]![1]!.GetValue<double>(), 0.0, "dimension slot synced");
    }

    private static void TestClassicPresetBooleans()
    {
        JsonObject doc = NewPresetDocument();
        var slot = TestSlot(doc, 3);
        ClassicFilterPresets.AddFilter(slot, "BeautifyDOF.fx");

        JsonObject axis = ClassicFilterPresets.FindControl(slot, "BeautifyDOF.fx", 2)!;
        True(ClassicFilterPresets.IsBooleanControl(axis), "boolean detected");
        Equal(JsonValueKind.True, axis["currentValue"]!.GetValueKind(), "initial value from catalog");
        True(ClassicFilterPresets.GetBooleanValue(axis), "initial true");
        True(ClassicFilterPresets.GetDefaultUiValue(axis) is null, "boolean has no default");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.GetSliderUiValue(axis), "boolean is not a slider");

        string[] absentFields =
        [
            "minValue", "maxValue", "stepSize", "uiMinValue", "uiMaxValue",
            "uiStepSize", "currentUIValue", "defaultValue",
        ];
        foreach (string field in absentFields)
            True(!axis.ContainsKey(field), $"authored boolean lacks {field}");

        ClassicFilterPresets.SetBooleanValue(slot, "BeautifyDOF.fx", 2, false);
        Equal(JsonValueKind.False, axis["currentValue"]!.GetValueKind(), "currentValue stays a JSON bool");
        Equal(JsonValueKind.False, axis["currentValueArray"]![0]!.GetValueKind(), "array synced as JSON bool");
        True(!ClassicFilterPresets.GetBooleanValue(axis), "value false");
        foreach (string field in absentFields)
            True(!axis.ContainsKey(field), $"{field} never written on a boolean");

        True(ClassicFilterPresets.ToggleBoolean(slot, "BeautifyDOF.fx", 2), "toggle to true");
        True(axis["currentValue"]!.GetValue<bool>(), "toggled true");
        Equal(JsonValueKind.True, axis["currentValueArray"]![0]!.GetValueKind(), "array toggled true");
        True(!ClassicFilterPresets.ToggleBoolean(slot, "BeautifyDOF.fx", 2), "toggle to false");

        Equal(ControlResetResult.NoRecordedDefault, ClassicFilterPresets.ResetControl(slot, "BeautifyDOF.fx", 2), "booleans have no default");
        Equal(JsonValueKind.False, axis["currentValue"]!.GetValueKind(), "reset left boolean alone");
        foreach (string field in absentFields)
            True(!axis.ContainsKey(field), $"{field} not invented by reset");

        JsonObject flagSlot = FlagSlot();
        JsonObject flag = ClassicFilterPresets.FindControl(flagSlot, "Flag.fx", 0)!;
        ClassicFilterPresets.SetBooleanValue(flagSlot, "Flag.fx", 0, true);
        Equal(JsonValueKind.True, flag["currentValue"]!.GetValueKind(), "bare boolean set");
        True(!flag.ContainsKey("currentValueArray"), "absent array not invented");
        foreach (string field in absentFields)
            True(!flag.ContainsKey(field), $"{field} not invented on bare boolean");

        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetSliderValue(slot, "BeautifyDOF.fx", 2, 1), "slider setter rejects boolean");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetBooleanValue(slot, "BeautifyDOF.fx", 0, true), "boolean setter rejects slider");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.ToggleBoolean(slot, "BeautifyDOF.fx", 99), "unknown boolean id");
        Throws<ClassicFilterException>(() => ClassicFilterPresets.SetBooleanValue(slot, "Nope.fx", 0, true), "unknown filter");
        Throws<ClassicFilterException>(
            () => ClassicFilterPresets.GetBooleanValue(ClassicFilterPresets.FindControl(slot, "BeautifyDOF.fx", 0)!),
            "GetBooleanValue rejects slider");
    }

    private static void TestClassicPresetRoundTrip()
    {
        const string json =
            "{\"filterPresets\":{\"C:\\\\Games\\\\Example\\\\Example.exe\":{\"futureGameField\":{\"nested\":[1,2,3]}," +
            "\"modsSlotsInfo\":{\"lastSlotIdx\":3,\"futureGroupField\":true,\"slots\":[{\"id\":3,\"altText\":\"3\",\"custom\":[1.5,true,null]," +
            "\"filterStack\":{\"filters\":[{\"id\":\"C:\\\\Windows\\\\system32\\\\DriverStore\\\\FileRepository\\\\nvmdi.inf_amd64_test\\\\NvCamera\\\\Details.fx\"," +
            "\"name\":\"Details\",\"isSelected\":true,\"stackIdx\":0,\"controls\":[{\"controlType\":\"slider\",\"displayName\":\"Schärfen\"," +
            "\"currentValueArray\":[0.19999999999999996],\"id\":0,\"dataType\":\"float\",\"minValue\":0,\"maxValue\":1,\"stepSize\":0.01," +
            "\"currentValue\":0.19999999999999996,\"uiMinValue\":0,\"uiMaxValue\":100,\"uiStepSize\":1,\"currentUIValue\":20,\"defaultValue\":50," +
            "\"futureControlField\":\"x\"},{\"controlType\":\"boolean\",\"displayName\":\"Flag\",\"currentValueArray\":[true],\"id\":1," +
            "\"dataType\":\"bool\",\"currentValue\":true,\"futureBoolField\":1}],\"isPPEFilter\":false,\"isExpanded\":true,\"errorCodes\":[]," +
            "\"isVisible\":false,\"futureFilterField\":null}],\"selectedFilterCount\":1,\"upButtonDisabled\":true,\"downButtonDisabled\":true," +
            "\"futureStackField\":\"s\"}}]}}},\"futureTopLevel\":{\"nested\":[1,2,3]}}";

        JsonObject doc = ClassicFilterPresets.Parse(json);
        Equal(json, ClassicFilterPresets.Serialize(doc), "round-trip is byte-identical (raw non-ASCII, float noise, unknown fields)");
        True(!ClassicFilterPresets.Serialize(doc).Contains("\\u00", StringComparison.Ordinal), "non-ASCII stays raw");
        Throws<InvalidDataException>(() => ClassicFilterPresets.Parse("{\"other\":1}"), "non-preset rejected");
        Throws<InvalidDataException>(() => ClassicFilterPresets.Parse("[]"), "non-object rejected");
        Throws<InvalidDataException>(() => ClassicFilterPresets.Parse("{not json"), "invalid json rejected");
        Throws<InvalidDataException>(() => ClassicFilterPresets.Serialize(new JsonObject()), "serialize validates shape");

        var game = ClassicFilterPresets.FindGame(doc, TestExe)!;
        var mods = ClassicFilterPresets.GetSlotGroup(game, SlotGroupKind.GameFilters)!;
        var slot = ClassicFilterPresets.GetSlot(mods, 3)!;

        ClassicFilterPresets.AddFilter(slot, "Color.fx");
        ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 0, 37);
        ClassicFilterPresets.SetBooleanValue(slot, "Details.fx", 1, false);

        string edited = ClassicFilterPresets.Serialize(doc);
        JsonObject again = ClassicFilterPresets.Parse(edited);
        var game2 = ClassicFilterPresets.FindGame(again, TestExe)!;
        var mods2 = ClassicFilterPresets.GetSlotGroup(game2, SlotGroupKind.GameFilters)!;
        var slot2 = ClassicFilterPresets.GetSlot(mods2, 3)!;
        var stack2 = slot2["filterStack"]!.AsObject();
        var details2 = ClassicFilterPresets.FindFilter(slot2, "Details.fx")!;
        var controls2 = details2["controls"]!.AsArray();
        var sharpen2 = controls2.OfType<JsonObject>().First(control => control["id"]!.GetValue<int>() == 0);
        var flag2 = controls2.OfType<JsonObject>().First(control => control["id"]!.GetValue<int>() == 1);

        Equal("s", stack2["futureStackField"]!.GetValue<string>(), "unknown stack field preserved");
        Equal(2, stack2["filters"]!.AsArray().Count, "filter added alongside");
        True(ClassicFilterPresets.FindFilter(slot2, "Color.fx") is not null, "added filter survives");
        Equal("x", sharpen2["futureControlField"]!.GetValue<string>(), "unknown control field preserved");
        Equal("Schärfen", sharpen2["displayName"]!.GetValue<string>(), "localised displayName preserved");
        Equal(37.0, sharpen2["currentUIValue"]!.GetValue<double>(), "edit applied");
        Equal(1, flag2["futureBoolField"]!.GetValue<int>(), "unknown boolean field preserved");
        Equal(JsonValueKind.False, flag2["currentValue"]!.GetValueKind(), "boolean edit applied");
        True(details2.ContainsKey("futureFilterField") && details2["futureFilterField"] is null, "null unknown filter field preserved");
        Equal(true, game2["modsSlotsInfo"]!.AsObject()["futureGroupField"]!.GetValue<bool>(), "unknown group field preserved");
        Equal(3, game2["futureGameField"]!.AsObject()["nested"]!.AsArray()[2]!.GetValue<int>(), "unknown game field preserved");
        Equal(1.5, slot2["custom"]!.AsArray()[0]!.GetValue<double>(), "unknown array entry preserved");
        Equal(3, again["futureTopLevel"]!.AsObject()["nested"]!.AsArray()[2]!.GetValue<int>(), "unknown top-level field preserved");
        Equal("3", slot2["altText"]!.GetValue<string>(), "slot fields preserved");
        True(!edited.Contains("\\u00", StringComparison.Ordinal), "edited output keeps non-ASCII raw");
    }

    private static byte[] PresetDataKey()
    {
        var key = new List<byte> { 0x00, 0x03, 0x0A, 0x01, 0x01, 0x10 };
        key.AddRange(Encoding.BigEndianUnicode.GetBytes("FilterPresets_v1"));
        return key.ToArray();
    }

    private static byte[] PresetExistsKey()
    {
        var key = new List<byte> { 0x00, 0x03, 0x0A, 0x02, 0x01, 0x10 };
        key.AddRange(Encoding.BigEndianUnicode.GetBytes("FilterPresets_v1"));
        return key.ToArray();
    }

    private static void WriteVarint(List<byte> bytes, ulong value)
    {
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
    }

    private static byte[] CloneValue(string json, ulong version)
    {
        var bytes = new List<byte>();
        WriteVarint(bytes, version);
        bytes.AddRange(new byte[]
        {
            0xFF, 0x15, 0xFE,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0xFF, 0x0F, 0x22,
        });
        byte[] payload = Encoding.Latin1.GetBytes(json);
        WriteVarint(bytes, (ulong)payload.Length);
        bytes.AddRange(payload);
        return bytes.ToArray();
    }

    private static void WriteSyntheticManifest(string storeDirectory, string name, ulong lastSequence)
    {
        var edit = new List<byte>();
        WriteVarint(edit, 2);
        WriteVarint(edit, 7);
        WriteVarint(edit, 9);
        WriteVarint(edit, 20);
        WriteVarint(edit, 4);
        WriteVarint(edit, lastSequence);
        LevelDbLog.AppendBatch(Path.Combine(storeDirectory, name), edit.ToArray());
        File.WriteAllText(Path.Combine(storeDirectory, "CURRENT"), name + "\n");
    }

    private static void TestFilterStoreIo()
    {
        string root = Path.Combine(Path.GetTempPath(), "nvoc-filterstore-" + Guid.NewGuid().ToString("N"));
        string store = Path.Combine(root, "store");
        string backups = Path.Combine(root, "backups");
        Directory.CreateDirectory(store);

        try
        {
            byte[] dataKey = PresetDataKey();
            byte[] existsKey = PresetExistsKey();
            JsonObject doc = NewPresetDocument();
            string originalJson = ClassicFilterPresets.Serialize(doc);
            string log = Path.Combine(store, "000004.log");

            LevelDbLog.AppendBatch(log, LevelDbLog.BuildWriteBatch(100, new[] { (dataKey, (byte[]?)CloneValue(originalJson, 40)) }));
            LevelDbLog.AppendBatch(log, LevelDbLog.BuildWriteBatch(200, new[] { (existsKey, (byte[]?)new byte[] { 1, 2, 3 }) }));
            WriteSyntheticManifest(store, "MANIFEST-000001", 400);

            Equal(log, FilterStoreIo.FindActiveLog(store), "active log is the highest numbered .log");
            True(FilterStoreIo.IsLogUnlocked(store), "unlocked before write");
            True(FilterStoreIo.ReadPresets(Path.Combine(root, "missing")) is null, "missing store reads null");

            JsonObject? read = FilterStoreIo.ReadPresets(store);
            True(read is not null, "synthetic preset read back");
            Equal(originalJson, ClassicFilterPresets.Serialize(read!), "read document matches original");
            SeqEqual(new[] { TestExe }, ClassicFilterPresets.GameExePaths(read!), "read games");

            var mods = ClassicFilterPresets.GetSlotGroup(ClassicFilterPresets.FindGame(read!, TestExe)!, SlotGroupKind.GameFilters)!;
            var slot = ClassicFilterPresets.GetSlot(mods, 3)!;
            ClassicFilterPresets.SetSliderValue(slot, "Details.fx", 0, 37);
            byte[] logBeforeWrite = File.ReadAllBytes(log);
            string expectedBackupHash = Convert.ToHexString(SHA256.HashData(logBeforeWrite));

            FilterStoreWriteResult result = FilterStoreIo.WriteOverlayClosed(store, read!, backups);
            Equal(log, result.LogPath, "write targets active log");
            Equal(401UL, result.Sequence, "sequence outranks manifest 400");
            Equal(41UL, result.ValueVersion, "value version bumped from 40 to 41");
            Equal((long)logBeforeWrite.Length, result.BytesBefore, "bytes before recorded");
            True(result.BytesAfter > result.BytesBefore, "log grew");
            Equal(result.Json, ClassicFilterPresets.Serialize(read!), "result carries written JSON");
            True(Directory.Exists(result.BackupDirectory), "backup folder created");

            string backupLog = Path.Combine(result.BackupDirectory, "000004.log");
            True(File.Exists(backupLog), "backup contains the active log");
            Equal(expectedBackupHash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(backupLog))), "backup SHA-256 matches pre-write log");
            JsonObject backupDoc = FilterStoreIo.ReadPresets(result.BackupDirectory)!;
            Equal(10.0, TestControl(backupDoc, 3, "Details.fx", 0)["currentUIValue"]!.GetValue<double>(), "backup holds the old value");

            JsonObject after = FilterStoreIo.ReadPresets(store)!;
            Equal(result.Json, ClassicFilterPresets.Serialize(after), "stored document equals written document");
            Equal(37.0, TestControl(after, 3, "Details.fx", 0)["currentUIValue"]!.GetValue<double>(), "new value persisted");

            var lastOps = LevelDbLog.ParseWriteBatch(LevelDbLog.ReadBatches(log)[^1]);
            Equal(1, lastOps.Count, "one put appended");
            True(lastOps[0].Key!.SequenceEqual(dataKey), "existing data key bytes reused verbatim");
            Equal(result.Json, FilterStore.DecodeCloneValue(lastOps[0].Value!), "one-byte value also decodes via FilterStore");

            FilterStoreWriteResult second = FilterStoreIo.WriteOverlayClosed(store, after, backups);
            Equal(42UL, second.ValueVersion, "second write version 42");
            Equal(402UL, second.Sequence, "second write sequence 402");

            JsonObject specialDoc = ClassicFilterPresets.Parse(second.Json);
            TestControl(specialDoc, 3, "Details.fx", 0)["displayName"] = "Schärfen 強";
            FilterStoreWriteResult third = FilterStoreIo.WriteOverlayClosed(store, specialDoc, backups);
            byte[] thirdValue = LevelDbLog.ParseWriteBatch(LevelDbLog.ReadBatches(log)[^1])[0].Value!;
            Equal((byte)0x63, thirdValue[1 + 17], "two-byte V8 string tag used");
            JsonObject specialRead = FilterStoreIo.ReadPresets(store)!;
            Equal(third.Json, ClassicFilterPresets.Serialize(specialRead), "two-byte document round-trips");
            Equal("Schärfen 強", TestControl(specialRead, 3, "Details.fx", 0)["displayName"]!.GetValue<string>(), "two-byte displayName preserved");

            JsonObject bigDoc = ClassicFilterPresets.Parse(third.Json);
            ClassicFilterPresets.FindGame(bigDoc, TestExe)!["padding"] = new string('p', 50_000);
            FilterStoreWriteResult big = FilterStoreIo.WriteOverlayClosed(store, bigDoc, backups);
            Equal(big.Json, ClassicFilterPresets.Serialize(FilterStoreIo.ReadPresets(store)!), "large document round-trips");
            True(big.BytesAfter - big.BytesBefore > 32768, "large batch fragmented across blocks");

            long lengthBeforeLockedAttempt = new FileInfo(log).Length;
            using (var holder = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                True(!FilterStoreIo.IsLogUnlocked(store), "held log reports locked");
                Throws<FilterStoreWriteException>(() => FilterStoreIo.WriteOverlayClosed(store, bigDoc, backups), "locked log refuses");
            }

            Equal(lengthBeforeLockedAttempt, new FileInfo(log).Length, "refused write left log untouched");
            True(FilterStoreIo.IsLogUnlocked(store), "unlocked again after holder closes");

            string emptyStore = Path.Combine(root, "empty");
            Directory.CreateDirectory(emptyStore);
            True(FilterStoreIo.FindActiveLog(emptyStore) is null, "no log found");
            Throws<FilterStoreWriteException>(() => FilterStoreIo.WriteOverlayClosed(emptyStore, bigDoc, backups), "store without log refuses");

            string noRecordStore = Path.Combine(root, "norecord");
            Directory.CreateDirectory(noRecordStore);
            LevelDbLog.AppendBatch(
                Path.Combine(noRecordStore, "000003.log"),
                LevelDbLog.BuildWriteBatch(5, new[] { (existsKey, (byte[]?)new byte[] { 9 }) }));
            True(FilterStoreIo.ReadPresets(noRecordStore) is null, "exists-entry alone is not the document");
            Throws<FilterStoreWriteException>(() => FilterStoreIo.WriteOverlayClosed(noRecordStore, bigDoc, backups), "store without record refuses");

            string tableStore = Path.Combine(root, "tables");
            Directory.CreateDirectory(tableStore);
            LevelDbLog.AppendBatch(
                Path.Combine(tableStore, "000004.log"),
                LevelDbLog.BuildWriteBatch(100, new[] { (dataKey, (byte[]?)CloneValue(originalJson, 40)) }));
            File.WriteAllBytes(Path.Combine(tableStore, "000005.ldb"), new byte[] { 1, 2, 3 });
            Throws<FilterStoreWriteException>(() => FilterStoreIo.WriteOverlayClosed(tableStore, doc, backups), "table without manifest refuses");
            WriteSyntheticManifest(tableStore, "MANIFEST-000002", 900);
            FilterStoreWriteResult tableWrite = FilterStoreIo.WriteOverlayClosed(tableStore, doc, backups);
            Equal(901UL, tableWrite.Sequence, "manifest sequence outranks log and tables");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    private static void TestAnselIpcRequestEnvelope()
    {
        // AnselIPCMessage{request(1): AnselIPCRequest{getFilterListRequest(3): {}}}
        SeqEqual(new byte[] { 0x0A, 0x02, 0x1A, 0x00 }, AnselIpc.GetFilterListRequest(), "get filter list request bytes");
        // getStackInfoRequest is oneof field 47 -> tag 0x17A -> FA 02.
        SeqEqual(new byte[] { 0x0A, 0x03, 0xFA, 0x02, 0x00 }, AnselIpc.GetStackInfoRequest(), "get stack info request bytes");

        AnselIpcMessage list = AnselIpc.Parse(AnselIpc.GetFilterListRequest());
        Equal(AnselIpcDirection.Request, list.Direction, "direction");
        Equal(AnselIpc.RequestGetFilterList, list.OneofField, "oneof field");
        Equal("GetFilterListRequest", list.OneofName, "oneof name");
        Equal(0, list.Payload.Length, "empty payload");

        AnselIpcMessage stack = AnselIpc.Parse(AnselIpc.GetStackInfoRequest());
        Equal(AnselIpc.RequestGetStackInfo, stack.OneofField, "stack info field");
        Equal("GetStackInfoRequest", stack.OneofName, "stack info name");

        AnselIpcMessage version = AnselIpc.Parse(AnselIpc.IpcVersionRequest());
        Equal(AnselIpc.RequestIpcVersion, version.OneofField, "version field");
        Equal("IpcVersionRequest", version.OneofName, "version name");

        // SetAnselEnabledRequest(7, 9, 0, enabled=true, leave=true, pause=false):
        // request{oneof 1{1:7, 2:9, 3:0, 4:true, 5:true, 6:false}} -> 16 bytes on the wire.
        byte[] enable = AnselIpc.SetAnselEnabledRequest(7, 9, 0, enabled: true);
        Equal(16, enable.Length, "session enable length");
        SeqEqual(new byte[] { 0x0A, 0x0E, 0x0A, 0x0C, 0x08, 0x07, 0x10, 0x09, 0x18, 0x00, 0x20, 0x01, 0x28, 0x01, 0x30, 0x00 },
            enable, "session enable bytes");
        AnselIpcMessage enabled = AnselIpc.Parse(enable);
        Equal(AnselIpc.RequestSetAnselEnabled, enabled.OneofField, "session enable oneof");
        Equal("SetAnselEnabledRequest", enabled.OneofName, "session enable name");
        Equal((ulong?)7, AnselIpc.ReadVarint(enabled.Payload, 1), "major");
        Equal((ulong?)9, AnselIpc.ReadVarint(enabled.Payload, 2), "minor");
        Equal((ulong?)0, AnselIpc.ReadVarint(enabled.Payload, 3), "patch");
        Equal((ulong?)1, AnselIpc.ReadVarint(enabled.Payload, 4), "enabled flag");
        Equal((ulong?)1, AnselIpc.ReadVarint(enabled.Payload, 5), "leave filters flag");
        Equal((ulong?)0, AnselIpc.ReadVarint(enabled.Payload, 6), "pause flag");

        byte[] disable = AnselIpc.SetAnselEnabledRequest(7, 9, 0, enabled: false);
        Equal((ulong?)0, AnselIpc.ReadVarint(AnselIpc.Parse(disable).Payload, 4), "disabled flag");

        Throws<InvalidDataException>(() => AnselIpc.Parse(new byte[] { 0x0A, 0x05, 0x1A }), "truncated inner");
        Throws<InvalidDataException>(() => AnselIpc.Parse(new byte[] { 0x08, 0x01 }), "wrong outer wire type");
        Throws<InvalidDataException>(() => AnselIpc.Parse(new byte[] { 0x12, 0x00 }), "empty response");
    }

    private static void TestAnselIpcResponseParse()
    {
        static byte[] Utf8Field(int field, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            var list = new List<byte>();
            list.Add((byte)((field << 3) | 2));
            list.Add((byte)bytes.Length);
            list.AddRange(bytes);
            return list.ToArray();
        }

        static byte[] Wrap(int field, byte[] payload)
        {
            static byte[] Varint(ulong value)
            {
                var bytes = new List<byte>();
                while (value >= 0x80)
                {
                    bytes.Add((byte)(value | 0x80));
                    value >>= 7;
                }

                bytes.Add((byte)value);
                return bytes.ToArray();
            }

            var result = new List<byte>();
            result.AddRange(Varint(((ulong)field << 3) | 2));
            result.AddRange(Varint((ulong)payload.Length));
            result.AddRange(payload);
            return result.ToArray();
        }

        byte[] filterList = Utf8Field(1, @"C:\DriverStore\FileRepository\nv_dispsi.inf_amd64_x\NvCamera\Details.fx")
            .Concat(Utf8Field(1, @"C:\DriverStore\FileRepository\nv_dispsi.inf_amd64_x\NvCamera\NvVignette.fx"))
            .Concat(Utf8Field(2, "Details"))
            .Concat(Utf8Field(2, "Vignette"))
            .ToArray();
        byte[] inner = Wrap(AnselIpc.ResponseGetFilterList, filterList);
        byte[] outer = Wrap(AnselIpc.OuterResponseField, inner);

        AnselIpcMessage response = AnselIpc.Parse(outer);
        Equal(AnselIpcDirection.Response, response.Direction, "response direction");
        Equal(AnselIpc.ResponseGetFilterList, response.OneofField, "response field");
        Equal("GetFilterListResponse", response.OneofName, "response name");
        List<string> ids = AnselIpc.ReadStrings(response.Payload, 1);
        List<string> names = AnselIpc.ReadStrings(response.Payload, 2);
        Equal(2, ids.Count, "id count");
        Equal("Details.fx", Path.GetFileName(ids[0]), "first id");
        SeqEqual(new[] { "Details", "Vignette" }, names, "names");

        string summary = AnselIpc.Summarize(response);
        True(summary.Contains("response GetFilterListResponse", StringComparison.Ordinal), "summary names operation");
        True(summary.Contains("Details.fx", StringComparison.Ordinal), "summary lists ids");

        // A generic status response: setFilterAttributeResponse (oneof 18) / status kOk (1).
        byte[] statusInner = Wrap(AnselIpc.ResponseSetFilterAttribute, new byte[] { 0x08, 0x01 });
        AnselIpcMessage status = AnselIpc.Parse(Wrap(AnselIpc.OuterResponseField, statusInner));
        Equal(AnselIpc.ResponseSetFilterAttribute, status.OneofField, "status response field");
        Equal((ulong?)1, AnselIpc.ReadVarint(status.Payload, 1), "status kOk");
        Equal((ulong?)null, AnselIpc.ReadVarint(status.Payload, 9), "missing varint is null");

        // Unmapped oneof fields keep a null name instead of guessing.
        AnselIpcMessage unknown = AnselIpc.Parse(Wrap(AnselIpc.OuterResponseField, Wrap(99, Array.Empty<byte>())));
        Equal(99, unknown.OneofField, "unknown field number");
        True(unknown.OneofName is null, "unknown field has no name");
    }

    private static void TestBusMessageRoundTrip()
    {
        var message = new BusMessage
        {
            UniqueId = "8b7d4a1e-52f0-4e3a-9a2f-3f6f1c0d9e11",
            SourceSystem = "Ansel",
            SourceModule = "NvCameraControl",
            Domain = "domain-x",
            Joined = true,
            TargetSystem = "Ansel",
            TargetModule = "NvCamera",
            SourceSession = "1",
            SourceUsername = "DEVICE\\Ty",
            ReferenceUniqueId = "ref-42",
            SourcePid = 4242,
            TargetSession = "1",
            TargetUsername = "DEVICE\\Ty",
            Generic = new BusGeneric { Type = 7, Data = new byte[] { 0x08, 0x96, 0x01, 0x00, 0xFF } },
            Status = new BusStatus { Code = BusStatus.Completed },
            ProtocolVersion = 3,
            SourceIsElevated = false,
        };
        message.Peers.Add(new BusPeer
        {
            System = "Ansel",
            Module = "NvCamera",
            Session = "1",
            Username = "DEVICE\\Ty",
            Pid = 99,
            IsElevated = false,
        });
        message.Peers.Add(new BusPeer { System = "CrimsonNative", Module = "MessageBusRouter-IGO" });

        byte[] wire = message.Encode();
        BusMessage back = BusMessage.Decode(wire);

        Equal(message.UniqueId, back.UniqueId, "uniqueid");
        Equal(message.SourceSystem, back.SourceSystem, "source_system");
        Equal(message.SourceModule, back.SourceModule, "source_module");
        Equal(message.Domain, back.Domain, "domain");
        Equal(message.Joined, back.Joined, "joined");
        Equal(message.TargetSystem, back.TargetSystem, "target_system");
        Equal(message.TargetModule, back.TargetModule, "target_module");
        Equal(message.SourceSession, back.SourceSession, "source_session");
        Equal(message.SourceUsername, back.SourceUsername, "source_username");
        Equal(message.ReferenceUniqueId, back.ReferenceUniqueId, "reference_uniqueid");
        Equal(message.SourcePid, back.SourcePid, "source_pid");
        Equal(message.TargetSession, back.TargetSession, "target_session");
        Equal(message.TargetUsername, back.TargetUsername, "target_username");
        Equal(2, back.Peers.Count, "peer count");
        Equal("NvCamera", back.Peers[0].Module, "peer module");
        Equal(99u, back.Peers[0].Pid, "peer pid");
        Equal(false, back.Peers[0].IsElevated, "peer elevated");
        Equal("MessageBusRouter-IGO", back.Peers[1].Module, "peer 2 module");
        Equal((uint?)null, back.Peers[1].Pid, "peer 2 pid absent");
        Equal((uint?)7, back.Generic!.Type, "generic type");
        SeqEqual(new byte[] { 0x08, 0x96, 0x01, 0x00, 0xFF }, back.Generic.Data!, "generic data");
        Equal(BusStatus.Completed, back.Status!.Code, "status code");
        Equal((uint?)3, back.ProtocolVersion, "protocol_version");
        Equal(false, back.SourceIsElevated, "source_is_elevated");
        SeqEqual(wire, back.Encode(), "wire round-trip stability");
    }

    private static void TestBusMessageRequiredFields()
    {
        static BusMessage Valid() => new()
        {
            UniqueId = "id-1",
            SourceSystem = "Nvoc",
            SourceModule = "Probe",
        };

        True(Valid().Encode().Length > 0, "valid message encodes");

        var noId = Valid();
        noId.UniqueId = "";
        Throws<InvalidOperationException>(() => noId.Encode(), "missing uniqueid rejected");

        var noSystem = Valid();
        noSystem.SourceSystem = "";
        Throws<InvalidOperationException>(() => noSystem.Encode(), "missing source_system rejected");

        var noModule = Valid();
        noModule.SourceModule = "";
        Throws<InvalidOperationException>(() => noModule.Encode(), "missing source_module rejected");

        // Optional fields default to absent, not empty.
        BusMessage minimal = BusMessage.Decode(Valid().Encode());
        Equal("id-1", minimal.UniqueId, "minimal uniqueid");
        True(minimal.TargetSystem is null && minimal.TargetModule is null, "targets absent");
        True(minimal.Generic is null && minimal.Status is null, "submessages absent");
        True(minimal.Joined is null && minimal.SourcePid is null, "optionals absent");
        SeqEqual(new byte[] { 0x0A, 0x04, (byte)'i', (byte)'d', (byte)'-', (byte)'1' },
            new[] { minimal.Encode()[0], minimal.Encode()[1], minimal.Encode()[2], minimal.Encode()[3],
                    minimal.Encode()[4], minimal.Encode()[5] },
            "first field is uniqueid length-delimited");
    }

    private static void TestBusMessageUnknownFields()
    {
        // Hand-built wire: uniqueid/source fields plus unknown fields of wire types
        // 0 (99), 2 (100), 1 (101) and 5 (102) that the decoder must skip.
        var raw = new List<byte>();
        raw.AddRange(new byte[] { 0x0A, 0x02, (byte)'i', (byte)'d' });          // 1: "id"
        raw.AddRange(new byte[] { 0x12, 0x03, (byte)'s', (byte)'y', (byte)'s' }); // 2: "sys"
        raw.AddRange(new byte[] { 0x1A, 0x03, (byte)'m', (byte)'o', (byte)'d' }); // 3: "mod"
        raw.AddRange(new byte[] { 0x98, 0x06, 0x96, 0x01 });                    // 99: varint 150
        raw.AddRange(new byte[] { 0xA2, 0x06, 0x03, (byte)'a', (byte)'b', (byte)'c' }); // 100: bytes
        raw.AddRange(new byte[] { 0xA9, 0x06, 1, 2, 3, 4, 5, 6, 7, 8 });        // 101: fixed64
        raw.AddRange(new byte[] { 0xB5, 0x06, 9, 10, 11, 12 });                 // 102: fixed32
        raw.AddRange(new byte[] { 0x28, 0x01 });                                 // 5: joined = true
        raw.AddRange(new byte[] { 0xA2, 0x01, 0x05, 0x08, 0x05, 0x12, 0x01, 0x2A }); // 20: generic{type=5,data="*"}

        BusMessage decoded = BusMessage.Decode(raw.ToArray());
        Equal("id", decoded.UniqueId, "unknown-skip uniqueid");
        Equal("sys", decoded.SourceSystem, "unknown-skip source system");
        Equal("mod", decoded.SourceModule, "unknown-skip source module");
        Equal(true, decoded.Joined, "joined after unknown fields");
        Equal((uint?)5, decoded.Generic!.Type, "generic type after unknown fields");
        SeqEqual(new byte[] { 0x2A }, decoded.Generic.Data!, "generic data");

        // Unknown fields are dropped on re-encode; known fields survive.
        BusMessage again = BusMessage.Decode(decoded.Encode());
        Equal("id", again.UniqueId, "re-encoded uniqueid");
        Equal(true, again.Joined, "re-encoded joined");
        Equal(0, again.Peers.Count, "no phantom peers");
    }

    private static void TestBusMessageMalformed()
    {
        // Length-delimited field claims 5 bytes but only 2 remain.
        Throws<InvalidDataException>(() => BusMessage.Decode(new byte[] { 0x12, 0x05, (byte)'a', (byte)'b' }),
            "truncated string");
        // uniqueid (length-delimited) sent with wire type 0.
        Throws<InvalidDataException>(() => BusMessage.Decode(new byte[] { 0x08, 0x01 }), "wrong wire type");
        // Varint with continuation bit set and no terminator.
        Throws<InvalidDataException>(() => BusMessage.Decode(new byte[] { 0x28, 0x80 }), "truncated varint");
        // Invalid wire type 3 (start group) on an unknown field.
        Throws<InvalidDataException>(() => BusMessage.Decode(new byte[] { 0x0B }), "unsupported wire type");
        // Truncated nested submessage.
        Throws<InvalidDataException>(() => BusMessage.Decode(new byte[] { 0xA2, 0x01, 0x02, 0x08 }), "truncated submessage");
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{label}: expected {expected}, got {actual}");
    }

    private static void Near(double expected, double actual, double tolerance, string label)
    {
        if (Math.Abs(expected - actual) > tolerance)
            throw new InvalidOperationException($"{label}: expected {expected} +/- {tolerance}, got {actual}");
    }

    private static void Same(object expected, object? actual, string label)
    {
        if (!ReferenceEquals(expected, actual))
            throw new InvalidOperationException($"{label}: expected same instance");
    }

    private static void True(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException(label);
    }

    private static void Throws<TException>(Action action, string label) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"{label}: expected {typeof(TException).Name}");
    }

    private static void ThrowsContaining<TException>(Action action, string expectedFragment, string label)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            if (ex.Message.Contains(expectedFragment, StringComparison.Ordinal))
                return;
            throw new InvalidOperationException(
                $"{label}: {typeof(TException).Name} message '{ex.Message}' lacks '{expectedFragment}'");
        }

        throw new InvalidOperationException($"{label}: expected {typeof(TException).Name}");
    }

    private static void SeqEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string label)
    {
        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException(
                $"{label}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]");
        }
    }
}
