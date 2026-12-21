using System.ComponentModel;
using System.Runtime.InteropServices;

namespace OpenNvidia.Core.Display;

/// <summary>Result of a Windows HDR query or toggle for the primary display.</summary>
public readonly record struct WindowsHdrStatus(bool Supported, bool Enabled, string? Error)
{
    /// <summary>True when the query or toggle completed without a Win32 error.</summary>
    public bool Ok => Error is null;
}

/// <summary>
/// Reads and toggles the Windows HDR state of the primary display through the
/// same DisplayConfig device-info path the Windows shell uses for Win+Alt+B.
/// Works without elevation; no registry edits.
/// </summary>
public static class WindowsHdr
{
    private const uint QdcOnlyActivePaths = 2;
    private const uint ErrorSuccess = 0;
    private const uint ErrorInsufficientBuffer = 122;
    private const int MonitorDefaultToPrimary = 1;

    private const int DeviceInfoGetSourceName = 1;
    private const int DeviceInfoGetAdvancedColorInfo = 9;
    private const int DeviceInfoSetAdvancedColorState = 10;
    private const int DeviceInfoGetAdvancedColorInfo2 = 15;
    private const int DeviceInfoSetHdrState = 16;

    /// <summary>Queries the primary display's HDR support and enabled state.</summary>
    public static WindowsHdrStatus QueryPrimary()
    {
        if (!TryGetPrimaryTarget(out TargetRef target, out string? targetError))
            return new WindowsHdrStatus(false, false, targetError);

        return QueryTarget(target);
    }

    /// <summary>
    /// Requests HDR on/off for the primary display and returns the resulting
    /// state. Falls back to the legacy advanced-color state request when the
    /// newer HDR-specific request is rejected by the OS.
    /// </summary>
    public static WindowsHdrStatus SetPrimary(bool enabled)
    {
        if (!TryGetPrimaryTarget(out TargetRef target, out string? targetError))
            return new WindowsHdrStatus(false, false, targetError);

        WindowsHdrStatus before = QueryTarget(target);
        if (!before.Ok)
            return before;
        if (!before.Supported)
            return new WindowsHdrStatus(false, before.Enabled, "Windows HDR is not supported on the primary display.");

        int status = SetHdrState(target, enabled);
        if (status != ErrorSuccess)
        {
            int legacy = SetLegacyAdvancedColorState(target, enabled);
            if (legacy != ErrorSuccess)
            {
                string detail = status == legacy
                    ? Describe(status)
                    : $"{Describe(status)}; legacy fallback: {Describe(legacy)}";
                return new WindowsHdrStatus(before.Supported, before.Enabled,
                    $"Windows did not accept the HDR change ({detail}).");
            }
        }

        WindowsHdrStatus after = QueryTarget(target);
        return after.Ok ? after : new WindowsHdrStatus(before.Supported, enabled, null);
    }

    /// <summary>Decodes DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2.value bitfield.</summary>
    public static void DecodeAdvancedColorInfo2(uint value, out bool supported, out bool hdrEnabled)
    {
        supported = (value & 0x01u) != 0 && (value & 0x10u) != 0;
        hdrEnabled = (value & 0x20u) != 0;
    }

    /// <summary>Decodes the legacy DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO.value bitfield.</summary>
    public static void DecodeAdvancedColorInfo(uint value, out bool supported, out bool hdrEnabled)
    {
        supported = (value & 0x01u) != 0;
        hdrEnabled = (value & 0x02u) != 0;
    }

    private static WindowsHdrStatus QueryTarget(TargetRef target)
    {
        var info2 = new DisplayConfigGetAdvancedColorInfo2
        {
            Header = Header(DeviceInfoGetAdvancedColorInfo2, target),
        };
        int status = DisplayConfigGetDeviceInfo(ref info2);
        if (status == 0)
        {
            DecodeAdvancedColorInfo2(info2.Value, out bool supported, out bool enabled);
            return new WindowsHdrStatus(supported, enabled, null);
        }

        var info = new DisplayConfigGetAdvancedColorInfo
        {
            Header = Header(DeviceInfoGetAdvancedColorInfo, target),
        };
        int legacy = DisplayConfigGetDeviceInfo(ref info);
        if (legacy == 0)
        {
            DecodeAdvancedColorInfo(info.Value, out bool supported, out bool enabled);
            return new WindowsHdrStatus(supported, enabled, null);
        }

        return new WindowsHdrStatus(false, false, $"Windows HDR query failed ({Describe(status)}).");
    }

    private static int SetHdrState(TargetRef target, bool enabled)
    {
        var state = new DisplayConfigSetHdrState
        {
            Header = Header(DeviceInfoSetHdrState, target),
            Value = enabled ? 1u : 0u,
        };
        return DisplayConfigSetDeviceInfo(ref state);
    }

    private static int SetLegacyAdvancedColorState(TargetRef target, bool enabled)
    {
        var state = new DisplayConfigSetAdvancedColorState
        {
            Header = Header(DeviceInfoSetAdvancedColorState, target),
            Value = enabled ? 1u : 0u,
        };
        return DisplayConfigSetDeviceInfo(ref state);
    }

    private static DeviceInfoHeader Header(int type, TargetRef target) => new()
    {
        Type = type,
        Size = type switch
        {
            DeviceInfoGetAdvancedColorInfo2 => (uint)Marshal.SizeOf<DisplayConfigGetAdvancedColorInfo2>(),
            DeviceInfoGetAdvancedColorInfo => (uint)Marshal.SizeOf<DisplayConfigGetAdvancedColorInfo>(),
            _ => (uint)Marshal.SizeOf<DisplayConfigSetHdrState>(),
        },
        AdapterId = target.AdapterId,
        Id = target.Id,
    };

