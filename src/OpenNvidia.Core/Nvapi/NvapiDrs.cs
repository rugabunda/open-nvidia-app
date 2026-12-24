using System.Runtime.InteropServices;
using System.Text;

namespace OpenNvidia.Core.Nvapi;

/// <summary>
/// Minimal NVAPI Driver Settings (DRS) surface required by the controller.
/// Function IDs are the public nvapi_QueryInterface IDs; the calling convention
/// is cdecl. Struct layouts follow NvApiDriverSettings.h (union union size 4100).
/// </summary>
internal static class NvapiDrs
{
    private const string NvapiDll = "nvapi64.dll";

    private const uint IdInitialize = 0x0150E828;
    private const uint IdUnload = 0xD22BDD7E;
    private const uint IdGetErrorMessage = 0x6C2D048C;
    private const uint IdGetInterfaceVersionString = 0x01053FA5;
    private const uint IdSysGetDriverAndBranchVersion = 0x2926AAAD;
    private const uint IdDrsCreateSession = 0x0694D52E;
    private const uint IdDrsDestroySession = 0xDAD9CFF8;
    private const uint IdDrsLoadSettings = 0x375DBD6B;
    private const uint IdDrsSaveSettings = 0xFCBC7E14;
    private const uint IdDrsCreateProfile = 0xCC176068;
    private const uint IdDrsDeleteProfile = 0x17093206;
    private const uint IdDrsGetCurrentGlobalProfile = 0x617BFF9F;
    private const uint IdDrsGetProfileInfo = 0x61CD6FD6;
    private const uint IdDrsFindProfileByName = 0x7E4A9A0B;
    private const uint IdDrsEnumProfiles = 0xBC371EE0;
    private const uint IdDrsGetNumProfiles = 0x1DAE4FBC;
    private const uint IdDrsSetSetting = 0x8A2CF5F5;
    private const uint IdDrsSetSettingFallback = 0x577DD202;
    private const uint IdDrsGetSetting = 0xEA99498D;
    private const uint IdDrsGetSettingFallback = 0x73BF8338;
    private const uint IdDrsDeleteProfileSetting = 0xD20D29DF;
    private const uint IdDrsDeleteProfileSettingFallback = 0xE4A26362;
    private const uint IdDrsRestoreProfileDefaultSetting = 0x7DD5B261;
    private const uint IdDrsRestoreProfileDefaultSettingFallback = 0x53F0381E;
    private const uint IdDrsGetBaseProfile = 0xDA8466A0;
    private const uint IdDrsEnumAvailableSettingIds = 0xE5DE48E5;
    private const uint IdDrsEnumAvailableSettingIdsFallback = 0xF020614A;
    private const uint IdDrsGetSettingNameFromId = 0x1EB13791;
    private const uint IdDrsGetSettingNameFromIdFallback = 0xD61CBE6E;
    private const uint IdDrsGetSettingIdFromName = 0xCB7309CD;
    private const uint IdDrsFindApplicationByName = 0xEEE566B2;
    private const uint IdDrsEnumSettings = 0xCFD6983E;
    private const uint IdDrsEnumSettingsFallback = 0xAE3039DA;
    private const uint IdDrsEnumAvailableSettingValues = 0x2EC39F90;

