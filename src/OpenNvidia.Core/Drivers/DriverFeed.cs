using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace OpenNvidia.Core.Drivers;

/// <summary>Detected NVIDIA GPU, installed driver and PCI ID used for driver lookup.</summary>
public sealed record DriverDeviceInfo(
    string? GpuName,
    string? InstalledDriverVersion,
    string? DeviceKey,
    string? PciDeviceId,
    string? PciSubDeviceId);

/// <summary>Latest NVIDIA driver release returned by the public GFWSL driver endpoint.</summary>
public sealed record NvidiaDriverInfo(
    string Name,
    string Version,
    DateTimeOffset? Released,
    string? DownloadUrl,
    string? DetailsUrl,
    bool IsWhql,
    bool IsBeta,
    bool IsStudio);

/// <summary>Result of a driver lookup.</summary>
public sealed record DriverFeedResult(
    bool Success,
    DriverDeviceInfo? Device,
    NvidiaDriverInfo? Driver,
    bool UpdateAvailable,
    string? Error);

/// <summary>
/// Reads the installed NVIDIA GPU driver and queries the same public GFWSL
/// endpoint the official NVIDIA App uses for driver recommendations:
/// <c>gfwsl.geforce.com/.../GFEClientContent_NG.getDispDrvrByDevid/&lt;json&gt;</c>.
/// No account, telemetry or NVIDIA App process is involved; the installed
/// driver and PCI IDs are only used in the anonymous query to NVIDIA.
/// </summary>
public static class DriverFeed
{
    public const string EndpointBase =
        "https://gfwsl.geforce.com/nvidia_web_services/controller.gfeclientcontent.NG.php/" +
        "com.nvidia.services.GFEClientContent_NG.getDispDrvrByDevid/";

    /// <summary>Detects the first NVIDIA GPU and installed driver through nvidia-smi.</summary>
    public static DriverDeviceInfo DetectDevice()
    {
        try
        {
            var startInfo = new ProcessStartInfo("nvidia-smi")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("--query-gpu=name,driver_version,pci.device_id,pci.sub_device_id");
            startInfo.ArgumentList.Add("--format=csv,noheader");

            using Process? process = Process.Start(startInfo);
            if (process is null)
                return new DriverDeviceInfo(null, null, null, null, null);

            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(2500))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }

