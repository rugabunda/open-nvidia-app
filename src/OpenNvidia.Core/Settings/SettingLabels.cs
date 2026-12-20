namespace OpenNvidia.Core.Settings;

/// <summary>
/// Friendly names and known value lists for well-known settings, keyed by the
/// name the driver reports. The driver only enumerates a sparse subset of
/// accepted values (sometimes with duplicates), so the editor merges this
/// table with the driver's list — the same mechanism NVIDIA Profile Inspector
/// uses with its metadata. Values were verified against NVIDIA's own enum
/// header (references/nvidiaProfileInspector/.../NvApiDriverSettings.cs),
/// its CustomSettingNames.xml metadata, and the NVIDIA App UI; unlabeled
/// values fall back to hex, boolean Off/On, or the P0 catalog label.
/// </summary>
public static class SettingLabels
{
    public sealed record KnownValue(uint Raw, string Label);

    private static readonly Dictionary<string, KnownValue[]> Known = CreateKnown();

    private static Dictionary<string, KnownValue[]> CreateKnown()
    {
        var map = new Dictionary<string, KnownValue[]>(StringComparer.OrdinalIgnoreCase)
        {
        ["Maximum pre-rendered frames"] = new[]
        {
            new KnownValue(0x00000000, "Use the 3D application setting"),
            new KnownValue(0x00000001, "1"),
            new KnownValue(0x00000002, "2"),
            new KnownValue(0x00000003, "3"),
            new KnownValue(0x00000004, "4"),
            new KnownValue(0x00000005, "5"),
            new KnownValue(0x00000006, "6"),
            new KnownValue(0x00000007, "7"),
            new KnownValue(0x00000008, "8"),
        },
        ["Vertical Sync"] = new[]
        {
            new KnownValue(0x60925292, "Use the 3D application setting"),
            new KnownValue(0x08416747, "Force off"),
            new KnownValue(0x47814940, "Force on"),
            new KnownValue(0x18888888, "Fast Sync"),
            new KnownValue(0x32610244, "1/2 Refresh Rate"),
            new KnownValue(0x71271021, "1/3 Refresh Rate"),
            new KnownValue(0x13245256, "1/4 Refresh Rate"),
        },
        ["Power management mode"] = new[]
        {
            new KnownValue(0x00000000, "Adaptive"),
            new KnownValue(0x00000001, "Prefer maximum performance"),
            new KnownValue(0x00000005, "Optimal performance"),
        },
        ["CUDA Sysmem Fallback Policy"] = new[]
        {
            new KnownValue(0x00000000, "Default"),
            new KnownValue(0x00000001, "Prefer no sysmem fallback"),
            new KnownValue(0x00000002, "Prefer sysmem fallback"),
        },
        ["Resizable Bar"] = new[]
        {
            new KnownValue(0x00000000, "Disabled"),
            new KnownValue(0x00000001, "Auto"),
            new KnownValue(0x00000002, "Enabled"),
        },
        ["Vulkan/OpenGL present method"] = new[]
        {
            new KnownValue(0x00000000, "Prefer native"),
            new KnownValue(0x00000001, "Prefer layered on DXGI Swapchain"),
            new KnownValue(0x00000002, "Auto"),
        },
        ["Texture filtering - Quality"] = new[]
        {
            new KnownValue(0x00000000, "Quality"),
            new KnownValue(0x0000000A, "Performance"),
            new KnownValue(0x00000014, "High performance"),
            new KnownValue(0xFFFFFFF6, "High quality"),
        },
        ["Texture filtering - Negative LOD bias"] = new[]
        {
            new KnownValue(0x00000000, "Allow"),
            new KnownValue(0x00000001, "Clamp"),
        },
        ["Texture filtering - Trilinear optimization"] = new[]
        {
            new KnownValue(0x00000000, "On"),
            new KnownValue(0x00000001, "Off"),
        },
        ["Texture filtering - Anisotropic sample optimization"] = new[]
        {
            new KnownValue(0x00000000, "Off"),
            new KnownValue(0x00000001, "On"),
        },
        ["Anisotropic filtering mode"] = new[]
        {
            new KnownValue(0x00000000, "Application-controlled"),
            new KnownValue(0x00000001, "User-defined / Off"),
        },
        ["Antialiasing - Transparency Supersampling"] = new[]
        {
            new KnownValue(0x00000000, "Off / Multisampling"),
            new KnownValue(0x00000023, "Supersampling"),
            new KnownValue(0x00000014, "2x Supersampling"),
            new KnownValue(0x00000024, "4x Supersampling"),
            new KnownValue(0x00000034, "8x Supersampling"),
            new KnownValue(0x00000018, "2x Sparse Grid Supersampling"),
            new KnownValue(0x00000028, "4x Sparse Grid Supersampling"),
            new KnownValue(0x00000038, "8x Sparse Grid Supersampling"),
        },
        ["OpenGL GDI compatibility"] = new[]
        {
            new KnownValue(0x00000000, "Prefer disabled"),
            new KnownValue(0x00000001, "Prefer enabled"),
            new KnownValue(0x00000002, "Auto"),
        },
        ["G-SYNC Compatibility"] = new[]
        {
            new KnownValue(0x00000000, "Disabled"),
            new KnownValue(0x00000001, "G-SYNC Compatible"),
        },
        ["Preferred refresh rate"] = new[]
        {
            new KnownValue(0x00000000, "Use the 3D application setting"),
            new KnownValue(0x00000001, "Highest available"),
        },
        ["Threaded optimization"] = new[]
        {
            new KnownValue(0x00000000, "Auto"),
            new KnownValue(0x00000001, "On"),
            new KnownValue(0x00000002, "Off"),
        },
        ["Frame Rate Limiter"] = new[]
        {
            new KnownValue(0x00000000, "Off"),
        },
        };

        map["Override DLSS-SR presets"] = Presets(15, (0x00FFFFFF, "Recommended"));
        map["Override DLSS-RR presets"] = Presets(15, (0x00FFFFFF, "Recommended"));
        map["Override DLSS-FG preset"] = Presets(26, (0x00FFFFFE, "Recommended"), (0x00FFFFFF, "Latest"));
        map["DLSS Model Preset Profile"] = new[]
        {
            new KnownValue(0x00000000, "Use 3D application setting"),
            new KnownValue(0x00000001, "Recommended"),
            new KnownValue(0x00000002, "Custom"),
        };

        return map;
    }

