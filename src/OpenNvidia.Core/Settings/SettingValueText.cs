using System.Globalization;

namespace OpenNvidia.Core.Settings;

/// <summary>
/// Text form of a raw DWORD setting value, as used by the editable driver
/// settings table: <c>0x0000000F (15)</c>. Parsing accepts the hex form, the
/// decimal form, and the combined display form.
/// </summary>
public static class SettingValueText
{
    public static string Format(uint raw) => $"0x{raw:X8} ({raw})";

    public static string FormatOption(uint raw, bool boolean)
        => boolean ? (raw == 0 ? "Off" : "On") : Format(raw);

    public static bool TryParse(string? text, out uint raw)
    {
        raw = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var value = text.Trim();

        var space = value.IndexOf(' ');
        if (space > 0)
            value = value[..space];

        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return uint.TryParse(
                value[2..],
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out raw);
        }

        return uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out raw);
    }
}
