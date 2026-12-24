using OpenNvidia.Core.Nvapi;

namespace OpenNvidia.Core.Profiles;

public enum ProfileKind
{
    Global,
    Base,
    Named,
}

public sealed record ProfileInfo(string Name, bool IsPredefined, uint ApplicationCount, uint SettingCount);

public sealed record ProfileHandle(IntPtr Handle, string Name, ProfileKind Kind);

public sealed record ApplicationInfo(
    string AppName,
    string FriendlyName,
    string Launcher,
    string FileInFolder,
    bool IsPredefined,
    bool IsMetro,
    bool IsCommandLine);

public sealed record SettingValue(
    uint Id,
    string Name,
    uint Type,
    uint Location,
    bool IsCurrentPredefined,
    bool IsPredefinedValid,
    uint CurrentRaw,
    uint PredefinedRaw)
{
    public bool IsExplicit => Location == 0 && !IsCurrentPredefined;
}

/// <summary>
/// One DRS session. Reads and writes go through NVAPI only; the driver owns
/// locking and atomicity. Call <see cref="Save"/> once after a batch of writes.
/// </summary>
public sealed class DrsSession : IDisposable
{
    private readonly IntPtr _session;
    private bool _disposed;

    private DrsSession(IntPtr session)
    {
        _session = session;
    }

    public static DrsSession Open(bool loadSettings = true)
    {
        var session = NvapiDrs.CreateSession();
        try
        {
            if (loadSettings)
                NvapiDrs.LoadSettings(session);
            return new DrsSession(session);
        }
        catch
        {
            NvapiDrs.DestroySession(session);
            throw;
        }
    }

    public string InterfaceVersion => NvapiDrs.InterfaceVersion ?? "unknown";

    public string? DriverVersion => NvapiDrs.DriverVersionRaw is { } raw
        ? NvapiDrs.FormatDriverVersion(raw)
        : null;

    public string? DriverBranch => NvapiDrs.Branch;

    public uint ProfileCount => NvapiDrs.GetNumProfiles(_session);

    public IReadOnlyList<(ProfileHandle Handle, ProfileInfo Info)> ListProfiles()
    {
        var results = new List<(ProfileHandle, ProfileInfo)>();
        foreach (var (handle, info) in NvapiDrs.EnumProfiles(_session))
        {
            results.Add((
                new ProfileHandle(handle, info.ProfileName, ProfileKind.Named),
                new ProfileInfo(info.ProfileName, info.IsPredefined != 0, info.NumOfApps, info.NumOfSettings)));
        }

        return results;
    }

    public ProfileHandle GetGlobalProfile()
    {
        var handle = NvapiDrs.GetCurrentGlobalProfile(_session);
        var info = NvapiDrs.QueryProfileInfo(_session, handle);
        return new ProfileHandle(handle, info.ProfileName, ProfileKind.Global);
    }

    public ProfileHandle GetBaseProfile()
    {
        var handle = NvapiDrs.GetBaseProfile(_session);
        var info = NvapiDrs.QueryProfileInfo(_session, handle);
        return new ProfileHandle(handle, info.ProfileName, ProfileKind.Base);
    }

    public ProfileInfo GetInfo(ProfileHandle profile)
    {
        var info = NvapiDrs.QueryProfileInfo(_session, profile.Handle);
        return new ProfileInfo(info.ProfileName, info.IsPredefined != 0, info.NumOfApps, info.NumOfSettings);
    }

    /// <summary>
    /// Resolves an executable file name (e.g. "game.exe") to the driver profile
    /// that claims it. Read-only.
    /// </summary>
    public bool TryFindApplication(string appName, out ProfileHandle profile, out ApplicationInfo application)
    {
        profile = default!;
        application = default!;

        if (!NvapiDrs.TryFindApplicationByName(_session, appName, out var handle, out var app))
            return false;

        var info = NvapiDrs.QueryProfileInfo(_session, handle);
        profile = new ProfileHandle(handle, info.ProfileName, ProfileKind.Named);
        application = new ApplicationInfo(
            app.AppName ?? string.Empty,
            app.UserFriendlyName ?? string.Empty,
            app.Launcher ?? string.Empty,
            app.FileInFolder ?? string.Empty,
            app.IsPredefined != 0,
            app.IsMetro,
            app.IsCommandLine);
        return true;
    }

