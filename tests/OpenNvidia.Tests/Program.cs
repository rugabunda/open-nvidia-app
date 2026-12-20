using OpenNvidia.Core.Hdr;
using OpenNvidia.Core.Programs;
using OpenNvidia.Core.Safety;
using OpenNvidia.Core.Settings;

namespace OpenNvidia.Tests;

internal static class Program
{
    private static int _passed;
    private static readonly List<string> Failures = new();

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
}
