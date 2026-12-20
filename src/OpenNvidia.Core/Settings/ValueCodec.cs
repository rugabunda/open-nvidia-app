using System.Globalization;

namespace OpenNvidia.Core.Settings;

public static class ValueCodec
{
    private static readonly string[] TrueWords = { "on", "true", "enable", "enabled", "yes", "1" };
    private static readonly string[] FalseWords = { "off", "false", "disable", "disabled", "no", "0" };

    public static long Parse(string text, SettingDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException($"No value given for {definition.Key}.");

        var trimmed = text.Trim();

        if (definition.IsBoolean && TryParseBoolean(trimmed, out var boolean))
            return Validate(boolean, definition);

        if (definition.Labels is not null)
        {
            foreach (var (value, label) in definition.Labels)
            {
                if (string.Equals(label, trimmed, StringComparison.OrdinalIgnoreCase))
                    return Validate(value, definition);
            }
        }

        if (trimmed.EndsWith('%'))
            trimmed = trimmed[..^1].Trim();

        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (!uint.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var raw))
                throw new FormatException($"'{text}' is not a valid hex value.");

            var value = definition.Encoding == ValueEncoding.Signed
                ? unchecked((int)raw)
                : (long)raw;
            return Validate(value, definition);
        }

        if (!long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            throw new FormatException($"'{text}' is not a valid number.");

        return Validate(parsed, definition);
    }

    public static long Validate(long value, SettingDefinition definition)
    {
        if (definition.IsBoolean && value is not (0 or 1))
            throw new FormatException($"{definition.Key} accepts on/off (0 or 1), not {value}.");

        if (value < definition.Min || value > definition.Max)
        {
            throw new FormatException(
                $"{definition.Key} must be between {definition.Min} and {definition.Max}; got {value}.");
        }

        return value;
    }

    public static uint Encode(long value, SettingDefinition definition)
    {
        Validate(value, definition);
        return definition.Encoding == ValueEncoding.Signed
            ? unchecked((uint)(int)value)
            : unchecked((uint)value);
    }

    public static long Decode(uint raw, SettingDefinition definition)
        => definition.Encoding == ValueEncoding.Signed ? unchecked((int)raw) : raw;

    public static string Format(uint raw, SettingDefinition definition)
    {
        var value = Decode(raw, definition);
        var hex = $"0x{raw:X8}";
        return definition.Labels is not null && definition.Labels.TryGetValue(value, out var label)
            ? $"{hex} ({label})"
            : $"{hex} ({value})";
    }

    public static bool TryParseBoolean(string text, out long value)
    {
        if (TrueWords.Contains(text, StringComparer.OrdinalIgnoreCase))
        {
            value = 1;
            return true;
        }

        if (FalseWords.Contains(text, StringComparer.OrdinalIgnoreCase))
        {
            value = 0;
            return true;
        }

        value = 0;
        return false;
    }

    public static bool IsKnownLabel(uint raw, SettingDefinition definition)
        => definition.Labels is not null && definition.Labels.ContainsKey(Decode(raw, definition));
}
