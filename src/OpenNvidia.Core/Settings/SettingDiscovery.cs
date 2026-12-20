using OpenNvidia.Core.Nvapi;

namespace OpenNvidia.Core.Settings;

public sealed record DiscoveredSetting(uint Id, string Name)
{
    public string HexId => $"0x{Id:X8}";
}

/// <summary>
/// Runtime setting-ID discovery (Revised Technical Report, Phase 1):
/// enumerate every exposed DRS setting by name instead of trusting only
/// hardcoded IDs across driver updates.
/// </summary>
public static class SettingDiscovery
{
    public static readonly string[] DefaultTerms =
    {
        "TrueHDR",
        "RTX HDR",
        "Vibrance",
        "NIS",
        "Ansel",
        "Overlay",
        "Freestyle",
        "Game Filters",
    };

    public static IReadOnlyList<DiscoveredSetting> Discover(IEnumerable<string>? terms = null)
    {
        var all = NvapiDrs.EnumAvailableSettingNames()
            .Select(item => new DiscoveredSetting(item.Id, item.Name));
        return Match(all, terms ?? DefaultTerms);
    }

    public static IReadOnlyList<DiscoveredSetting> Match(
        IEnumerable<DiscoveredSetting> settings,
        IEnumerable<string> terms)
    {
        var wanted = terms
            .Where(term => !string.IsNullOrWhiteSpace(term))
            .Select(term => term.Trim())
            .ToArray();

        if (wanted.Length == 0)
            return Array.Empty<DiscoveredSetting>();

        return settings
            .Where(setting => wanted.Any(term =>
                setting.Name.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(setting => setting.Id)
            .Select(group => group.First())
            .OrderBy(setting => setting.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
