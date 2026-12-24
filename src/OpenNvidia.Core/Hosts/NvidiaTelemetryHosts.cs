using System.IO;
using System.Text;

namespace OpenNvidia.Core.Hosts;

/// <summary>
/// Manages the Windows hosts file entries that redirect NVIDIA telemetry
/// domains to 0.0.0.0. Only the lines between the managed markers are edited;
/// all other hosts content is preserved.
/// </summary>
public static class NvidiaTelemetryHosts
{
    public const string BeginMarker = "# >>> Open NVIDIA App - NVIDIA telemetry block >>>";
    public const string EndMarker = "# <<< Open NVIDIA App - NVIDIA telemetry block <<<";

    /// <summary>Core NVIDIA telemetry/analytics domains offered as toggles.</summary>
    public static readonly IReadOnlyList<string> CoreDomains = new[]
    {
        "telemetry.nvidia.com",
        "telemetry.gfe.nvidia.com",
        "telemetry-dce.gfe.nvidia.com",
        "telemetry-dc1.gfe.nvidia.com",
        "events.gfe.nvidia.com",
        "events-dc1.gfe.nvidia.com",
        "gfe.nvidia.com",
        "gfswl.geforce.com",
        "gfwsl.geforce.com",
        "img.nvidiagrid.net",
        "nvidia.com.edgesuite.net",
        "nvidia.telemetry.internet.microsoft.com",
        "hqemgate07.nvidia.com",
        "hqemgate08.nvidia.com",
        "hqemgate09.nvidia.com",
        "hqemgate10.nvidia.com",
        "nvidiahk.nvidia.com",
        "events.telemetry.data.nvidia.com",
        "metrics.nvidia.com",
        "data.nvidia.com",
        "configuration.nvidia.com",
        "smetrics.nvidia.com",
        "prod.otel.kaizen.nvidia.com",
        "events.telemetry.data-uat.nvidia.com",
        "ls.dtrace.nvidia.com",
    };

    /// <summary>
    /// GeForce Experience / NVIDIA App required domains; blocking these breaks
    /// sign-in, services, and update/CDN features, so they are unchecked by
    /// default.
    /// </summary>
    public static readonly IReadOnlyList<string> OptionalDomains = new[]
    {
        "gfe.geforce.com",
        "services.gfe.nvidia.com",
        "activation.gfe.nvidia.com",
        "activation-dc1.gfe.nvidia.com",
        "accounts.nvgs.nvidia.com",
        "login.nvgs.nvidia.com",
        "accounts.nvgs.nvidia.cn",
        "login.nvgs.nvidia.cn",
        "services-cdn.gfe.nvidia.com",
        "ops-gx.nvidia.com",
        "nvidia.com.global.ogslb.com",
    };

    /// <summary>All domains managed by the hosts block, in display/output order.</summary>
    public static readonly IReadOnlyList<string> Domains = CoreDomains.Concat(OptionalDomains).ToArray();

    public static string HostsPath => Path.Combine(
        Environment.SystemDirectory, "drivers", "etc", "hosts");

    /// <summary>Domains used by NVIDIA's driver-update lookup (GFWSL/GFE).</summary>
    public static readonly IReadOnlyList<string> DriverLookupDomains = new[]
    {
        "gfe.nvidia.com",
        "gfswl.geforce.com",
        "gfwsl.geforce.com",
    };

