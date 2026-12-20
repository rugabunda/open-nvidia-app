using System.Runtime.InteropServices;
using System.Security.Principal;

namespace OpenNvidia.Core.Safety;

public enum ForegroundState
{
    Unknown = 0,
    NotPresent = 1,
    Busy = 2,
    RunningD3dFullscreen = 3,
    PresentationMode = 4,
    AcceptsNotifications = 5,
    QuietTime = 6,
    App = 7,
}

public static class GameStateGuard
{
    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    public static bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public static ForegroundState QueryForegroundState()
    {
        try
        {
            return SHQueryUserNotificationState(out var state) == 0
                ? (ForegroundState)state
                : ForegroundState.Unknown;
        }
        catch
        {
            return ForegroundState.Unknown;
        }
    }

    /// <summary>
    /// Conservative gate: refuses when Windows reports a fullscreen D3D app or
    /// presentation mode. It cannot detect borderless-windowed games, so callers
    /// should still avoid writes while playing.
    /// </summary>
    public static (bool Blocked, ForegroundState State) CheckCanWrite()
    {
        var state = QueryForegroundState();
        var blocked = state is ForegroundState.RunningD3dFullscreen or ForegroundState.PresentationMode;
        return (blocked, state);
    }
}
