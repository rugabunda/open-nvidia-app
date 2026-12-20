using OpenNvidia.Core.Nvapi;
using OpenNvidia.Core.Profiles;

namespace OpenNvidia.Core.Settings;

/// <summary>
/// One driver setting as shown in the read-only tables: the name the driver
/// reports, its value in the profile, and where that value comes from.
/// </summary>
public sealed record DriverSettingRow(
    uint Id,
    string Name,
    uint? CurrentRaw,
    uint? PredefinedRaw,
    bool IsExplicit,
    bool IsCurrentPredefined,
    uint Type,
    uint? DefaultRaw = null,
    IReadOnlyList<uint>? AllowedValues = null)
{
    public string HexId => $"0x{Id:X8}";

    public bool IsBoolean =>
        AllowedValues is { Count: 2 }
        && AllowedValues.Contains(0u)
        && AllowedValues.Contains(1u);

    public bool IsDword => Type == NvDrsConstants.NvDrsDwordType;

    /// <summary>The value to start editing from: stored value, else driver default.</summary>
    public uint EffectiveRaw => CurrentRaw ?? DefaultRaw ?? 0u;

    /// <summary>Only DWORD settings can be written through the NVAPI setting path.</summary>
    public bool IsEditable => IsDword && (CurrentRaw is not null || DefaultRaw is not null);

    public bool DiffersFromDefault => DefaultRaw is { } driverDefault && EffectiveRaw != driverDefault;

    public string State => CurrentRaw is null
        ? "not readable"
        : IsExplicit ? "explicit"
        : IsCurrentPredefined ? "default"
        : "inherited";

    public string Value
    {
        get
        {
            if (CurrentRaw is not { } raw)
                return "(n/a)";

            var definition = SettingCatalog.All.FirstOrDefault(item => item.Id == Id);
            if (definition is not null)
                return ValueCodec.Format(raw, definition);

            if (IsBoolean)
                return raw == 0 ? "Off" : "On";

            return Type == NvDrsConstants.NvDrsDwordType
                ? $"0x{raw:X8} ({raw})"
                : $"0x{raw:X8} (type {Type})";
        }
    }

    public string Detail
    {
        get
        {
            var parts = new List<string>();

            if (DefaultRaw is { } defaultRaw)
                parts.Add($"driver default {SettingLabels.Format(this, defaultRaw)} (0x{defaultRaw:X8})");

            if (AllowedValues is { Count: > 0 })
                parts.Add("accepted: " + string.Join(", ",
                    AllowedValues.Select(value => $"{SettingLabels.Format(this, value)} (0x{value:X8})")));

            return string.Join(" · ", parts);
        }
    }
}

/// <summary>
/// Enumerates every setting the installed driver exposes and reads its value in
/// one profile. This is what the Global tab lists; it is read-only and uses only
/// runtime data from the driver, so nothing is redistributed.
/// </summary>
public static class DriverSettings
{
    public static IReadOnlyList<(uint Id, string Name)> Available()
        => NvapiDrs.EnumAvailableSettingNames();

    public static IReadOnlyList<DriverSettingRow> ReadAll(
        DrsSession session,
        ProfileHandle profile,
        IEnumerable<(uint Id, string Name)>? available = null,
        bool includeValueMetadata = true)
    {
        var rows = new List<DriverSettingRow>();

        foreach (var (id, name) in available ?? Available())
        {
            SettingValue? value;
            try
            {
                value = session.Read(profile, id);
            }
            catch (NvapiException)
            {
                value = null;
            }

            uint? defaultRaw = null;
            IReadOnlyList<uint>? allowed = null;
            if (includeValueMetadata && NvapiDrs.TryEnumSettingValues(id, out var driverDefault, out var values))
            {
                defaultRaw = driverDefault;
                allowed = values;
            }

            rows.Add(value is null
                ? new DriverSettingRow(id, name, null, null, false, false, NvDrsConstants.NvDrsDwordType, defaultRaw, allowed)
                : new DriverSettingRow(
                    id,
                    string.IsNullOrWhiteSpace(value.Name) ? name : value.Name,
                    value.CurrentRaw,
                    value.PredefinedRaw,
                    value.IsExplicit,
                    value.IsCurrentPredefined,
                    value.Type,
                    defaultRaw,
                    allowed));
        }

        return rows
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads only the settings stored in the profile, enriched with the driver
    /// default and accepted values so the rows stay editable.
    /// </summary>
    public static IReadOnlyList<DriverSettingRow> ReadStored(DrsSession session, ProfileHandle profile)
    {
        var rows = new List<DriverSettingRow>();

        foreach (var setting in session.ListSettings(profile))
        {
            uint? defaultRaw = null;
            IReadOnlyList<uint>? allowed = null;
            if (NvapiDrs.TryEnumSettingValues(setting.Id, out var driverDefault, out var values))
            {
                defaultRaw = driverDefault;
                allowed = values;
            }

            rows.Add(new DriverSettingRow(
                setting.Id,
                setting.Name,
                setting.CurrentRaw,
                setting.PredefinedRaw,
                setting.IsExplicit,
                setting.IsCurrentPredefined,
                setting.Type,
                defaultRaw,
                allowed));
        }

        return rows
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The curated default view: every setting the driver exposes, filtered and
    /// ordered like the NVIDIA App's per-app list (legacy rows included; the UI
    /// hides them behind the legacy toggle).
    /// </summary>
    public static IReadOnlyList<DriverSettingRow> ReadCuratedDefault(
        DrsSession session,
        ProfileHandle profile)
        => CuratedSettings.OrderAndFilter(ReadAll(session, profile, includeValueMetadata: true));
}