    [DllImport(NvapiDll, EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InitializeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UnloadDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private delegate int GetErrorMessageDelegate(int status, [MarshalAs(UnmanagedType.LPStr)] StringBuilder description);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private delegate int GetInterfaceVersionStringDelegate([MarshalAs(UnmanagedType.LPStr)] StringBuilder version);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private delegate int SysGetDriverAndBranchVersionDelegate(ref uint driverVersion, [MarshalAs(UnmanagedType.LPStr)] StringBuilder branch);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsCreateSessionDelegate(out IntPtr session);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsDestroySessionDelegate(IntPtr session);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsLoadSettingsDelegate(IntPtr session);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsSaveSettingsDelegate(IntPtr session);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsCreateProfileDelegate(IntPtr session, ref NvDrsProfile profile, out IntPtr profileHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsDeleteProfileDelegate(IntPtr session, IntPtr profile);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetCurrentGlobalProfileDelegate(IntPtr session, out IntPtr profile);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetBaseProfileDelegate(IntPtr session, out IntPtr profile);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetProfileInfoDelegate(IntPtr session, IntPtr profile, ref NvDrsProfile profileInfo);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int DrsFindProfileByNameDelegate(IntPtr session, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, out IntPtr profile);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsEnumProfilesDelegate(IntPtr session, uint index, out IntPtr profile);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetNumProfilesDelegate(IntPtr session, out uint count);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetSettingDelegate(IntPtr session, IntPtr profile, uint settingId, ref NvDrsSetting setting, ref uint reserved);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsGetSettingOldDelegate(IntPtr session, IntPtr profile, uint settingId, ref NvDrsSetting setting);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsSetSettingDelegate(IntPtr session, IntPtr profile, ref NvDrsSetting setting, uint reserved1, uint reserved2);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsSetSettingOldDelegate(IntPtr session, IntPtr profile, ref NvDrsSetting setting);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsDeleteProfileSettingDelegate(IntPtr session, IntPtr profile, uint settingId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsRestoreProfileDefaultSettingDelegate(IntPtr session, IntPtr profile, uint settingId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsEnumAvailableSettingIdsDelegate(IntPtr settingIds, ref uint maxCount);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int DrsGetSettingNameFromIdDelegate(uint settingId, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int DrsGetSettingIdFromNameDelegate([MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, ref uint settingId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int DrsFindApplicationByNameDelegate(
        IntPtr session,
        [MarshalAs(UnmanagedType.LPWStr)] string appName,
        ref IntPtr profile,
        ref NvDrsApplication application);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsEnumSettingsDelegate(
        IntPtr session, IntPtr profile, uint startIndex, ref uint settingCount, IntPtr settings);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrsEnumAvailableSettingValuesDelegate(
        uint settingId, ref uint maxValues, IntPtr settingValues);

    private static InitializeDelegate? _initialize;
    private static UnloadDelegate? _unload;
    private static GetErrorMessageDelegate? _getErrorMessage;
    private static GetInterfaceVersionStringDelegate? _getInterfaceVersionString;
    private static SysGetDriverAndBranchVersionDelegate? _sysGetDriverAndBranchVersion;
    private static DrsCreateSessionDelegate? _drsCreateSession;
    private static DrsDestroySessionDelegate? _drsDestroySession;
    private static DrsLoadSettingsDelegate? _drsLoadSettings;
    private static DrsSaveSettingsDelegate? _drsSaveSettings;
    private static DrsCreateProfileDelegate? _drsCreateProfile;
    private static DrsDeleteProfileDelegate? _drsDeleteProfile;
    private static DrsGetCurrentGlobalProfileDelegate? _drsGetCurrentGlobalProfile;
    private static DrsGetBaseProfileDelegate? _drsGetBaseProfile;
    private static DrsGetProfileInfoDelegate? _drsGetProfileInfo;
    private static DrsFindProfileByNameDelegate? _drsFindProfileByName;
    private static DrsEnumProfilesDelegate? _drsEnumProfiles;
    private static DrsGetNumProfilesDelegate? _drsGetNumProfiles;
    private static DrsGetSettingDelegate? _drsGetSetting;
    private static DrsGetSettingOldDelegate? _drsGetSettingOld;
    private static DrsSetSettingDelegate? _drsSetSetting;
    private static DrsSetSettingOldDelegate? _drsSetSettingOld;
    private static DrsDeleteProfileSettingDelegate? _drsDeleteProfileSetting;
    private static DrsRestoreProfileDefaultSettingDelegate? _drsRestoreProfileDefaultSetting;
    private static DrsEnumAvailableSettingIdsDelegate? _drsEnumAvailableSettingIds;
    private static DrsGetSettingNameFromIdDelegate? _drsGetSettingNameFromId;
    private static DrsGetSettingIdFromNameDelegate? _drsGetSettingIdFromName;
    private static DrsFindApplicationByNameDelegate? _drsFindApplicationByName;
    private static DrsEnumSettingsDelegate? _drsEnumSettings;
    private static DrsEnumAvailableSettingValuesDelegate? _drsEnumAvailableSettingValues;

    private static readonly object InitLock = new();

    private static volatile bool _initialized;

    public static bool IsInitialized => _initialized;
    public static string? InterfaceVersion { get; private set; }
    public static string? Branch { get; private set; }
    public static uint? DriverVersionRaw { get; private set; }

    public static void Initialize()
    {
        if (_initialized)
            return;

        lock (InitLock)
        {
            if (_initialized)
                return;

            try
            {
                _initialize = Resolve<InitializeDelegate>(IdInitialize)
                    ?? throw new NvapiException("nvapi_QueryInterface(NvAPI_Initialize)", NvapiStatus.NoImplementation);
                _unload = Resolve<UnloadDelegate>(IdUnload);

                var status = _initialize();
                if (status != NvapiStatus.Ok)
                    throw new NvapiException("NvAPI_Initialize", status);

                _getErrorMessage = Resolve<GetErrorMessageDelegate>(IdGetErrorMessage);
                _getInterfaceVersionString = Resolve<GetInterfaceVersionStringDelegate>(IdGetInterfaceVersionString);
                _sysGetDriverAndBranchVersion = Resolve<SysGetDriverAndBranchVersionDelegate>(IdSysGetDriverAndBranchVersion);

                _drsCreateSession = Resolve<DrsCreateSessionDelegate>(IdDrsCreateSession);
                _drsDestroySession = Resolve<DrsDestroySessionDelegate>(IdDrsDestroySession);
                _drsLoadSettings = Resolve<DrsLoadSettingsDelegate>(IdDrsLoadSettings);
                _drsSaveSettings = Resolve<DrsSaveSettingsDelegate>(IdDrsSaveSettings);
                _drsCreateProfile = Resolve<DrsCreateProfileDelegate>(IdDrsCreateProfile);
                _drsDeleteProfile = Resolve<DrsDeleteProfileDelegate>(IdDrsDeleteProfile);
                _drsGetCurrentGlobalProfile = Resolve<DrsGetCurrentGlobalProfileDelegate>(IdDrsGetCurrentGlobalProfile);
                _drsGetBaseProfile = Resolve<DrsGetBaseProfileDelegate>(IdDrsGetBaseProfile);
                _drsGetProfileInfo = Resolve<DrsGetProfileInfoDelegate>(IdDrsGetProfileInfo);
                _drsFindProfileByName = Resolve<DrsFindProfileByNameDelegate>(IdDrsFindProfileByName);
                _drsEnumProfiles = Resolve<DrsEnumProfilesDelegate>(IdDrsEnumProfiles);
                _drsGetNumProfiles = Resolve<DrsGetNumProfilesDelegate>(IdDrsGetNumProfiles);
                _drsGetSetting = Resolve<DrsGetSettingDelegate>(IdDrsGetSetting);
                _drsGetSettingOld = Resolve<DrsGetSettingOldDelegate>(IdDrsGetSettingFallback);
                _drsSetSetting = Resolve<DrsSetSettingDelegate>(IdDrsSetSetting);
                _drsSetSettingOld = Resolve<DrsSetSettingOldDelegate>(IdDrsSetSettingFallback);
                _drsDeleteProfileSetting = Resolve<DrsDeleteProfileSettingDelegate>(IdDrsDeleteProfileSetting)
                    ?? Resolve<DrsDeleteProfileSettingDelegate>(IdDrsDeleteProfileSettingFallback);
                _drsRestoreProfileDefaultSetting = Resolve<DrsRestoreProfileDefaultSettingDelegate>(IdDrsRestoreProfileDefaultSetting)
                    ?? Resolve<DrsRestoreProfileDefaultSettingDelegate>(IdDrsRestoreProfileDefaultSettingFallback);
                _drsEnumAvailableSettingIds = Resolve<DrsEnumAvailableSettingIdsDelegate>(IdDrsEnumAvailableSettingIds)
                    ?? Resolve<DrsEnumAvailableSettingIdsDelegate>(IdDrsEnumAvailableSettingIdsFallback);
                _drsGetSettingNameFromId = Resolve<DrsGetSettingNameFromIdDelegate>(IdDrsGetSettingNameFromId)
                    ?? Resolve<DrsGetSettingNameFromIdDelegate>(IdDrsGetSettingNameFromIdFallback);
                _drsGetSettingIdFromName = Resolve<DrsGetSettingIdFromNameDelegate>(IdDrsGetSettingIdFromName);
                _drsFindApplicationByName = Resolve<DrsFindApplicationByNameDelegate>(IdDrsFindApplicationByName);
                _drsEnumSettings = Resolve<DrsEnumSettingsDelegate>(IdDrsEnumSettings)
                    ?? Resolve<DrsEnumSettingsDelegate>(IdDrsEnumSettingsFallback);
                _drsEnumAvailableSettingValues = Resolve<DrsEnumAvailableSettingValuesDelegate>(IdDrsEnumAvailableSettingValues);

                if (_drsCreateSession is null || _drsDestroySession is null || _drsLoadSettings is null
                    || _drsSaveSettings is null || _drsGetCurrentGlobalProfile is null
                    || _drsFindProfileByName is null
                    || (_drsGetSetting is null && _drsGetSettingOld is null)
                    || (_drsSetSetting is null && _drsSetSettingOld is null))
                {
                    throw new NvapiException("nvapi_QueryInterface(DRS functions)", NvapiStatus.NoImplementation);
                }

                InterfaceVersion = QueryInterfaceString();
                (DriverVersionRaw, Branch) = QueryDriverVersion();

                _initialized = true;
            }
            catch (DllNotFoundException ex)
            {
                throw new NvapiException("LoadLibrary(nvapi64.dll): NVIDIA driver not installed", NvapiStatus.LibraryNotFound)
                {
                    Data = { ["inner"] = ex.Message },
                };
            }
        }
    }

    public static string GetErrorDescription(int status)
    {
        if (_getErrorMessage is null)
            return NvapiStatus.Describe(status);

        try
        {
            var buffer = new StringBuilder(64);
            return _getErrorMessage(status, buffer) == NvapiStatus.Ok && buffer.Length > 0
                ? buffer.ToString()
                : NvapiStatus.Describe(status);
        }
        catch
        {
            return NvapiStatus.Describe(status);
        }
    }

    public static IntPtr CreateSession()
    {
        Initialize();
        var status = _drsCreateSession!(out var session);
        ThrowIfFailed("NvAPI_DRS_CreateSession", status);
        return session;
    }

    public static void DestroySession(IntPtr session)
    {
        if (session != IntPtr.Zero && _drsDestroySession is not null)
            _drsDestroySession(session);
    }

    public static void LoadSettings(IntPtr session)
        => ThrowIfFailed("NvAPI_DRS_LoadSettings", _drsLoadSettings!(session));

    public static void SaveSettings(IntPtr session)
        => ThrowIfFailed("NvAPI_DRS_SaveSettings", _drsSaveSettings!(session));

    public static uint GetNumProfiles(IntPtr session)
    {
        if (_drsGetNumProfiles is null)
            return 0;
        var status = _drsGetNumProfiles(session, out var count);
        return status == NvapiStatus.Ok ? count : 0;
    }

    public static IntPtr GetCurrentGlobalProfile(IntPtr session)
    {
        var status = _drsGetCurrentGlobalProfile!(session, out var profile);
        ThrowIfFailed("NvAPI_DRS_GetCurrentGlobalProfile", status);
        return profile;
    }

    public static IntPtr GetBaseProfile(IntPtr session)
    {
        if (_drsGetBaseProfile is null)
            throw new NvapiException("NvAPI_DRS_GetBaseProfile", NvapiStatus.NoImplementation);
        var status = _drsGetBaseProfile(session, out var profile);
        ThrowIfFailed("NvAPI_DRS_GetBaseProfile", status);
        return profile;
    }

    public static IntPtr FindProfileByName(IntPtr session, string name)
    {
        var status = _drsFindProfileByName!(session, new StringBuilder(name), out var profile);
        ThrowIfFailed($"NvAPI_DRS_FindProfileByName({name})", status);
        return profile;
    }

    public static bool TryFindProfileByName(IntPtr session, string name, out IntPtr profile)
    {
        var status = _drsFindProfileByName!(session, new StringBuilder(name), out profile);
        return status == NvapiStatus.Ok;
    }

    public static IReadOnlyList<(IntPtr Handle, NvDrsProfile Info)> EnumProfiles(IntPtr session)
    {
        var results = new List<(IntPtr, NvDrsProfile)>();
        if (_drsEnumProfiles is null || _drsGetProfileInfo is null)
            return results;

        for (uint index = 0; ; index++)
        {
            var status = _drsEnumProfiles(session, index, out var handle);
            if (status == NvapiStatus.EndEnumeration)
                break;
            if (status != NvapiStatus.Ok)
                ThrowIfFailed("NvAPI_DRS_EnumProfiles", status);

            var info = QueryProfileInfo(session, handle);
            results.Add((handle, info));
        }

        return results;
    }

    public static NvDrsProfile QueryProfileInfo(IntPtr session, IntPtr profile)
    {
        if (_drsGetProfileInfo is null)
            throw new NvapiException("NvAPI_DRS_GetProfileInfo", NvapiStatus.NoImplementation);

        var info = new NvDrsProfile { Version = NvDrsConstants.ProfileVersion, ProfileName = string.Empty };
        var status = _drsGetProfileInfo(session, profile, ref info);
        ThrowIfFailed("NvAPI_DRS_GetProfileInfo", status);
        return info;
    }

    public static IntPtr CreateProfile(IntPtr session, string name)
    {
        if (_drsCreateProfile is null)
            throw new NvapiException("NvAPI_DRS_CreateProfile", NvapiStatus.NoImplementation);

        var info = NvDrsProfile.Create(name);
        var status = _drsCreateProfile(session, ref info, out var handle);
        ThrowIfFailed($"NvAPI_DRS_CreateProfile({name})", status);
        return handle;
    }

    public static void DeleteProfile(IntPtr session, IntPtr profile)
    {
        if (_drsDeleteProfile is null)
            throw new NvapiException("NvAPI_DRS_DeleteProfile", NvapiStatus.NoImplementation);
        var status = _drsDeleteProfile(session, profile);
        ThrowIfFailed("NvAPI_DRS_DeleteProfile", status);
    }

    public static NvDrsSetting GetSetting(IntPtr session, IntPtr profile, uint settingId)
    {
        if (TryGetSetting(session, profile, settingId, out var setting))
            return setting;
        throw new NvapiException($"NvAPI_DRS_GetSetting(0x{settingId:X8})", NvapiStatus.SettingNotFound);
    }

    public static bool TryGetSetting(IntPtr session, IntPtr profile, uint settingId, out NvDrsSetting setting)
    {
        setting = NvDrsSetting.Create(settingId);

        if (_drsGetSetting is not null)
        {
            uint reserved = 0;
            var status = _drsGetSetting(session, profile, settingId, ref setting, ref reserved);
            if (status == NvapiStatus.Ok)
                return true;
            if (status == NvapiStatus.SettingNotFound)
                return false;
            if (status != NvapiStatus.IncompatibleStructVersion
                && status != NvapiStatus.InvalidArgument
                && status != NvapiStatus.NoImplementation)
            {
                ThrowIfFailed($"NvAPI_DRS_GetSetting(0x{settingId:X8})", status);
            }
        }

        var oldStatus = _drsGetSettingOld is not null
            ? _drsGetSettingOld(session, profile, settingId, ref setting)
            : NvapiStatus.NoImplementation;
        if (oldStatus == NvapiStatus.SettingNotFound)
            return false;
        ThrowIfFailed($"NvAPI_DRS_GetSetting(0x{settingId:X8})", oldStatus);
        return true;
    }

    public static void SetSetting(IntPtr session, IntPtr profile, NvDrsSetting setting)
    {
        if (_drsSetSetting is not null)
        {
            var status = _drsSetSetting(session, profile, ref setting, 0, 0);
            if (status == NvapiStatus.Ok)
                return;
            if (status != NvapiStatus.IncompatibleStructVersion
                && status != NvapiStatus.InvalidArgument
                && status != NvapiStatus.NoImplementation)
            {
                ThrowIfFailed($"NvAPI_DRS_SetSetting(0x{setting.SettingId:X8})", status);
            }
        }

        var oldStatus = _drsSetSettingOld is not null
            ? _drsSetSettingOld(session, profile, ref setting)
            : NvapiStatus.NoImplementation;
        ThrowIfFailed($"NvAPI_DRS_SetSetting(0x{setting.SettingId:X8})", oldStatus);
    }

    public static void DeleteProfileSetting(IntPtr session, IntPtr profile, uint settingId)
    {
        if (_drsDeleteProfileSetting is null)
            throw new NvapiException("NvAPI_DRS_DeleteProfileSetting", NvapiStatus.NoImplementation);
        var status = _drsDeleteProfileSetting(session, profile, settingId);
        ThrowIfFailed($"NvAPI_DRS_DeleteProfileSetting(0x{settingId:X8})", status);
    }

    public static void RestoreProfileDefaultSetting(IntPtr session, IntPtr profile, uint settingId)
    {
        if (_drsRestoreProfileDefaultSetting is null)
            throw new NvapiException("NvAPI_DRS_RestoreProfileDefaultSetting", NvapiStatus.NoImplementation);
        var status = _drsRestoreProfileDefaultSetting(session, profile, settingId);
        ThrowIfFailed($"NvAPI_DRS_RestoreProfileDefaultSetting(0x{settingId:X8})", status);
    }

    private static string? QueryInterfaceString()
    {
        if (_getInterfaceVersionString is null)
            return null;
        try
        {
            var buffer = new StringBuilder(64);
            return _getInterfaceVersionString(buffer) == NvapiStatus.Ok ? buffer.ToString() : null;
        }
        catch
        {
            return null;
        }
    }

    private static (uint? Version, string? Branch) QueryDriverVersion()
    {
        if (_sysGetDriverAndBranchVersion is null)
            return (null, null);
        try
        {
            uint version = 0;
            var branch = new StringBuilder(64);
            var status = _sysGetDriverAndBranchVersion(ref version, branch);
            return status == NvapiStatus.Ok ? (version, branch.ToString()) : (null, null);
        }
        catch
        {
            return (null, null);
        }
    }

    private static T? Resolve<T>(uint id) where T : Delegate
    {
        var pointer = QueryInterface(id);
        return pointer == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(pointer);
    }

    private static void ThrowIfFailed(string operation, int status)
    {
        if (status != NvapiStatus.Ok)
        {
            var description = GetErrorDescription(status);
            throw new NvapiException(operation, status) { Data = { ["nvidia"] = description } };
        }
    }

    public static string FormatDriverVersion(uint raw)
    {
        var major = raw / 100;
        var minor = raw % 100;
        return major > 0 ? $"{major}.{minor:00}" : raw.ToString();
    }

    /// <summary>
    /// Enumerates every setting ID the driver exposes and resolves its name.
    /// Used for runtime discovery so the app does not depend solely on
    /// hardcoded IDs across driver updates (Revised Technical Report, Phase 1).
    /// </summary>
    public static IReadOnlyList<(uint Id, string Name)> EnumAvailableSettingNames(uint maxCount = 65536)
    {
        Initialize();
        if (_drsEnumAvailableSettingIds is null || _drsGetSettingNameFromId is null)
            return Array.Empty<(uint, string)>();

        var count = maxCount;
        var buffer = Marshal.AllocHGlobal(checked((int)count * sizeof(uint)));
        try
        {
            var status = _drsEnumAvailableSettingIds(buffer, ref count);
            if (status == NvapiStatus.IncompatibleStructVersion)
                return Array.Empty<(uint, string)>();
            if (status != NvapiStatus.Ok && status != NvapiStatus.EndEnumeration)
                ThrowIfFailed("NvAPI_DRS_EnumAvailableSettingIds", status);
            if (count == 0)
                return Array.Empty<(uint, string)>();

            var rawIds = new int[count];
            Marshal.Copy(buffer, rawIds, 0, (int)count);

            var results = new List<(uint, string)>((int)count);
            foreach (var raw in rawIds)
            {
                var id = unchecked((uint)raw);
                var name = TryGetSettingName(id);
                if (!string.IsNullOrWhiteSpace(name))
                    results.Add((id, name));
            }

            return results;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static string? TryGetSettingName(uint settingId)
    {
        if (_drsGetSettingNameFromId is null)
            return null;

        var buffer = new StringBuilder(NvDrsConstants.UnicodeStringMax);
        var status = _drsGetSettingNameFromId(settingId, buffer);
        return status == NvapiStatus.Ok ? buffer.ToString() : null;
    }

    public static uint? TryGetSettingId(string name)
    {
        if (_drsGetSettingIdFromName is null)
            return null;

        var id = 0u;
        var status = _drsGetSettingIdFromName(new StringBuilder(name), ref id);
        return status == NvapiStatus.Ok ? id : null;
    }

    /// <summary>
    /// NvAPI_DRS_FindApplicationByName (0xEEE566B2). Resolves an executable name
    /// to the profile that claims it, which is how the Games tab maps installed
    /// programs onto driver profiles without the NVIDIA App.
    /// </summary>
    public static bool TryFindApplicationByName(
        IntPtr session, string appName, out IntPtr profile, out NvDrsApplication application)
    {
        profile = IntPtr.Zero;
        application = NvDrsApplication.Create();

        if (_drsFindApplicationByName is null || string.IsNullOrWhiteSpace(appName))
            return false;

        var status = _drsFindApplicationByName(session, appName, ref profile, ref application);
        return status == NvapiStatus.Ok && profile != IntPtr.Zero;
    }

    /// <summary>
    /// NvAPI_DRS_EnumAvailableSettingValues (0x2EC39F90). Returns the driver
    /// default and the list of values a setting accepts. Read-only; used to tell
    /// boolean settings apart from enumerations in the Global tab.
    /// </summary>
    public static bool TryEnumSettingValues(uint settingId, out uint defaultRaw, out uint[] values)
    {
        defaultRaw = 0;
        values = Array.Empty<uint>();

        if (_drsEnumAvailableSettingValues is null)
            return false;

        var size = Marshal.SizeOf<NvDrsSettingValues>();
        var buffer = Marshal.AllocHGlobal(size);

        try
        {
            Marshal.StructureToPtr(NvDrsSettingValues.Create(), buffer, false);

            uint maxValues = NvDrsConstants.SettingMaxValues;
            var status = _drsEnumAvailableSettingValues(settingId, ref maxValues, buffer);
            if (status != NvapiStatus.Ok)
                return false;

            var result = Marshal.PtrToStructure<NvDrsSettingValues>(buffer);
            defaultRaw = result.DefaultDword;

            var count = (int)Math.Min(result.NumSettingValues, NvDrsConstants.SettingMaxValues);
            var list = new uint[count];
            for (var i = 0; i < count; i++)
                list[i] = result.ValueAt(i);

            values = list;
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// NvAPI_DRS_EnumSettings (0xCFD6983E, fallback 0xAE3039DA). Enumerates the
    /// settings stored in one profile. Read-only; used by the Global tab table.
    /// </summary>
    public static IReadOnlyList<NvDrsSetting> EnumSettings(IntPtr session, IntPtr profile, uint batchSize = 256)
    {
        if (_drsEnumSettings is null)
            return Array.Empty<NvDrsSetting>();

        var results = new List<NvDrsSetting>();
        var elementSize = Marshal.SizeOf<NvDrsSetting>();
        var buffer = Marshal.AllocHGlobal(checked((int)batchSize * elementSize));

        try
        {
            uint startIndex = 0;

            while (true)
            {
                for (uint i = 0; i < batchSize; i++)
                    Marshal.StructureToPtr(NvDrsSetting.Create(0), buffer + (int)(i * elementSize), false);

                uint count = batchSize;
                var status = _drsEnumSettings(session, profile, startIndex, ref count, buffer);
                if (status == NvapiStatus.EndEnumeration)
                    break;
                if (status != NvapiStatus.Ok)
                    ThrowIfFailed("NvAPI_DRS_EnumSettings", status);
                if (count == 0)
                    break;

                for (uint i = 0; i < count && i < batchSize; i++)
                {
                    var setting = Marshal.PtrToStructure<NvDrsSetting>(buffer + (int)(i * elementSize));
                    results.Add(setting);
                }

                if (count < batchSize)
                    break;

                startIndex += count;
                if (results.Count >= 8192)
                    break;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return results;
    }
}
