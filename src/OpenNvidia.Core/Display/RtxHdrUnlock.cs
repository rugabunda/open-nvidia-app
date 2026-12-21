using System.Diagnostics;
using System.Text;

namespace OpenNvidia.Core.Display;

public readonly record struct RtxHdrUnlockResult(bool Ok, string? FileName, string Message);

/// <summary>One verified RtxHdrUnlock proxy build bundled with the app.</summary>
public sealed record RtxHdrUnlockBuild(
    string ComputeCapability,
    string FileName,
    string Label,
    string VerifiedDrivers);

/// <summary>Detected NVIDIA GPU / driver / compute capability (via nvidia-smi).</summary>
public sealed record GpuComputeInfo(string? Name, string? DriverVersion, string? ComputeCapability);

/// <summary>
/// Manages the optional RtxHdrUnlock proxy DLL (GPL-3.0 external project) that
/// raises the stock 1000-nit ceiling of NVIDIA's RTX HDR CUDA kernel to 2000
/// nits when loaded by a game. The app never modifies system driver files; it
/// only drops/removes the proxy in the selected game's executable folder.
/// </summary>
public static class RtxHdrUnlock
{
    /// <summary>Verified per-architecture builds bundled under RtxHdrUnlock-smNN.dll.</summary>
    public static IReadOnlyList<RtxHdrUnlockBuild> Builds { get; } = new[]
    {
        new RtxHdrUnlockBuild(
            "8.6",
            "RtxHdrUnlock-sm86.dll",
            "SM 8.6 build (RTX 30-series)",
            "confirmed on RTX 3080 Ti, driver 621.47"),
        new RtxHdrUnlockBuild(
            "8.9",
            "RtxHdrUnlock-sm89.dll",
            "upstream v0.0.2 Ada build (SM 8.9)",
            "verified drivers 616.92, 617.42, 621.01, 621.14, 635.05"),
    };

    /// <summary>Proxy names in the order recommended by RtxHdrUnlock.</summary>
    public static IReadOnlyList<string> ProxyFileNames { get; } = new[]
    {
        "dxgi.dll",
        "winmm.dll",
        "version.dll",
        "winhttp.dll",
    };

    private static readonly byte[] MarkerAscii = Encoding.ASCII.GetBytes("DLL_LOADED");
    private static readonly byte[] MarkerNameAscii = Encoding.ASCII.GetBytes("RtxHdrUnlock");

