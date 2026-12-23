using System.ComponentModel;
using System.Diagnostics;

namespace OpenNvidia.Core.NvCamera;

/// <summary>
/// Opt-in takeover of the official NVIDIA Overlay's <c>Ansel:NvCameraControl</c>
/// MessageBus identity. The overlay host owns that address while it runs;
/// stopping every <c>NVIDIA Overlay.exe</c> frees it for roughly 2-3 seconds
/// before NvContainerLocalSystem respawns the host, so the join is retried
/// immediately until the broadcaster accepts it. The overlay host is only
/// stopped temporarily for the duration of this claim; releasing the returned
/// session lets the respawned host reclaim the address on a later retry.
/// </summary>
public static class NvCameraOverlayClaim
{
    /// <summary>Image name (without .exe) of the official overlay host processes.</summary>
    public const string OverlayProcessName = "NVIDIA Overlay";

    /// <summary>True when any official NVIDIA Overlay host process is running.</summary>
    public static bool HasRunningOverlay() => CountRunningOverlayProcesses() > 0;

    private static int CountRunningOverlayProcesses()
    {
        Process[] processes = Process.GetProcessesByName(OverlayProcessName);
        int count = processes.Length;
        foreach (Process process in processes)
            process.Dispose();
        return count;
    }

    /// <summary>
    /// Stops every running <c>NVIDIA Overlay.exe</c> host so the broadcaster
    /// releases <c>Ansel:NvCameraControl</c>, then waits briefly until they exit.
    /// Returns the number of processes killed. Never throws for an individual
    /// process that already exited or cannot be stopped.
    /// </summary>
    public static int StopOverlayHosts()
    {
        Process[] processes = Process.GetProcessesByName(OverlayProcessName);
        int killed = 0;
        foreach (Process process in processes)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    killed++;
                }
            }
            catch (InvalidOperationException)
            {
                // Exited between enumeration and kill.
            }
            catch (Win32Exception)
            {
                // Access denied or already terminating; the retry loop reports the failure.
            }
            catch (NotSupportedException)
            {
                // Should not happen for a local Win32 process.
            }
            finally
            {
                process.Dispose();
            }
        }

        var wait = Stopwatch.StartNew();
        while (wait.Elapsed < TimeSpan.FromSeconds(2) && CountRunningOverlayProcesses() > 0)
            Thread.Sleep(25);
        return killed;
    }

    /// <summary>
    /// Stops the official overlay hosts and joins MessageBus as
    /// <c>Ansel:NvCameraControl</c> inside the respawn window. Throws
    /// <see cref="TimeoutException"/> if no overlay was running or the join
    /// could not be claimed in time.
    /// </summary>
    public static async Task<NvCameraSession> StopOverlayAndConnectAsync(
        TimeSpan? retryWindow = null,
        TimeSpan? attemptTimeout = null,
        CancellationToken cancellationToken = default)
    {
        if (!HasRunningOverlay())
            throw new TimeoutException("NVIDIA Overlay is not running, so there is no overlay address to claim.");

        StopOverlayHosts();

        // Give the broadcaster a moment to process the dropped connections.
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);

        TimeSpan window = retryWindow ?? TimeSpan.FromSeconds(4);
        TimeSpan perAttempt = attemptTimeout ?? TimeSpan.FromMilliseconds(500);
        var elapsed = Stopwatch.StartNew();
        Exception? last = null;

        while (elapsed.Elapsed < window)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return NvCameraSession.Connect(joinTimeout: perAttempt);
            }
            catch (TimeoutException ex)
            {
                last = ex;
                await Task.Delay(75, cancellationToken).ConfigureAwait(false);
            }
        }

        throw new TimeoutException(
            $"NVIDIA Overlay was stopped, but Ansel:NvCameraControl could not be claimed within {window.TotalSeconds:0.#}s.",
            last);
    }
}