                return new DriverDeviceInfo(null, null, null, null, null);
            }

            if (process.ExitCode != 0)
                return new DriverDeviceInfo(null, null, null, null, null);

            string? line = output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim())
                .FirstOrDefault(item => item.Length > 0);
            if (line is null)
                return new DriverDeviceInfo(null, null, null, null, null);

            string[] parts = line.Split(',');
            string? name = Clean(parts, 0);
            string? driver = Clean(parts, 1);
            string? pciDevice = Clean(parts, 2);
            string? pciSubDevice = Clean(parts, 3);
            string? deviceKey = BuildDeviceKey(pciDevice, pciSubDevice);
            return new DriverDeviceInfo(name, driver, deviceKey, pciDevice, pciSubDevice);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return new DriverDeviceInfo(null, null, null, null, null);
        }
    }

    /// <summary>Builds the dIDa value (DEVID_VENID_SUBSYSID_SUBSYSVENID) from nvidia-smi PCI strings.</summary>
    public static string? BuildDeviceKey(string? pciDeviceId, string? pciSubDeviceId)
    {
        string? deviceVendor = SplitPciId(pciDeviceId, out string? device, out string? vendor);
        string? sub = SplitPciId(pciSubDeviceId, out string? subDevice, out string? subVendor);
        if (deviceVendor is null || sub is null || device is null || vendor is null
            || subDevice is null || subVendor is null)
            return null;
        return $"{device}_{vendor}_{subDevice}_{subVendor}";

        static string? SplitPciId(string? raw, out string? high, out string? low)
        {
            high = null;
            low = null;
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            string s = raw.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                s = s[2..];
            if (s.Length != 8 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
                return null;
            high = s[..4].ToUpperInvariant();
            low = s[4..].ToUpperInvariant();
            return s;
        }
    }

    /// <summary>
    /// Queries NVIDIA's public GFWSL endpoint for the latest Game Ready or
    /// Studio driver for the detected device.
    /// </summary>
    public static async Task<DriverFeedResult> CheckLatestAsync(
        DriverDeviceInfo device,
        bool studio = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(device.DeviceKey))
            return new DriverFeedResult(false, device, null, false,
                "no NVIDIA GPU detected via nvidia-smi (or its PCI id was unavailable)");

        try
        {
            (string osVersion, string osBuild) = OsVersionInfo();
            // Compact JSON matching the observed NvDriverUpdateCheck request shape.
            var fields = new (string Key, string Value)[]
            {
                ("osC", osVersion),
                ("osB", osBuild),
                ("is6", Environment.Is64BitOperatingSystem ? "1" : "0"),
                ("lg", "1033"),
                ("iLp", IsLaptop() ? "1" : "0"),
                ("prvMd", "0"),
                ("gcV", "3.18.0.94"),
                ("gIsB", "0"),
                ("dch", "1"),
                ("upCRD", studio ? "1" : "0"),
                ("isCRD", studio ? "1" : "0"),
            };
            string json = BuildQueryJson(device.DeviceKey, fields);
            string url = EndpointBase + json;

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "OpenNvidiaApp/0.3.0");
            using HttpResponseMessage response = await http.GetAsync(new Uri(url), cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new DriverFeedResult(false, device, null, false,
                    $"NVIDIA driver service returned {(int)response.StatusCode} {response.ReasonPhrase}".Trim());
            }

            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            NvidiaDriverInfo? driver = ParseResponse(body, studio);
            if (driver is null)
                return new DriverFeedResult(false, device, null, false,
                    "NVIDIA driver service returned an unexpected response");
            bool newer = IsNewer(device.InstalledDriverVersion, driver.Version);
            return new DriverFeedResult(true, device, driver, newer, null);
        }
        catch (TaskCanceledException)
        {
            return new DriverFeedResult(false, device, null, false, "the request timed out or was cancelled");
        }
        catch (HttpRequestException ex)
        {
            return new DriverFeedResult(false, device, null, false, ex.Message);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or UriFormatException)
        {
            return new DriverFeedResult(false, device, null, false, ex.Message);
        }
    }

    /// <summary>Parses the DriverAttributes block from a getDispDrvrByDevid response.</summary>
    public static NvidiaDriverInfo? ParseResponse(string json, bool studio = false)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object
            || !doc.RootElement.TryGetProperty("DriverAttributes", out JsonElement attributes)
            || attributes.ValueKind != JsonValueKind.Object)
            return null;
        string? name = GetText(attributes, "NameLocalized") ?? GetText(attributes, "Name") ?? GetText(attributes, "ShortDescription");
        string? version = GetText(attributes, "Version");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(version))
            return null;
        DateTimeOffset? released = ParseReleaseDate(GetText(attributes, "ReleaseDateTime"));
        string? download = GetText(attributes, "DownloadURL") ?? GetText(attributes, "DownloadURLAdmin");
        string? details = GetText(attributes, "DetailsURL");
        bool whql = GetText(attributes, "IsWHQL") == "1";
        bool beta = GetText(attributes, "IsBeta") == "1";
        return new NvidiaDriverInfo(name.Trim(), version.Trim(), released, download, details, whql, beta, studio);
    }

    /// <summary>True when releaseVersion is newer than installedVersion (numeric dot parts).</summary>
    public static bool IsNewer(string? installedVersion, string? releaseVersion)
    {
        if (string.IsNullOrWhiteSpace(releaseVersion))
            return false;
        if (string.IsNullOrWhiteSpace(installedVersion))
            return true;
        int[] installed = ParseVersionParts(installedVersion);
        int[] release = ParseVersionParts(releaseVersion);
        int count = Math.Max(installed.Length, release.Length);
        for (int i = 0; i < count; i++)
        {
            int a = i < installed.Length ? installed[i] : 0;
            int b = i < release.Length ? release[i] : 0;
            if (b != a)
                return b > a;
        }
        return false;
    }

    private static string BuildQueryJson(string deviceKey, (string Key, string Value)[] fields)
    {
        var builder = new StringBuilder();
        builder.Append("{\"dIDa\":[\"").Append(Escape(deviceKey)).Append("\"]");
        foreach ((string key, string value) in fields)
            builder.Append(",\"").Append(key).Append("\":\"").Append(Escape(value)).Append('"');
        builder.Append('}');
        return builder.ToString();
    }

    private static string Escape(string value)
        => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static (string Version, string Build) OsVersionInfo()
    {
        Version version = Environment.OSVersion.Version;
        string osVersion = $"{version.Major}.{version.Minor}";
        string build = version.Build.ToString(CultureInfo.InvariantCulture);
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key?.GetValue("CurrentBuildNumber") is string currentBuild
                && int.TryParse(currentBuild, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
                build = parsed.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }

        if (string.IsNullOrWhiteSpace(build))
            build = "26100";
        return (osVersion, build);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    private static bool IsLaptop()
    {
        try
        {
            if (GetSystemPowerStatus(out SystemPowerStatus status))
                return status.BatteryFlag is not 128 and not 255;
        }
        catch
        {
        }

        return false;
    }

    private static string? Clean(string[] parts, int index)
        => index < parts.Length && parts[index].Trim() is { Length: > 0 } value ? value : null;

    private static string? GetText(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "1",
            JsonValueKind.False => "0",
            _ => null,
        };
    }

    private static DateTimeOffset? ParseReleaseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        string value = raw.Trim();
        // "+0000" -> "+00:00" for DateTimeOffset parsing.
        value = Regex.Replace(value, @"([+-]\d{2})(\d{2})$", "$1:$2");
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed)
            ? parsed
            : null;
    }

    private static int[] ParseVersionParts(string version)
    {
        var parts = new List<int>();
        foreach (string part in version.Trim().TrimStart('v', 'V').Split('.'))
        {
            if (int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                parts.Add(n);
            else
                break;
        }

        return parts.Count == 0 ? new[] { 0 } : parts.ToArray();
    }
}
