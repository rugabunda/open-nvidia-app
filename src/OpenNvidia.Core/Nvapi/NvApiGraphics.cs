using System.Runtime.InteropServices;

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
    private const uint IdSysSetTrueHdrParams = 1912344562;   // 0x71FC0FF2
    private const uint IdSetDeepDvcIntensity = 108572433;    // 0x0678AF11

    private static readonly object Gate = new();
    private static bool _initialized;
    private static int _initStatus;
    private static QueryInterfaceDelegate? _query;
    private static InitializeDelegate? _initialize;
    private static SetTrueHdrParamsDelegate? _setTrueHdr;
    private static SetDeepDvcIntensityDelegate? _setDeepDvc;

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
    /// Pushes the overlay-path RTX HDR tone settings to a running game process.
    /// Middle grey is clamped to 10..100 (the driver rejects values outside that
    /// range); contrast is -100..100 and saturation -100..100. Peak is 400..2000.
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
        if (processId == 0)
            return -5; // NVAPI_INVALID_ARGUMENT

        var parameters = new TrueHdrParams
        {
            Version = 0x00010014,
            Enabled = (byte)(enabled ? 1 : 0),
            PeakBrightness = (uint)Math.Clamp(peakBrightness, 400, 2000),
            MiddleGrey = (byte)Math.Clamp(middleGrey, 10, 100),
            ContrastPlus100 = (byte)(Math.Clamp(contrast, -100, 100) + 100),
            SaturationPlus100 = (byte)(Math.Clamp(saturation, -100, 100) + 100),
            ProcessId = processId,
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

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint QueryInterfaceDelegate(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InitializeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetTrueHdrParamsDelegate(ref TrueHdrParams parameters);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetDeepDvcIntensityDelegate(ref DeepDvcParams parameters);
}
