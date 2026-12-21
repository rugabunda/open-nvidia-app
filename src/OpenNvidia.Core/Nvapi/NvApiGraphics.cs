using System.Runtime.InteropServices;
using System.Text;

namespace OpenNvidia.Core.Nvapi;

/// <summary>
/// Direct NVAPI wrappers for the real-time RTX HDR (TrueHDR) and RTX Dynamic
/// Vibrance (DeepDVC) post-processing state. These are the same private NVAPI
/// exports NvBackend uses for the NVIDIA App overlay's live sliders, called
/// through nvapi64.dll by interface id — no NVIDIA App process or backend is
/// required. Return values are raw NVAPI status codes (0 = NVAPI_OK).
/// </summary>
public static class NvApiGraphics
{
    private const uint IdInitialize = 0x0150E828;
    private const uint IdSysSetTrueHdrParams = 1912344562;   // 0x71FC0FF2 (V2 struct 0x3001C)
    private const uint IdSetDeepDvcIntensity = 108572433;    // 0x0678AF11
    private const uint IdDispQueryTrueHdrSupportV2 = 3111209731; // 0xB9714B03
    private const uint IdGetAssociatedNvidiaDisplayHandle = 901943604; // 0x35C29134
    private const uint IdDispGetDisplayIdFromDisplayHandle = 1165352340; // 0x4575DD94

    private static readonly object Gate = new();
    private static bool _initialized;
    private static int _initStatus;
    private static QueryInterfaceDelegate? _query;
    private static InitializeDelegate? _initialize;
    private static SetTrueHdrParamsDelegate? _setTrueHdr;
    private static SetDeepDvcIntensityDelegate? _setDeepDvc;
    private static QueryTrueHdrSupportDelegate? _queryTrueHdrSupport;
    private static GetAssociatedDisplayHandleDelegate? _getAssociatedDisplayHandle;
    private static DispGetDisplayIdDelegate? _getDisplayIdFromHandle;

    /// <summary>Whether nvapi64.dll could be loaded and its entry points resolved.</summary>
    public static bool IsAvailable
    {
        get
        {
            EnsureInitialized();
            return _initialized;
        }
    }

    /// <summary>
    /// Pushes the overlay-path RTX HDR tone settings to a running game process
    /// using the V2 NVAPI struct (version 0x3001C) with the NVIDIA display id of
    /// the monitor showing the game window. Middle grey is clamped to 10..100,
    /// peak to the display's reported range (e.g. 400..1100), contrast and
    /// saturation to -100..100.
    /// </summary>
    public static int ApplyTrueHdr(
        uint processId,
        bool enabled,
        int peakBrightness,
        int middleGrey,
        int contrast,
        int saturation)
    {
        if (!EnsureInitialized() || _setTrueHdr is null)
            return _initStatus != 0 ? _initStatus : unchecked((int)0x8000000B);
        if (processId == 0 || !TryResolveDisplayId(processId, out uint displayId))
            return -5; // NVAPI_INVALID_ARGUMENT

        int minPeak = 400;
        int maxPeak = 2000;
        if (_queryTrueHdrSupport is not null)
        {
            var support = new TrueHdrSupportParams { Version = 0x00040010 };
            if (_queryTrueHdrSupport(displayId, ref support) == 0)
            {
                int low = (int)(support.Range & 0xFFFF);
                int high = (int)((support.Range >> 16) & 0xFFFF);
                if (low > 0 && high > 0 && low <= high)
                {
                    minPeak = low;
                    maxPeak = high;
                }
            }
        }

        var parameters = new TrueHdrParams
        {
            Version = 0x0003001C,
            Enabled = (byte)(enabled ? 1 : 0),
            PeakBrightness = (uint)Math.Clamp(peakBrightness, minPeak, maxPeak),
            MiddleGrey = (byte)Math.Clamp(middleGrey, 10, 100),
            ContrastPlus100 = (byte)(Math.Clamp(contrast, -100, 100) + 100),
            SaturationPlus100 = (byte)(Math.Clamp(saturation, -100, 100) + 100),
            ProcessId = processId,
            DisplayId = (int)displayId,
        };
        return _setTrueHdr(ref parameters);
    }

    /// <summary>
    /// Pushes the RTX Dynamic Vibrance settings to a running game process.
    /// Intensity and saturation are 0..100.
    /// </summary>
    public static int ApplyDeepDvc(uint processId, bool enabled, int intensity, int saturation)
    {
        if (!EnsureInitialized() || _setDeepDvc is null)
            return _initStatus != 0 ? _initStatus : unchecked((int)0x8000000B);
        if (processId == 0)
            return -5; // NVAPI_INVALID_ARGUMENT

        var parameters = new DeepDvcParams
        {
            Version = 0x00030014,
            Intensity = (byte)Math.Clamp(intensity, 0, 100),
            ProcessId = processId,
            Saturation = (byte)Math.Clamp(saturation, 0, 100),
            Enabled = enabled ? 1 : 0,
        };
        return _setDeepDvc(ref parameters);
    }