    /// <summary>Every setting stored in one profile (read-only).</summary>
    public IReadOnlyList<SettingValue> ListSettings(ProfileHandle profile)
        => NvapiDrs.EnumSettings(_session, profile.Handle)
            .Select(setting => new SettingValue(
                setting.SettingId,
                setting.SettingName ?? string.Empty,
                setting.SettingType,
                setting.SettingLocation,
                setting.IsCurrentPredefined != 0,
                setting.IsPredefinedValid != 0,
                setting.CurrentDword,
                setting.PredefinedDword))
            .ToList();

    public ProfileHandle Resolve(string profileName)
    {
        if (string.IsNullOrWhiteSpace(profileName))
            throw new ArgumentException("Profile name is required.", nameof(profileName));

        var name = profileName.Trim();
        if (name.Equals("global", StringComparison.OrdinalIgnoreCase)
            || name.Equals("$global", StringComparison.OrdinalIgnoreCase))
        {
            return GetGlobalProfile();
        }

        if (name.Equals("base", StringComparison.OrdinalIgnoreCase)
            || name.Equals("$base", StringComparison.OrdinalIgnoreCase))
        {
            return GetBaseProfile();
        }

        try
        {
            var handle = NvapiDrs.FindProfileByName(_session, name);
            return new ProfileHandle(handle, name, ProfileKind.Named);
        }
        catch (NvapiException ex) when (ex.Status == NvapiStatus.ProfileNotFound)
        {
            // Some predefined profiles carry padded names that
            // NvAPI_DRS_FindProfileByName rejects; fall back to matching the
            // enumerated handles by trimmed, case-insensitive name.
            foreach (var (handle, info) in NvapiDrs.EnumProfiles(_session))
            {
                if (string.Equals(info.ProfileName?.Trim(), name, StringComparison.OrdinalIgnoreCase))
                    return new ProfileHandle(handle, info.ProfileName ?? name, ProfileKind.Named);
            }

            throw;
        }
    }

    public SettingValue? Read(ProfileHandle profile, uint settingId)
    {
        if (!NvapiDrs.TryGetSetting(_session, profile.Handle, settingId, out var setting))
            return null;

        return new SettingValue(
            setting.SettingId,
            setting.SettingName ?? string.Empty,
            setting.SettingType,
            setting.SettingLocation,
            setting.IsCurrentPredefined != 0,
            setting.IsPredefinedValid != 0,
            setting.CurrentDword,
            setting.PredefinedDword);
    }

    public void WriteDword(ProfileHandle profile, uint settingId, uint value)
    {
        EnsureWritableProfile(profile, "write a setting");
        var setting = NvDrsSetting.Create(settingId);
        setting.SettingType = NvDrsConstants.NvDrsDwordType;
        setting.SettingLocation = 0; // NVDRS_CURRENT_PROFILE_LOCATION
        BitConverter.TryWriteBytes(setting.CurrentValueData, value);

        NvapiDrs.SetSetting(_session, profile.Handle, setting);
    }

    public void ResetSetting(ProfileHandle profile, uint settingId)
    {
        EnsureWritableProfile(profile, "reset a setting");
        NvapiDrs.RestoreProfileDefaultSetting(_session, profile.Handle, settingId);
    }

    public void DeleteSetting(ProfileHandle profile, uint settingId)
    {
        EnsureWritableProfile(profile, "delete a setting");
        NvapiDrs.DeleteProfileSetting(_session, profile.Handle, settingId);
    }

    private static void EnsureWritableProfile(ProfileHandle profile, string action)
    {
        if (profile.Kind == ProfileKind.Base)
            throw new InvalidOperationException(
                $"Refusing to {action} in the driver base profile; choose a game/global profile.");
    }

    public ProfileHandle CreateProfile(string name)
    {
        var info = NvapiDrs.CreateProfile(_session, name);
        return new ProfileHandle(info, name, ProfileKind.Named);
    }

    public void DeleteProfile(ProfileHandle profile)
    {
        if (profile.Kind != ProfileKind.Named)
            throw new InvalidOperationException("Only named profiles can be deleted.");
        NvapiDrs.DeleteProfile(_session, profile.Handle);
    }

    public void Save() => NvapiDrs.SaveSettings(_session);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        NvapiDrs.DestroySession(_session);
    }
}
