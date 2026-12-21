using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenNvidia.Core.Display;
using OpenNvidia.Core.Nvapi;
using OpenNvidia.Core.Profiles;
using OpenNvidia.Core.Programs;

namespace OpenNvidia.Cli;

internal static partial class Program
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private static int WindowsHdrCommand(Options options)
    {
        string action = options.Positionals.Count > 0
            ? options.Positionals[0].ToLowerInvariant()
            : "status";
        if (action is not ("status" or "on" or "off") || options.Positionals.Count > 1)
        {
            ConsoleUi.Error("usage: nvoc windows-hdr [status|on|off] [--json]");
            return ExitUsage;
        }

        bool json = options.Bool("json");
        WindowsHdrStatus status = action == "status"
            ? WindowsHdr.QueryPrimary()
            : WindowsHdr.SetPrimary(action == "on");

        if (json)
        {
            ConsoleUi.Json(new
            {
                action,
                ok = status.Ok,
                supported = status.Supported,
                enabled = status.Enabled,
                error = status.Error,
            });
        }
        else if (!status.Ok)
        {
            ConsoleUi.Error($"Windows HDR {action} failed: {status.Error}");
        }
        else if (!status.Supported)
        {
            ConsoleUi.Info("Primary display: Windows HDR is not supported.");
        }
        else
        {
            ConsoleUi.Info($"Primary display: Windows HDR is {(status.Enabled ? "on" : "off")}.");
        }

        if (!status.Ok)
            return ExitBlocked;
        if (action != "status" && !status.Supported)
            return ExitBlocked;
        return ExitOk;
    }

    private static int UnlockCommand(Options options)
    {
        string action = options.Positionals.Count > 0
            ? options.Positionals[0].ToLowerInvariant()
            : "status";
        if (action is not ("status" or "on" or "off"))
        {
            ConsoleUi.Error("usage: nvoc unlock [status|on|off] [game-dir] [--json]");
            return ExitUsage;
        }

        string? gameDir = options.Positionals.Count > 1 ? options.Positionals[1] : null;
        if (options.Positionals.Count > 2 || (action is "on" or "off" && string.IsNullOrWhiteSpace(gameDir)))
        {
            ConsoleUi.Error("usage: nvoc unlock [status|on|off] [game-dir] [--json]");
            return ExitUsage;
        }

        if (action is "status" or "on" or "off"
            && gameDir is not null
            && !Directory.Exists(gameDir))
        {
            if (options.Bool("json"))
            {
                ConsoleUi.Json(new { action, ok = false, error = $"Game folder does not exist: {gameDir}" });
            }
            else
            {
                ConsoleUi.Error($"Game folder does not exist: {gameDir}");
            }
            return ExitBlocked;
        }

        GpuComputeInfo gpu = RtxHdrUnlock.DetectGpu();
        RtxHdrUnlockBuild? build = RtxHdrUnlock.FindBuild(gpu.ComputeCapability);
        string? source = RtxHdrUnlock.FindSourceDll(gpu.ComputeCapability);
        bool json = options.Bool("json");

        if (action is "on" or "off")
        {
            RtxHdrUnlockResult result = action == "on"
                ? RtxHdrUnlock.Enable(gameDir!, sourcePath: null, computeCapability: gpu.ComputeCapability)
                : RtxHdrUnlock.Disable(gameDir!);
            string? deployed = RtxHdrUnlock.FindDeployedProxy(gameDir!);

            if (json)
            {
                ConsoleUi.Json(new
                {
                    action,
                    ok = result.Ok,
                    message = result.Message,
                    gpu = gpu.Name,
                    driver = gpu.DriverVersion,
                    computeCapability = gpu.ComputeCapability,
                    build = build?.Label,
                    buildFile = build?.FileName,
                    verifiedDrivers = build?.VerifiedDrivers,
                    sourceAvailable = source is not null,
                    source,
                    gameDirectory = gameDir,
                    deployedProxy = deployed is null ? null : Path.GetFileName(deployed),
                    enabled = deployed is not null,
                });
            }
            else
            {
                PrintUnlockGpu(gpu, build, source);
                ConsoleUi.Info($"Game folder: {gameDir}");
                ConsoleUi.Info($"Proxy: {(deployed is null ? "not deployed" : Path.GetFileName(deployed) + " deployed")}");
                if (result.Ok)
                    ConsoleUi.Info(result.Message);
                else
                    ConsoleUi.Error(result.Message);
            }

            return result.Ok ? ExitOk : ExitBlocked;
        }

        string? deployedStatus = gameDir is null ? null : RtxHdrUnlock.FindDeployedProxy(gameDir);
        if (json)
        {
            ConsoleUi.Json(new
            {
                action,
                ok = true,
                gpu = gpu.Name,
                driver = gpu.DriverVersion,
                computeCapability = gpu.ComputeCapability,
                build = build?.Label,
                buildFile = build?.FileName,
                verifiedDrivers = build?.VerifiedDrivers,
                sourceAvailable = source is not null,
                source,
                gameDirectory = gameDir,
                deployedProxy = deployedStatus is null ? null : Path.GetFileName(deployedStatus),
                enabled = deployedStatus is not null,
            });
        }
        else
        {
            PrintUnlockGpu(gpu, build, source);
            if (gameDir is not null)
            {
                ConsoleUi.Info($"Game folder: {gameDir}");
                ConsoleUi.Info($"Proxy: {(deployedStatus is null ? "not deployed" : Path.GetFileName(deployedStatus) + " deployed")}");
            }
        }

        return ExitOk;
    }

    private static void PrintUnlockGpu(GpuComputeInfo gpu, RtxHdrUnlockBuild? build, string? source)
    {
        string name = string.IsNullOrWhiteSpace(gpu.Name) ? "GPU not detected" : gpu.Name;
        string sm = string.IsNullOrWhiteSpace(gpu.ComputeCapability) ? "unknown SM" : "SM " + gpu.ComputeCapability;
        string driver = string.IsNullOrWhiteSpace(gpu.DriverVersion) ? "driver unknown" : "driver " + gpu.DriverVersion;
        ConsoleUi.Info($"GPU: {name} | {sm} | {driver}");
        if (build is null)
            ConsoleUi.Info("Build: no verified RtxHdrUnlock build for this compute capability (bundled: SM 8.6 RTX 30-series, SM 8.9 RTX 40-series).");
        else
            ConsoleUi.Info($"Build: {build.Label} ({build.VerifiedDrivers}); expected {build.FileName}");
        ConsoleUi.Info(source is null
            ? "Proxy source: not found (bundle DLL beside nvoc.exe, set NVOC_RTX_HDR_UNLOCK_DLL, or copy to %LOCALAPPDATA%\\OpenNvidia\\)."
            : $"Proxy source: {source}");
    }

    private static bool TryResolveLiveTarget(
        DrsSession session,
        string profileName,
        Options options,
        out uint processId,
        out string label,
        out string error)
    {
        processId = 0;
        label = string.Empty;
        error = string.Empty;

        if (options.Has("pid"))
        {
            string? pidText = options.Value("pid");
            if (string.IsNullOrWhiteSpace(pidText) || !uint.TryParse(pidText, out processId) || processId == 0)
            {
                error = "--pid must be a positive process id.";
                return false;
            }

            try
            {
                using Process process = Process.GetProcessById((int)processId);
                label = $"{process.ProcessName} (PID {processId})";
                return true;
            }
            catch (ArgumentException)
            {
                error = $"No running process with PID {processId}.";
                return false;
            }
            catch (InvalidOperationException)
            {
                error = $"No running process with PID {processId}.";
                return false;
            }
        }

        var scan = ProgramScanner.Detect(session, extraRoots: null, includeBroad: false);
        var candidates = scan.Programs
            .Where(program => string.Equals(program.ProfileName, profileName, StringComparison.OrdinalIgnoreCase)
                              && !string.IsNullOrWhiteSpace(program.ExeName))
            .ToList();
        if (candidates.Count == 0)
        {
            error = $"No scanned game maps to profile '{profileName}'. Pass --pid N to target a specific process.";
            return false;
        }

        uint foregroundPid = 0;
        IntPtr foreground = GetForegroundWindow();
        if (foreground != IntPtr.Zero)
            GetWindowThreadProcessId(foreground, out foregroundPid);

        bool bestForeground = false;
        DateTime bestStarted = DateTime.MinValue;
        string bestTitle = string.Empty;
        foreach (Process process in Process.GetProcesses())
        {
            try
            {
                string exeName = process.ProcessName + ".exe";
                InstalledProgram? match = candidates.FirstOrDefault(program =>
                    string.Equals(program.ExeName, exeName, StringComparison.OrdinalIgnoreCase));
                if (match is null)
                    continue;

                string? fileName = null;
                try
                {
                    fileName = process.MainModule?.FileName;
                }
                catch
                {
                    // Protected/elevated process: fall back to executable-name matching.
                }

                if (!string.IsNullOrWhiteSpace(match.Path) && !string.IsNullOrWhiteSpace(fileName)
                    && !string.Equals(Path.GetFullPath(match.Path), Path.GetFullPath(fileName), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                DateTime started;
                try
                {
                    started = process.StartTime;
                }
                catch
                {
                    started = DateTime.MinValue;
                }

                bool isForeground = foregroundPid != 0 && (uint)process.Id == foregroundPid;
                if (processId == 0
                    || (isForeground && !bestForeground)
                    || (isForeground == bestForeground && started > bestStarted))
                {
                    processId = (uint)process.Id;
                    bestTitle = match.Title;
                    bestForeground = isForeground;
                    bestStarted = started;
                }
            }
            catch
            {
                // Skip processes that exited or cannot be inspected.
            }
            finally
            {
                process.Dispose();
            }
        }

        if (processId == 0)
        {
            error = $"Profile '{profileName}' is not running. Pass --pid N to target a specific process.";
            return false;
        }

        label = $"{bestTitle} (PID {processId})";
        return true;
    }

    private static int ApplyLiveHdr(
        DrsSession session,
        string profileName,
        Options options,
        bool enabled,
        int peak,
        int middleGrey,
        int contrast,
        int saturation)
    {
        if (!TryResolveLiveTarget(session, profileName, options, out uint processId, out string label, out string error))
        {
            ConsoleUi.Error(error);
            return ExitBlocked;
        }

        if (enabled)
        {
            WindowsHdrStatus windowsHdr = WindowsHdr.QueryPrimary();
            if (!windowsHdr.Ok)
            {
                ConsoleUi.Error($"Could not query Windows HDR: {windowsHdr.Error}");
                return ExitBlocked;
            }
            if (!windowsHdr.Supported)
            {
                ConsoleUi.Error("Live RTX HDR requires Windows HDR, which is not supported on the primary display.");
                return ExitBlocked;
            }
            if (!windowsHdr.Enabled)
            {
                ConsoleUi.Error("Live RTX HDR requires Windows HDR to be on. Run 'nvoc windows-hdr on' (or press Win + Alt + B) and retry.");
                return ExitBlocked;
            }
        }

        int status = NvApiGraphics.ApplyTrueHdr(processId, enabled, peak, middleGrey, contrast, saturation);
        if (status != 0)
        {
            ConsoleUi.Error($"Live RTX HDR {(enabled ? "on" : "off")} failed in {label}: NVAPI status {status}.");
            return ExitNvapi;
        }

        ConsoleUi.Info(enabled
            ? $"Live RTX HDR on in {label}: peak {peak} nits, middle grey {middleGrey}, contrast {contrast:+0;-0;0}, saturation {saturation:+0;-0;0}."
            : $"Live RTX HDR off in {label}.");
        return ExitOk;
    }

    private static int ApplyLiveDv(
        DrsSession session,
        string profileName,
        Options options,
        bool enabled,
        int intensity,
        int saturation)
    {
        if (!TryResolveLiveTarget(session, profileName, options, out uint processId, out string label, out string error))
        {
            ConsoleUi.Error(error);
            return ExitBlocked;
        }

        int status = NvApiGraphics.ApplyDeepDvc(processId, enabled, intensity, saturation);
        if (status != 0)
        {
            ConsoleUi.Error($"Live RTX Dynamic Vibrance {(enabled ? "on" : "off")} failed in {label}: NVAPI status {status}.");
            return ExitNvapi;
        }

        ConsoleUi.Info(enabled
            ? $"Live RTX Dynamic Vibrance on in {label}: intensity {intensity}%, saturation {saturation}%."
            : $"Live RTX Dynamic Vibrance off in {label}.");
        return ExitOk;
    }
}
