namespace OpenNvidia.Core.Settings;

/// <summary>
/// Known DRS setting IDs for the P0 filters. Values and elevation requirements
/// come from the locally verified RTX HDR record (references/nvidiaProfileInspector/RTX-HDR.md)
/// and from the curated NPI setting names (CustomSettingNames.xml).
/// </summary>
public static class SettingCatalog
{
    public const string GroupRtxHdr = "RTX HDR";
    public const string GroupDynamicVibrance = "RTX Dynamic Vibrance";

    public static readonly SettingDefinition RtxHdrEnable = new(
        "hdr.enable", "RTX HDR - Enable", 0x00DD48FB, ValueEncoding.Unsigned, 0, 1, false,
        GroupRtxHdr, "Enables RTX HDR processing for the profile (overlay/tone-row side).",
        new Dictionary<long, string> { [0] = "Off", [1] = "On" });

    public static readonly SettingDefinition RtxHdrDriverFlags = new(
        "hdr.driver-flags", "RTX HDR - Driver Flags", 0x00432F84, ValueEncoding.Unsigned, 0, 0xFFFFFFFF, true,
        GroupRtxHdr, "Non-zero switches RTX HDR to the driver path; tone rows are then ignored.",
        new Dictionary<long, string>
        {
            [0x00] = "Off (overlay path)",
            [0x06] = "Enabled via driver (No Debanding)",
            [0x0A] = "Enabled via driver (Medium Debanding)",
            [0x02] = "Enabled via driver (VeryHigh Debanding)",
            [0x03] = "Enabled + Indicator (VeryHigh)",
            [0x23] = "Enabled + Indicator + Debug (VeryHigh)",
        });

    public static readonly SettingDefinition RtxHdrAllow = new(
        "hdr.allow", "RTX HDR Allow", 0x1077A11A, ValueEncoding.Unsigned, 0, 1, true,
        GroupRtxHdr, "Required for the NvTrueHDR driver path.",
        new Dictionary<long, string> { [0] = "Off", [1] = "Allow" });

    public static readonly SettingDefinition GameFiltersEnable = new(
        "game-filters", "Game Filters Enable", 0x00980896, ValueEncoding.Unsigned, 0, 1, false,
        GroupRtxHdr, "Required for NvTrueHDR. Writes unelevated.",
        new Dictionary<long, string> { [0] = "Off", [1] = "On" });

    public static readonly SettingDefinition RtxHdrPeakBrightness = new(
        "hdr.peak", "RTX HDR - Peak Brightness", 0x00DD48FC, ValueEncoding.Unsigned, 400, 2000, false,
        GroupRtxHdr, "Target peak in nits. Overlay path only; driver path ignores it.");

    public static readonly SettingDefinition RtxHdrMiddleGrey = new(
        "hdr.middle-grey", "RTX HDR - Middle Grey", 0x00DD48FD, ValueEncoding.Unsigned, 1, 200, false,
        GroupRtxHdr, "Middle-grey reference; overlay path only.");

    public static readonly SettingDefinition RtxHdrContrast = new(
        "hdr.contrast", "RTX HDR - Contrast", 0x00DD48FE, ValueEncoding.Unsigned, 100, 200, false,
        GroupRtxHdr, "Overlay contrast + 100 (gamma selector); overlay path only.");

    public static readonly SettingDefinition RtxHdrSaturation = new(
        "hdr.saturation", "RTX HDR - Saturation", 0x00DD48FF, ValueEncoding.Signed, -100, 100, false,
        GroupRtxHdr, "Signed saturation; -25 is neutral on driver 621.47. Overlay path only.");

    public static readonly SettingDefinition DynamicVibranceEnable = new(
        "dv.enable", "RTX Dynamic Vibrance - Enable", 0x00980880, ValueEncoding.Unsigned, 0, 1, false,
        GroupDynamicVibrance, "Enables the Dynamic Vibrance post-processing path.",
        new Dictionary<long, string> { [0] = "Off", [1] = "On" });

    public static readonly SettingDefinition DynamicVibranceSaturation = new(
        "dv.saturation", "RTX Dynamic Vibrance - Saturation Boost", 0x00ABAB13, ValueEncoding.Unsigned, 0, 100, false,
        GroupDynamicVibrance, "Additional saturation boost, percent.");

    public static readonly SettingDefinition DynamicVibranceIntensity = new(
        "dv.intensity", "RTX Dynamic Vibrance - Intensity", 0x00ABAB22, ValueEncoding.Unsigned, 0, 100, false,
        GroupDynamicVibrance, "Intensity value, percent.");

    public static IReadOnlyList<SettingDefinition> All { get; } = new[]
    {
        RtxHdrEnable,
        RtxHdrDriverFlags,
        RtxHdrAllow,
        GameFiltersEnable,
        RtxHdrPeakBrightness,
        RtxHdrMiddleGrey,
        RtxHdrContrast,
        RtxHdrSaturation,
        DynamicVibranceEnable,
        DynamicVibranceSaturation,
        DynamicVibranceIntensity,
    };

    public static IReadOnlyList<SettingDefinition> RtxHdr { get; } = new[]
    {
        RtxHdrEnable,
        RtxHdrDriverFlags,
        RtxHdrAllow,
        GameFiltersEnable,
        RtxHdrPeakBrightness,
        RtxHdrMiddleGrey,
        RtxHdrContrast,
        RtxHdrSaturation,
    };

    public static IReadOnlyList<SettingDefinition> DynamicVibrance { get; } = new[]
    {
        DynamicVibranceEnable,
        DynamicVibranceSaturation,
        DynamicVibranceIntensity,
    };

    public static SettingDefinition? Find(string keyOrId)
    {
        var byKey = All.FirstOrDefault(s => string.Equals(s.Key, keyOrId, StringComparison.OrdinalIgnoreCase));
        if (byKey is not null)
            return byKey;

        if (TryParseId(keyOrId, out var id))
            return All.FirstOrDefault(s => s.Id == id);

        return null;
    }

    public static bool TryParseId(string text, out uint id)
    {
        id = 0;
        var value = text.Trim();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(value[2..], System.Globalization.NumberStyles.HexNumber, null, out id);
        return uint.TryParse(value, out id);
    }
}