    private static readonly Dictionary<string, string> DomainInfo = new(StringComparer.OrdinalIgnoreCase)
    {
        ["telemetry.nvidia.com"] = "Primary NVIDIA telemetry ingestion host used by GeForce Experience, NVIDIA App, and driver components.",
        ["telemetry.gfe.nvidia.com"] = "GeForce Experience usage and telemetry reporting endpoint.",
        ["telemetry-dce.gfe.nvidia.com"] = "GeForce Experience telemetry data-center endpoint (DCE).",
        ["telemetry-dc1.gfe.nvidia.com"] = "GeForce Experience telemetry data-center endpoint (DC1).",
        ["events.gfe.nvidia.com"] = "GeForce Experience event and usage tracking endpoint.",
        ["events-dc1.gfe.nvidia.com"] = "GeForce Experience event tracking data-center endpoint.",
        ["gfe.nvidia.com"] = "GeForce Experience service host also used for automatic driver update checks; kept unchecked while automatic driver checks are enabled.",
        ["gfe.geforce.com"] = "GeForce Experience web/service host on the GeForce.com domain.",
        ["services.gfe.nvidia.com"] = "GeForce Experience service endpoints for content, updates, and account-related requests.",
        ["gfswl.geforce.com"] = "Driver lookup host variant for GeForce driver checks; kept unchecked while automatic driver checks are enabled.",
        ["gfwsl.geforce.com"] = "NVIDIA GFWSL driver lookup service used for automatic driver update checks; kept unchecked while automatic driver checks are enabled.",
        ["img.nvidiagrid.net"] = "Image and asset CDN host for GeForce NOW / NVIDIA grid services.",
        ["nvidia.com.edgesuite.net"] = "Akamai CNAME/CDN host used for nvidia.com content delivery.",
        ["nvidia.telemetry.internet.microsoft.com"] = "Microsoft-hosted NVIDIA telemetry endpoint.",
        ["hqemgate07.nvidia.com"] = "NVIDIA telemetry gateway host (hqemgate07).",
        ["hqemgate08.nvidia.com"] = "NVIDIA telemetry gateway host (hqemgate08).",
        ["hqemgate09.nvidia.com"] = "NVIDIA telemetry gateway host (hqemgate09).",
        ["hqemgate10.nvidia.com"] = "NVIDIA telemetry gateway host (hqemgate10).",
        ["nvidiahk.nvidia.com"] = "NVIDIA Hong Kong telemetry/analytics endpoint.",
        ["events.telemetry.data.nvidia.com"] = "Consolidated production telemetry event ingestion endpoint used by newer NVIDIA tools and services.",
        ["metrics.nvidia.com"] = "NVIDIA metrics collection endpoint for analytics and usage reporting.",
        ["data.nvidia.com"] = "NVIDIA data collection and analytics endpoint.",
        ["configuration.nvidia.com"] = "Configuration and experimentation data endpoint used to deliver feature settings to NVIDIA clients.",
        ["smetrics.nvidia.com"] = "Server-side metrics/analytics tracking endpoint.",
        ["prod.otel.kaizen.nvidia.com"] = "Production OpenTelemetry (OTel) telemetry ingestion endpoint used by NVIDIA services.",
        ["events.telemetry.data-uat.nvidia.com"] = "UAT telemetry event endpoint that may still be reachable from some builds.",
        ["ls.dtrace.nvidia.com"] = "dtrace/logging telemetry host observed in NVIDIA-related blocklists.",
        ["activation.gfe.nvidia.com"] = "GeForce Experience / NVIDIA App activation endpoint; blocking can prevent the app from activating properly.",
        ["activation-dc1.gfe.nvidia.com"] = "Alternate activation data-center endpoint required by GeForce Experience / NVIDIA App.",
        ["accounts.nvgs.nvidia.com"] = "NVIDIA account sign-in and profile service required by NVIDIA App and GeForce Experience; blocking breaks login.",
        ["login.nvgs.nvidia.com"] = "NVIDIA account login endpoint required by NVIDIA App and GeForce Experience; blocking breaks sign-in.",
        ["accounts.nvgs.nvidia.cn"] = "China-region NVIDIA account service required for NVIDIA App / GeForce Experience sign-in there.",
        ["login.nvgs.nvidia.cn"] = "China-region NVIDIA account login endpoint; blocking breaks sign-in there.",
        ["services-cdn.gfe.nvidia.com"] = "CDN for GeForce Experience / NVIDIA App service assets and updates; blocking can break app content and updates.",
        ["ops-gx.nvidia.com"] = "Operations/feature service endpoint used by GeForce Experience and NVIDIA App; blocking may disrupt app services.",
        ["nvidia.com.global.ogslb.com"] = "Global load-balancer hostname used by NVIDIA online services; blocking may affect app connectivity.",
    };

    /// <summary>Human-readable role/impact description for one managed domain.</summary>
    public static string GetDomainInfo(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
            return string.Empty;
        string key = domain.Trim();
        return DomainInfo.TryGetValue(key, out string? info)
            ? info
            : $"NVIDIA host {key}.";
    }

