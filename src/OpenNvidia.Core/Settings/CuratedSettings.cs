namespace OpenNvidia.Core.Settings;

/// <summary>
/// The curated "default" settings view, modelled on the NVIDIA App's per-app
/// Driver Settings list. Entries are matched by the name the *driver* reports
/// (<c>NvAPI_DRS_GetSettingNameFromId</c>) at runtime, so nothing about NVIDIA's
/// own UI data is vendored. Drivers that rename or drop a setting simply omit
/// the row.
/// </summary>
public static class CuratedSettings
{
    public sealed record Entry(string DriverName, int Order, bool Legacy);

    private static readonly Entry[] Items =
    {
        new("DLSS Model Preset Profile", 0, false),
        new("Override DLSS-FG preset", 1, false),
        new("Override DLSS-SR presets", 2, false),
        new("Maximum pre-rendered frames", 3, false),
        new("CUDA Sysmem Fallback Policy", 4, false),
        new("Frame Rate Limiter", 5, false),
        new("G-SYNC Compatibility", 6, false),
        new("OpenGL GDI compatibility", 7, false),
        new("Power management mode", 8, false),
        new("Resizable Bar", 9, false),
        new("Enable DeepDVC Feature", 10, false),
        new("Enable TrueHDR Feature", 11, false),
        new("Vertical Sync", 12, false),
        new("Vulkan/OpenGL present method", 13, false),
        new("Toggle to Enable/Disable Game Filters", 14, false),
        new("Anisotropic filtering mode", 20, true),
        new("Enable FXAA", 21, true),
        new("Antialiasing - Transparency Supersampling", 22, true),
        new("Background Application Max Frame Rate", 23, true),
        new("Enable sample interleaving (MFAA)", 24, true),
        new("Texture filtering - Anisotropic sample optimization", 25, true),
        new("Texture filtering - Negative LOD bias", 26, true),
        new("Texture filtering - Quality", 27, true),
        new("Texture filtering - Trilinear optimization", 28, true),
    };

    public static IReadOnlyList<Entry> All => Items;

    public static Entry? Find(DriverSettingRow row)
        => Items.FirstOrDefault(entry =>
            string.Equals(entry.DriverName, row.Name.Trim(), StringComparison.OrdinalIgnoreCase));

    public static bool IsCurated(DriverSettingRow row) => Find(row) is not null;

    public static bool IsLegacy(DriverSettingRow row) => Find(row) is { Legacy: true };

    /// <summary>
    /// Keeps only curated rows, in curated order. Drivers sometimes expose a
    /// name twice; the first row wins so the count stays predictable.
    /// </summary>
    public static IReadOnlyList<DriverSettingRow> OrderAndFilter(IEnumerable<DriverSettingRow> rows)
    {
        var list = rows.ToList();
        var taken = new HashSet<int>();
        var result = new List<DriverSettingRow>(Items.Length);

        foreach (var entry in Items)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (taken.Contains(i))
                    continue;

                if (!string.Equals(list[i].Name.Trim(), entry.DriverName, StringComparison.OrdinalIgnoreCase))
                    continue;

                taken.Add(i);
                result.Add(list[i]);
                break;
            }
        }

        return result;
    }
}