    private static string Describe(int status)
    {
        try
        {
            string message = new Win32Exception(status).Message;
            return status == 0 ? "error 0" : $"error {status}: {message}";
        }
        catch
        {
            return $"error {status}";
        }
    }

    private static bool TryGetPrimaryTarget(out TargetRef target, out string? error)
    {
        target = default;
        error = null;

        int status = GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out uint pathCount, out uint modeCount);
        if (status != ErrorSuccess)
        {
            error = $"Could not size the display configuration ({Describe(status)}).";
            return false;
        }

        for (int attempt = 0; attempt < 2; attempt++)
        {
            var paths = new DisplayConfigPathInfo[pathCount];
            var modes = new DisplayConfigModeInfoRaw[modeCount];
            status = QueryDisplayConfig(QdcOnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (status == ErrorInsufficientBuffer && attempt == 0)
            {
                if (GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out pathCount, out modeCount) != ErrorSuccess)
                    break;
                continue;
            }

            if (status != ErrorSuccess)
            {
                error = $"Could not read the display configuration ({Describe(status)}).";
                return false;
            }

            string primaryGdiName = GetPrimaryGdiName();
            TargetRef? first = null;
            for (int i = 0; i < pathCount; i++)
            {
                DisplayConfigPathTargetInfo pathTarget = paths[i].TargetInfo;
                var candidate = new TargetRef(pathTarget.AdapterId, pathTarget.Id);
                first ??= candidate;

                if (primaryGdiName.Length > 0
                    && string.Equals(GetSourceGdiName(paths[i].SourceInfo), primaryGdiName, StringComparison.OrdinalIgnoreCase))
                {
                    target = candidate;
                    return true;
                }
            }

            if (first is TargetRef fallback)
            {
                target = fallback;
                return true;
            }

            error = "No active display was found.";
            return false;
        }

        error ??= "Could not read the display configuration.";
        return false;
    }

    private static string GetSourceGdiName(DisplayConfigPathSourceInfo source)
    {
        var info = new DisplayConfigSourceDeviceName
        {
            Header = new DeviceInfoHeader
            {
                Type = DeviceInfoGetSourceName,
                Size = (uint)Marshal.SizeOf<DisplayConfigSourceDeviceName>(),
                AdapterId = source.AdapterId,
                Id = source.Id,
            },
            ViewGdiDeviceName = string.Empty,
        };
        return DisplayConfigGetDeviceInfo(ref info) == ErrorSuccess ? info.ViewGdiDeviceName : string.Empty;
    }

    private static string GetPrimaryGdiName()
    {
        IntPtr monitor = MonitorFromPoint(new Point32(), MonitorDefaultToPrimary);
        if (monitor == IntPtr.Zero)
            return string.Empty;

        var info = new MonitorInfoEx
        {
            Size = (uint)Marshal.SizeOf<MonitorInfoEx>(),
            DeviceName = string.Empty,
        };
        return GetMonitorInfo(monitor, ref info) ? info.DeviceName ?? string.Empty : string.Empty;
    }

    private readonly record struct TargetRef(Luid AdapterId, uint Id);

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoHeader
    {
        public int Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigGetAdvancedColorInfo
    {
        public DeviceInfoHeader Header;
        public uint Value;
        public uint ColorEncoding;
        public uint BitsPerColorChannel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigGetAdvancedColorInfo2
    {
        public DeviceInfoHeader Header;
        public uint Value;
        public uint ColorEncoding;
        public uint BitsPerColorChannel;
        public uint ActiveColorMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigSetHdrState
    {
        public DeviceInfoHeader Header;
        public uint Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigSetAdvancedColorState
    {
        public DeviceInfoHeader Header;
        public uint Value;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigSourceDeviceName
    {
        public DeviceInfoHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string ViewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigRational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public DisplayConfigRational RefreshRate;
        public uint ScanLineOrdering;
        public int TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathInfo
    {
        public DisplayConfigPathSourceInfo SourceInfo;
        public DisplayConfigPathTargetInfo TargetInfo;
        public uint Flags;
    }

    /// <summary>Opaque 64-byte placeholder for DISPLAYCONFIG_MODE_INFO.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct DisplayConfigModeInfoRaw
    {
        public ulong Reserved0;
        public ulong Reserved1;
        public ulong Reserved2;
        public ulong Reserved3;
        public ulong Reserved4;
        public ulong Reserved5;
        public ulong Reserved6;
        public ulong Reserved7;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public uint Size;
        public Rect32 Monitor;
        public Rect32 Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements,
        [Out] DisplayConfigPathInfo[] pathArray,
        ref uint numModeInfoArrayElements,
        [Out] DisplayConfigModeInfoRaw[] modeInfoArray,
        IntPtr currentTopologyId);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigGetAdvancedColorInfo2 requestPacket);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigGetAdvancedColorInfo requestPacket);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigSourceDeviceName requestPacket);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int DisplayConfigSetDeviceInfo(ref DisplayConfigSetHdrState requestPacket);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int DisplayConfigSetDeviceInfo(ref DisplayConfigSetAdvancedColorState requestPacket);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr MonitorFromPoint(Point32 point, int flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx monitorInfo);
}