    /// <summary>True when the domain is in the managed NVIDIA telemetry list.</summary>
    public static bool IsKnownDomain(string? domain)
        => !string.IsNullOrWhiteSpace(domain)
           && Domains.Any(d => string.Equals(d, domain.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the domain is used for NVIDIA driver-update lookups.</summary>
    public static bool IsDriverLookupDomain(string? domain)
        => !string.IsNullOrWhiteSpace(domain)
           && DriverLookupDomains.Any(d => string.Equals(d, domain.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns the blocked domains found inside the managed hosts block, in list order.</summary>
    public static IReadOnlyList<string> ParseBlockedDomains(string? hostsContent)
    {
        if (string.IsNullOrEmpty(hostsContent))
            return Array.Empty<string>();

        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool inBlock = false;
        foreach (string raw in SplitLines(hostsContent))
        {
            string line = raw.Trim();
            if (line.Equals(BeginMarker, StringComparison.Ordinal))
            {
                inBlock = true;
                continue;
            }
            if (line.Equals(EndMarker, StringComparison.Ordinal))
            {
                inBlock = false;
                continue;
            }
            if (!inBlock)
                continue;

            string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && (parts[0] == "0.0.0.0" || parts[0] == "127.0.0.1")
                && IsKnownDomain(parts[1]))
            {
                found.Add(parts[1]);
            }
        }

        return Domains.Where(found.Contains).ToArray();
    }

    /// <summary>Builds the managed block text (LF line endings, no trailing newline).</summary>
    public static string BuildBlock(IEnumerable<string> blockedDomains)
    {
        var selected = new HashSet<string>(
            (blockedDomains ?? Array.Empty<string>())
                .Where(IsKnownDomain)
                .Select(d => d.Trim()),
            StringComparer.OrdinalIgnoreCase);
        string[] domains = Domains.Where(selected.Contains).ToArray();
        if (domains.Length == 0)
            return string.Empty;

        var builder = new StringBuilder();
        builder.Append(BeginMarker).Append('\n');
        foreach (string domain in domains)
            builder.Append("0.0.0.0 ").Append(domain).Append('\n');
        builder.Append(EndMarker);
        return builder.ToString();
    }

    /// <summary>
    /// Returns hosts file content with the managed block replaced by entries for
    /// <paramref name="blockedDomains"/>, preserving all other lines and the
    /// file's line-ending style.
    /// </summary>
    public static string Apply(string? hostsContent, IEnumerable<string> blockedDomains)
    {
        string content = hostsContent ?? string.Empty;
        bool hadTrailingNewline = content.EndsWith('\n') || content.EndsWith('\r');
        string newline = content.Contains("\r\n", StringComparison.Ordinal) || !content.Contains('\n')
            ? "\r\n"
            : "\n";
        string normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

        var lines = normalized.Split('\n').ToList();
        RemoveExistingBlock(lines);

        string body = string.Join("\n", lines).TrimEnd('\n');
        string block = BuildBlock(blockedDomains);
        if (block.Length == 0)
        {
            string restored = body.Replace("\n", newline, StringComparison.Ordinal);
            if (hadTrailingNewline && restored.Length > 0)
                restored += newline;
            return restored;
        }

        string combined = (body.Length > 0 ? body + "\n\n" : string.Empty) + block;
        if (hadTrailingNewline)
            combined += "\n";
        return combined.Replace("\n", newline, StringComparison.Ordinal);
    }

    /// <summary>Reads the currently blocked domains from the system hosts file.</summary>
    public static IReadOnlyList<string> ReadBlockedDomains()
    {
        try
        {
            if (!File.Exists(HostsPath))
                return Array.Empty<string>();
            return ParseBlockedDomains(File.ReadAllText(HostsPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>Rewrites the managed hosts block; requires administrator rights.</summary>
    public static void Save(IEnumerable<string> blockedDomains)
    {
        string content = File.Exists(HostsPath) ? File.ReadAllText(HostsPath) : string.Empty;
        string updated = Apply(content, blockedDomains);
        if (string.Equals(updated, content, StringComparison.Ordinal))
            return;
        File.WriteAllText(HostsPath, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static IEnumerable<string> SplitLines(string content)
        => content.Replace("\r\n", "\n", StringComparison.Ordinal)
                  .Replace('\r', '\n')
                  .Split('\n');

    private static void RemoveExistingBlock(List<string> lines)
    {
        int start = lines.FindIndex(l => string.Equals(l.Trim(), BeginMarker, StringComparison.Ordinal));
        if (start < 0)
            return;

        int end = lines.FindIndex(start + 1,
            l => string.Equals(l.Trim(), EndMarker, StringComparison.Ordinal));
        if (end >= 0)
        {
            lines.RemoveRange(start, end - start + 1);
            return;
        }

        // Unterminated managed block: remove the marker and any following managed lines.
        int stop = start + 1;
        while (stop < lines.Count)
        {
            string trimmed = lines[stop].Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                stop++;
                continue;
            }
            string[] parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && (parts[0] == "0.0.0.0" || parts[0] == "127.0.0.1")
                && IsKnownDomain(parts[1]))
            {
                stop++;
                continue;
            }
            break;
        }
        lines.RemoveRange(start, stop - start);
    }
}
