using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace OpenNvidia.Core.Updates;

/// <summary>One public GitHub release's fields relevant to update checks.</summary>
public sealed record ReleaseInfo(string Tag, string Version, string Url, string? Name, string? Body);

/// <summary>Result of checking the repository's latest GitHub release.</summary>
public sealed record UpdateCheckResult(bool Success, bool UpdateAvailable, ReleaseInfo? Release, string? Error);

/// <summary>
/// Anonymous public-release update check against the GitHub Releases API.
/// No account, token, identifiers or telemetry are sent; only a standard
/// HTTPS request with a generic app User-Agent.
/// </summary>
public static class UpdateChecker
{
    public const string Repository = "rugabunda/open-nvidia-app";
    public static string LatestReleaseApiUrl => $"https://api.github.com/repos/{Repository}/releases/latest";

    /// <summary>
    /// Fetches the latest published release and compares its tag with
    /// <paramref name="currentVersion"/> (only major.minor.patch are compared,
    /// so local 0.3.0.N builds match the public v0.3.0 release).
    /// </summary>
    public static async Task<UpdateCheckResult> CheckLatestAsync(
        string currentVersion,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            string userVersion = MajorMinorPatch(currentVersion);
            http.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent", $"OpenNvidiaApp/{userVersion}");
            http.DefaultRequestHeaders.TryAddWithoutValidation(
                "Accept", "application/vnd.github+json");

            using HttpResponseMessage response = await http.GetAsync(LatestReleaseApiUrl, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                string? reason = response.ReasonPhrase;
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    return new UpdateCheckResult(false, false, null, "no published release was found yet");
                if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                    return new UpdateCheckResult(false, false, null, $"GitHub API rate limit or access error ({(int)response.StatusCode} {reason})");
                return new UpdateCheckResult(false, false, null, $"GitHub returned {(int)response.StatusCode} {reason}".Trim());
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            ReleaseInfo? release = ParseLatestRelease(json);
            if (release is null)
                return new UpdateCheckResult(false, false, null, "GitHub returned an unexpected release payload");
            bool newer = IsNewer(currentVersion, release.Version);
            return new UpdateCheckResult(true, newer, release, null);
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult(false, false, null, "the request timed out or was cancelled");
        }
        catch (HttpRequestException ex)
        {
            return new UpdateCheckResult(false, false, null, ex.Message);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return new UpdateCheckResult(false, false, null, ex.Message);
        }
    }

    /// <summary>Parses tag_name, html_url and name from a GitHub release JSON object.</summary>
    public static ReleaseInfo? ParseLatestRelease(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            return null;
        string? tag = GetString(doc.RootElement, "tag_name");
        string? url = GetString(doc.RootElement, "html_url");
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(url))
            return null;
        string version = tag.Trim().TrimStart('v', 'V');
        if (version.Length == 0)
            return null;
        return new ReleaseInfo(tag.Trim(), version, url.Trim(), GetString(doc.RootElement, "name"), GetString(doc.RootElement, "body"));
    }

    /// <summary>
    /// True when <paramref name="releaseVersion"/> is newer than
    /// <paramref name="currentVersion"/>, comparing only major.minor.patch.
    /// </summary>
    public static bool IsNewer(string currentVersion, string releaseVersion)
        => CompareMajorMinorPatch(releaseVersion, currentVersion) > 0;

    /// <summary>Formats the comparable public version (major.minor.patch), e.g. 0.3.0.</summary>
    public static string MajorMinorPatch(string? version)
    {
        (int major, int minor, int patch) = ParseMajorMinorPatch(version);
        return $"{major}.{minor}.{patch}";
    }

    private static int CompareMajorMinorPatch(string left, string right)
    {
        (int lmaj, int lmin, int lpatch) = ParseMajorMinorPatch(left);
        (int rmaj, int rmin, int rpatch) = ParseMajorMinorPatch(right);
        int cmp = lmaj.CompareTo(rmaj);
        if (cmp != 0)
            return cmp;
        cmp = lmin.CompareTo(rmin);
        return cmp != 0 ? cmp : lpatch.CompareTo(rpatch);
    }

    private static (int Major, int Minor, int Patch) ParseMajorMinorPatch(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return (0, 0, 0);
        string s = version.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '+', '-', ' ' });
        if (cut >= 0)
            s = s[..cut];
        string[] parts = s.Split('.');
        int major = ReadPart(parts, 0);
        int minor = ReadPart(parts, 1);
        int patch = ReadPart(parts, 2);
        return (major, minor, patch);
    }

    private static int ReadPart(string[] parts, int index)
    {
        if (index >= parts.Length)
            return 0;
        return int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value
            : 0;
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