    /// <summary>
    /// Resolves the NVIDIA display id for the monitor displaying the process's
    /// main window (same path as NvBackend: process window → monitor device name
    /// → associated NVIDIA display handle → display id).
    /// </summary>
    public static bool TryResolveDisplayId(uint processId, out uint displayId)
    {
        displayId = 0;
        if (processId == 0 || !EnsureInitialized())
            return false;

        IntPtr found = IntPtr.Zero;
        IntPtr firstVisible = IntPtr.Zero;
        EnumWindowsProc callback = (hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint windowPid);
            if (windowPid != processId || !IsWindowVisible(hwnd))
                return true;

            if (firstVisible == IntPtr.Zero)
                firstVisible = hwnd;
            var title = new StringBuilder(256);
            if (GetWindowText(hwnd, title, title.Capacity) > 0)
            {
                found = hwnd;
                return false;
            }

            return true;
        };
        EnumWindows(callback, IntPtr.Zero);
        GC.KeepAlive(callback);

        IntPtr window = found != IntPtr.Zero ? found : firstVisible;
        if (window == IntPtr.Zero)
            return false;

        IntPtr monitor = MonitorFromWindow(window, 2); // MONITOR_DEFAULTTONEAREST
        if (monitor == IntPtr.Zero)
            return false;

        var info = new MonitorInfoEx
        {
            Size = (uint)Marshal.SizeOf<MonitorInfoEx>(),
            DeviceName = string.Empty,
        };
        if (!GetMonitorInfoW(monitor, ref info) || string.IsNullOrEmpty(info.DeviceName))
            return false;

        if (_getAssociatedDisplayHandle is null || _getDisplayIdFromHandle is null)
            return false;
        if (_getAssociatedDisplayHandle(info.DeviceName, out IntPtr nvDisplayHandle) != 0
            || nvDisplayHandle == IntPtr.Zero)
            return false;
        if (_getDisplayIdFromHandle(nvDisplayHandle, out uint id) != 0 || id == 0)
            return false;

        displayId = id;
        return true;
    }

    private static bool EnsureInitialized()
    {
        lock (Gate)
        {
            if (_initialized)
                return true;
            if (_query is not null)
                return false;

            try
            {
                nint library = NativeLibrary.Load("nvapi64.dll");
                nint queryAddress = NativeLibrary.GetExport(library, "nvapi_QueryInterface");
                _query = Marshal.GetDelegateForFunctionPointer<QueryInterfaceDelegate>(queryAddress);
                _initialize = Resolve<InitializeDelegate>(IdInitialize);
                _setTrueHdr = Resolve<SetTrueHdrParamsDelegate>(IdSysSetTrueHdrParams);
                _setDeepDvc = Resolve<SetDeepDvcIntensityDelegate>(IdSetDeepDvcIntensity);
                _queryTrueHdrSupport = Resolve<QueryTrueHdrSupportDelegate>(IdDispQueryTrueHdrSupportV2);
                _getAssociatedDisplayHandle = Resolve<GetAssociatedDisplayHandleDelegate>(IdGetAssociatedNvidiaDisplayHandle);
                _getDisplayIdFromHandle = Resolve<DispGetDisplayIdDelegate>(IdDispGetDisplayIdFromDisplayHandle);
                if (_initialize is null || _setTrueHdr is null || _setDeepDvc is null)
                {
                    _initStatus = -3; // NVAPI_NO_IMPLEMENTATION
                    return false;
                }

                _initStatus = _initialize();
                if (_initStatus != 0)
                    return false;
                _initialized = true;
                return true;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                _initStatus = -2; // NVAPI_LIBRARY_NOT_FOUND
                return false;
            }
        }
    }

    private static T? Resolve<T>(uint id) where T : Delegate
    {
        nint address = _query!(id);
        return address == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(address);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrueHdrParams
    {
        public uint Version;
        public byte Enabled;
        public byte Pad0;
        public byte Pad1;
        public byte Pad2;
        public uint PeakBrightness;
        public byte MiddleGrey;
        public byte ContrastPlus100;
        public byte SaturationPlus100;
        public byte Pad3;
        public uint ProcessId;
        public uint Pad4;
        public int DisplayId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrueHdrSupportParams
    {
        public uint Version;
        public uint Flags;
        public uint Range;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeepDvcParams
    {
        public uint Version;
        public byte Intensity;
        public byte Pad0;
        public byte Pad1;
        public byte Pad2;
        public uint ProcessId;
        public byte Saturation;
        public byte Pad3;
        public byte Pad4;
        public byte Pad5;
        public int Enabled;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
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
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint QueryInterfaceDelegate(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InitializeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetTrueHdrParamsDelegate(ref TrueHdrParams parameters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetDeepDvcIntensityDelegate(ref DeepDvcParams parameters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int QueryTrueHdrSupportDelegate(uint displayId, ref TrueHdrSupportParams parameters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private delegate int GetAssociatedDisplayHandleDelegate([MarshalAs(UnmanagedType.LPStr)] string displayName, out IntPtr handle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DispGetDisplayIdDelegate(IntPtr displayHandle, out uint displayId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfoEx info);
}