    private static KnownValue[] Presets(int letterCount, params (uint Raw, string Label)[] special)
    {
        var list = new List<KnownValue> { new(0x00000000, "Use 3D application setting") };
        for (var i = 1; i <= letterCount; i++)
            list.Add(new KnownValue((uint)i, $"Preset {(char)('A' + i - 1)}"));

        foreach (var (raw, label) in special)
            list.Add(new KnownValue(raw, label));

        return list.ToArray();
    }

    private static readonly HashSet<string> NumericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Frame Rate Limiter",
        "Background Application Max Frame Rate",
    };

    /// <summary>Numeric settings keep a text field even when values are known.</summary>
    public static bool IsNumeric(DriverSettingRow row)
        => NumericNames.Contains(row.Name.Trim());

    public static IReadOnlyList<KnownValue> KnownValuesFor(DriverSettingRow row)
        => Known.TryGetValue(row.Name.Trim(), out var values) ? values : Array.Empty<KnownValue>();

    public static string? LabelFor(DriverSettingRow row, uint raw)
    {
        foreach (var known in KnownValuesFor(row))
        {
            if (known.Raw == raw)
                return known.Label;
        }

        return null;
    }

    /// <summary>
    /// Merged, deduplicated option list: known values first (in table order),
    /// then any further driver-accepted values. This is what repairs drivers
    /// that enumerate only a sparse subset (e.g. Maximum pre-rendered frames
    /// reporting just [0, 0xFF, 0]).
    /// </summary>
    public static IReadOnlyList<uint> OptionRaws(DriverSettingRow row)
    {
        var seen = new HashSet<uint>();
        var raws = new List<uint>();

        foreach (var known in KnownValuesFor(row))
        {
            if (seen.Add(known.Raw))
                raws.Add(known.Raw);
        }

        if (row.AllowedValues is not null)
        {
            foreach (var value in row.AllowedValues)
            {
                if (seen.Add(value))
                    raws.Add(value);
            }
        }

        return raws;
    }

    /// <summary>Display text for one raw value: known label, catalog label, boolean, else hex.</summary>
    public static string Format(DriverSettingRow row, uint raw)
    {
        if (LabelFor(row, raw) is { } label)
            return label;

        var definition = SettingCatalog.All.FirstOrDefault(item => item.Id == row.Id);
        if (definition is not null)
            return ValueCodec.Format(raw, definition);

        if (row.IsBoolean)
            return raw == 0 ? "Off" : "On";

        return SettingValueText.Format(raw);
    }

    /// <summary>
    /// The value as the NVIDIA App shows it: inherited values are prefixed with
    /// "Global - ", explicit values stand alone.
    /// </summary>
    public static string DisplayValue(DriverSettingRow row, bool isGlobalTarget)
    {
        if (row.CurrentRaw is not { } raw)
            return "(n/a)";

        var text = Format(row, raw);
        return !isGlobalTarget && !row.IsExplicit ? "Global - " + text : text;
    }
}
