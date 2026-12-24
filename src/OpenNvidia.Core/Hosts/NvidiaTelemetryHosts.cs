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
        "gfe.geforce.com",
        "services.gfe.nvidia.com",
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
    /// Optional app/account/service domains; blocking these breaks NVIDIA App
    /// sign-in and update/CDN features, so they are unchecked by default.
    /// </summary>
    public static readonly IReadOnlyList<string> OptionalDomains = new[]
    {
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
        string newline = content.Contains("\r\n", StringComparison.Ordinal) || !content.Contains('\n')
            ? "\r\n"
            : "\n";
        string normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

        var lines = normalized.Split('\n').ToList();
        RemoveExistingBlock(lines);

        string body = string.Join("\n", lines).TrimEnd('\n');
        string block = BuildBlock(blockedDomains);
        if (block.Length == 0)
            return body.Length == 0
                ? string.Empty
                : body.Replace("\n", newline, StringComparison.Ordinal) + newline;

        string combined = (body.Length > 0 ? body + "\n\n" : string.Empty) + block + "\n";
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
