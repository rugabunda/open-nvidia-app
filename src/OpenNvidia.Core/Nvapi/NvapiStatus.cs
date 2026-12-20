namespace OpenNvidia.Core.Nvapi;

public static class NvapiStatus
{
    public const int Ok = 0;
    public const int Error = -1;
    public const int LibraryNotFound = -2;
    public const int NoImplementation = -3;
    public const int ApiNotInitialized = -4;
    public const int InvalidArgument = -5;
    public const int NvidiaDeviceNotFound = -6;
    public const int EndEnumeration = -7;
    public const int InvalidHandle = -8;
    public const int IncompatibleStructVersion = -9;
    public const int HandleInvalidated = -10;
    public const int NotSupported = -104;
    public const int InvalidUserPrivilege = -137;
    public const int SettingNotFound = -160;
    public const int ProfileNotFound = -163;
    public const int AccessDenied = -175;

    public static string Describe(int status) => status switch
    {
        Ok => "NVAPI_OK",
        Error => "NVAPI_ERROR",
        LibraryNotFound => "NVAPI_LIBRARY_NOT_FOUND",
        NoImplementation => "NVAPI_NO_IMPLEMENTATION",
        ApiNotInitialized => "NVAPI_API_NOT_INITIALIZED",
        InvalidArgument => "NVAPI_INVALID_ARGUMENT",
        NvidiaDeviceNotFound => "NVAPI_NVIDIA_DEVICE_NOT_FOUND",
        EndEnumeration => "NVAPI_END_ENUMERATION",
        InvalidHandle => "NVAPI_INVALID_HANDLE",
        IncompatibleStructVersion => "NVAPI_INCOMPATIBLE_STRUCT_VERSION",
        HandleInvalidated => "NVAPI_HANDLE_INVALIDATED",
        NotSupported => "NVAPI_NOT_SUPPORTED",
        InvalidUserPrivilege => "NVAPI_INVALID_USER_PRIVILEGE (run elevated)",
        SettingNotFound => "NVAPI_SETTING_NOT_FOUND",
        ProfileNotFound => "NVAPI_PROFILE_NOT_FOUND",
        AccessDenied => "NVAPI_ACCESS_DENIED (run elevated)",
        _ => $"NVAPI status {status}",
    };
}

public sealed class NvapiException : Exception
{
    public NvapiException(string operation, int status)
        : base($"{operation} failed: {NvapiStatus.Describe(status)} ({status})")
    {
        Operation = operation;
        Status = status;
    }

    public string Operation { get; }
    public int Status { get; }
}
