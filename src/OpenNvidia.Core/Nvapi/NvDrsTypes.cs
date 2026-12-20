using System.Runtime.InteropServices;

namespace OpenNvidia.Core.Nvapi;

internal static class NvDrsConstants
{
    public const uint NvDrsDwordType = 0;
    public const uint NvDrsBinaryType = 1;
    public const uint NvDrsStringType = 2;
    public const uint NvDrsWstringType = 3;

    public const int UnicodeStringMax = 2048;
    public const int BinaryValueDataMax = 4096;
    public const int ValueUnionSize = 4100;

    public static uint SettingVersion => (uint)Marshal.SizeOf<NvDrsSetting>() | (1u << 16);
    public static uint ProfileVersion => (uint)Marshal.SizeOf<NvDrsProfile>() | (1u << 16);
    public static uint ApplicationVersion => (uint)Marshal.SizeOf<NvDrsApplication>() | (4u << 16);
    public static uint SettingValuesVersion => (uint)Marshal.SizeOf<NvDrsSettingValues>() | (1u << 16);

    public const int SettingMaxValues = 100;
}

[StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Unicode)]
internal struct NvDrsSetting
{
    public uint Version;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NvDrsConstants.UnicodeStringMax)]
    public string SettingName;

    public uint SettingId;
    public uint SettingType;
    public uint SettingLocation;
    public uint IsCurrentPredefined;
    public uint IsPredefinedValid;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = NvDrsConstants.ValueUnionSize)]
    public byte[] PredefinedValueData;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = NvDrsConstants.ValueUnionSize)]
    public byte[] CurrentValueData;

    public uint CurrentDword => CurrentValueData is { Length: >= 4 }
        ? BitConverter.ToUInt32(CurrentValueData, 0)
        : 0u;

    public uint PredefinedDword => PredefinedValueData is { Length: >= 4 }
        ? BitConverter.ToUInt32(PredefinedValueData, 0)
        : 0u;

    public static NvDrsSetting Create(uint settingId)
    {
        return new NvDrsSetting
        {
            Version = NvDrsConstants.SettingVersion,
            SettingName = string.Empty,
            SettingId = settingId,
            SettingType = NvDrsConstants.NvDrsDwordType,
            PredefinedValueData = new byte[NvDrsConstants.ValueUnionSize],
            CurrentValueData = new byte[NvDrsConstants.ValueUnionSize],
        };
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Unicode)]
internal struct NvDrsProfile
{
    public uint Version;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NvDrsConstants.UnicodeStringMax)]
    public string ProfileName;

    public uint GpuSupport;
    public uint IsPredefined;
    public uint NumOfApps;
    public uint NumOfSettings;

    public static NvDrsProfile Create(string name)
    {
        return new NvDrsProfile
        {
            Version = NvDrsConstants.ProfileVersion,
            ProfileName = name,
            GpuSupport = 0,
            IsPredefined = 0,
            NumOfApps = 0,
            NumOfSettings = 0,
        };
    }
}

/// <summary>
/// NVDRS_APPLICATION v4 layout (version, isPredefined, appName, userFriendlyName,
/// launcher, fileInFolder, isMetro/isCommandLine bitfield, commandLine).
/// Matches references/nvidiaProfileInspector/nvidiaProfileInspector/Native/NVAPI/NvapiDrsWrapper.cs:378-397.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Unicode)]
internal struct NvDrsApplication
{
    public uint Version;
    public uint IsPredefined;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NvDrsConstants.UnicodeStringMax)]
    public string AppName;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NvDrsConstants.UnicodeStringMax)]
    public string UserFriendlyName;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NvDrsConstants.UnicodeStringMax)]
    public string Launcher;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NvDrsConstants.UnicodeStringMax)]
    public string FileInFolder;

    /// <summary>Bit 0 = isMetro, bit 1 = isCommandLine.</summary>
    public uint Flags;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = NvDrsConstants.UnicodeStringMax)]
    public string CommandLine;

    public bool IsMetro => (Flags & 1) != 0;
    public bool IsCommandLine => (Flags & 2) != 0;

    public static NvDrsApplication Create()
    {
        return new NvDrsApplication
        {
            Version = NvDrsConstants.ApplicationVersion,
            AppName = string.Empty,
            UserFriendlyName = string.Empty,
            Launcher = string.Empty,
            FileInFolder = string.Empty,
            CommandLine = string.Empty,
        };
    }
}

/// <summary>
/// NVDRS_SETTING_VALUES layout (version, numSettingValues, settingType,
/// defaultValue, settingValues[NVAPI_SETTING_MAX_VALUES]).
/// Matches references/nvidiaProfileInspector/nvidiaProfileInspector/Native/NVAPI/NvapiDrsWrapper.cs:156-164.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct NvDrsSettingValues
{
    public uint Version;
    public uint NumSettingValues;
    public uint SettingType;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = NvDrsConstants.ValueUnionSize)]
    public byte[] DefaultValueData;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = NvDrsConstants.ValueUnionSize * NvDrsConstants.SettingMaxValues)]
    public byte[] SettingValuesData;

    public static NvDrsSettingValues Create()
    {
        return new NvDrsSettingValues
        {
            Version = NvDrsConstants.SettingValuesVersion,
            DefaultValueData = new byte[NvDrsConstants.ValueUnionSize],
            SettingValuesData = new byte[NvDrsConstants.ValueUnionSize * NvDrsConstants.SettingMaxValues],
        };
    }

    public uint DefaultDword => DefaultValueData is { Length: >= 4 }
        ? BitConverter.ToUInt32(DefaultValueData, 0)
        : 0u;

    public uint ValueAt(int index)
    {
        var offset = index * NvDrsConstants.ValueUnionSize;
        var data = SettingValuesData;
        return data is not null && offset >= 0 && data.Length >= offset + 4
            ? BitConverter.ToUInt32(data, offset)
            : 0u;
    }
}
