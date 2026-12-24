using System.ComponentModel;
using System.Diagnostics;

namespace OpenNvidia.Core.Drivers;

/// <summary>
/// Elevated <c>nvidia-smi -r</c> driver reset command. Elevation is requested
/// through ShellExecute with the runas verb; Windows reports Win32 error 1223
/// when the user cancels the UAC prompt.
/// </summary>
public static class NvidiaDriverRestart
{
    public const string FileName = "nvidia-smi";
    public const string Arguments = "-r";
    public const int UserCancelledErrorCode = 1223;

    /// <summary>Builds the elevated nvidia-smi driver reset launch command.</summary>
    public static ProcessStartInfo CreateStartInfo() => new()
    {
        FileName = FileName,
        Arguments = Arguments,
        UseShellExecute = true,
        Verb = "runas",
    };

    /// <summary>True when the exception is the UAC prompt being cancelled.</summary>
    public static bool IsUserCancelled(Exception exception)
        => exception is Win32Exception { NativeErrorCode: UserCancelledErrorCode };
}