    public static RtxHdrUnlockBuild? FindBuild(string? computeCapability)
    {
        if (string.IsNullOrWhiteSpace(computeCapability))
            return null;
        string normalized = computeCapability.Trim();
        return Builds.FirstOrDefault(build =>
            string.Equals(build.ComputeCapability, normalized, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Queries nvidia-smi for the first GPU's name, driver version and compute capability.</summary>
    public static GpuComputeInfo DetectGpu()
    {
        try
        {
            var startInfo = new ProcessStartInfo("nvidia-smi")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("--query-gpu=name,driver_version,compute_cap");
            startInfo.ArgumentList.Add("--format=csv,noheader");

            using Process? process = Process.Start(startInfo);
            if (process is null)
                return new GpuComputeInfo(null, null, null);

            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(2000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }

                return new GpuComputeInfo(null, null, null);
            }

            if (process.ExitCode != 0)
                return new GpuComputeInfo(null, null, null);

            string? line = output
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(item => item.Trim())
                .FirstOrDefault(item => item.Length > 0);
            if (line is null)
                return new GpuComputeInfo(null, null, null);

            string[] parts = line.Split(',');
            string? name = parts.Length > 0 && parts[0].Trim() is { Length: > 0 } gpuName ? gpuName : null;
            string? driver = parts.Length > 1 && parts[1].Trim() is { Length: > 0 } driverVersion ? driverVersion : null;
            string? capability = parts.Length > 2 && parts[2].Trim() is { Length: > 0 } computeCapability ? computeCapability : null;
            return new GpuComputeInfo(name, driver, capability);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return new GpuComputeInfo(null, null, null);
        }
    }

    /// <summary>
    /// Finds the bundled/installed proxy build for a compute capability (or the
    /// legacy generic RtxHdrUnlock.dll when <paramref name="computeCapability"/>
    /// is null), or a path supplied via NVOC_RTX_HDR_UNLOCK_DLL.
    /// </summary>
    public static string? FindSourceDll(string? computeCapability = null)
    {
        var candidates = new List<string>();
        string? overridePath = Environment.GetEnvironmentVariable("NVOC_RTX_HDR_UNLOCK_DLL");
        if (!string.IsNullOrWhiteSpace(overridePath))
            candidates.Add(overridePath);

        string legacyName = "RtxHdrUnlock.dll";
        string localDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OpenNvidia");
        string localUnlockDir = Path.Combine(localDir, "unlock");

        string? fileName;
        if (string.IsNullOrWhiteSpace(computeCapability))
        {
            fileName = legacyName;
        }
        else
        {
            RtxHdrUnlockBuild? build = FindBuild(computeCapability);
            if (build is null)
                return null;
            fileName = build.FileName;
        }

        if (fileName != legacyName)
        {
            candidates.Add(Path.Combine(AppContext.BaseDirectory, fileName));
            candidates.Add(Path.Combine(localDir, fileName));
            candidates.Add(Path.Combine(localUnlockDir, fileName));
        }

        if (string.IsNullOrWhiteSpace(computeCapability) || string.Equals(computeCapability.Trim(), "8.6", StringComparison.Ordinal))
        {
            // Backward-compatible local placement used before per-architecture builds were bundled.
            candidates.Add(Path.Combine(AppContext.BaseDirectory, legacyName));
            candidates.Add(Path.Combine(localDir, legacyName));
            candidates.Add(Path.Combine(localUnlockDir, legacyName));
        }

        foreach (string candidate in candidates)
        {
            try
            {
                string full = Path.GetFullPath(candidate);
                if (File.Exists(full) && IsProxyFile(full))
                    return full;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (ArgumentException)
            {
            }
        }

        return null;
    }

    /// <summary>
    /// Best-effort probe for a RtxHdrUnlock proxy: a reasonably large PE file
    /// carrying the proxy's marker strings (works across proxy builds).
    /// </summary>
    public static bool IsProxyFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 100_000)
                return false;
            byte[] data = File.ReadAllBytes(path);
            if (IndexOf(data, MarkerAscii) < 0)
                return false;
            if (IndexOf(data, MarkerNameAscii) >= 0)
                return true;
            return IndexOf(data, Encoding.Unicode.GetBytes("RtxHdrUnlock")) >= 0;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static string? FindDeployedProxy(string gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
            return null;
        foreach (string name in ProxyFileNames)
        {
            string path = Path.Combine(gameDirectory, name);
            if (File.Exists(path) && IsProxyFile(path))
                return path;
        }

        return null;
    }

    public static bool IsEnabled(string gameDirectory) => FindDeployedProxy(gameDirectory) is not null;

    /// <summary>
    /// Copies the proxy DLL matching <paramref name="computeCapability"/> into
    /// <paramref name="gameDirectory"/> using the first free proxy name (never
    /// overwriting an existing game/third-party DLL).
    /// </summary>
    public static RtxHdrUnlockResult Enable(
        string gameDirectory,
        string? sourcePath = null,
        string? computeCapability = null)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
            return new RtxHdrUnlockResult(false, null, "The selected game folder does not exist.");

        string? existing = FindDeployedProxy(gameDirectory);
        if (existing is not null)
            return new RtxHdrUnlockResult(true, Path.GetFileName(existing),
                $"RtxHdrUnlock proxy is already deployed as {Path.GetFileName(existing)}.");

        string? source = sourcePath ?? FindSourceDll(computeCapability);
        if (string.IsNullOrWhiteSpace(source) || !File.Exists(source) || !IsProxyFile(source))
        {
            RtxHdrUnlockBuild? build = FindBuild(computeCapability);
            string detail = build is not null
                ? $"Expected bundled {build.FileName} ({build.Label}) next to nvoc.exe / nvoc-gui.exe, or a local copy in %LOCALAPPDATA%\\OpenNvidia\\."
                : $"No verified build exists for compute capability {computeCapability ?? "unknown"} yet (currently SM 8.6 RTX 30-series and SM 8.9 RTX 40-series Ada).";
            return new RtxHdrUnlockResult(false, null,
                "RtxHdrUnlock.dll was not found. " + detail +
                " You can also set NVOC_RTX_HDR_UNLOCK_DLL. Source/build: https://github.com/JeanueOW/rtx-hdr-unlock (GPL-3.0).");
        }

        string? destination = null;
        string? fileName = null;
        foreach (string name in ProxyFileNames)
        {
            string candidate = Path.Combine(gameDirectory, name);
            if (!File.Exists(candidate))
            {
                destination = candidate;
                fileName = name;
                break;
            }
        }

        if (destination is null || fileName is null)
        {
            return new RtxHdrUnlockResult(false, null,
                "All candidate proxy names already exist in the game folder (" +
                string.Join(", ", ProxyFileNames) + "). Remove one or use a different proxy host.");
        }

        try
        {
            File.Copy(source, destination, overwrite: false);
            if (!File.Exists(destination) || !IsProxyFile(destination))
            {
                try
                {
                    File.Delete(destination);
                }
                catch
                {
                }
                return new RtxHdrUnlockResult(false, null, "The proxy copy failed verification.");
            }

            return new RtxHdrUnlockResult(true, fileName,
                $"Deployed RtxHdrUnlock proxy as {fileName} in {gameDirectory}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new RtxHdrUnlockResult(false, null, $"Could not deploy {fileName}: {ex.Message}");
        }
    }

    /// <summary>Removes the RtxHdrUnlock proxy previously deployed in the game folder.</summary>
    public static RtxHdrUnlockResult Disable(string gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
            return new RtxHdrUnlockResult(false, null, "The selected game folder does not exist.");

        string? deployed = FindDeployedProxy(gameDirectory);
        if (deployed is null)
            return new RtxHdrUnlockResult(true, null, "No RtxHdrUnlock proxy was deployed.");

        string fileName = Path.GetFileName(deployed);
        try
        {
            File.Delete(deployed);
            if (File.Exists(deployed))
                return new RtxHdrUnlockResult(false, fileName, $"Could not remove {fileName}.");
            return new RtxHdrUnlockResult(true, fileName, $"Removed RtxHdrUnlock proxy {fileName} from {gameDirectory}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RtxHdrUnlockResult(false, fileName, $"Could not remove {fileName}: {ex.Message}");
        }
    }

    private static int IndexOf(byte[] data, byte[] pattern)
    {
        if (pattern.Length == 0)
            return 0;
        int first = pattern[0];
        int limit = data.Length - pattern.Length;
        for (int i = 0; i <= limit; i++)
        {
            if (data[i] != first)
                continue;
            int j = 1;
            while (j < pattern.Length && data[i + j] == pattern[j])
                j++;
            if (j == pattern.Length)
                return i;
        }

        return -1;
    }
}
