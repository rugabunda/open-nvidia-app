namespace OpenNvidia.Core.Settings;

public enum ValueEncoding
{
    Unsigned,
    Signed,
}

public sealed record SettingDefinition(
    string Key,
    string Name,
    uint Id,
    ValueEncoding Encoding,
    long Min,
    long Max,
    bool RequiresElevation,
    string Group,
    string Notes,
    IReadOnlyDictionary<long, string>? Labels = null)
{
    public bool IsBoolean => Min == 0 && Max == 1;
}
