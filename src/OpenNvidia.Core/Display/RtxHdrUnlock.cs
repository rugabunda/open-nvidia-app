using System.Security.Cryptography;
using System.Text;

namespace OpenNvidia.Core.Display;

public readonly record struct RtxHdrUnlockResult(bool Ok, string? FileName, string Message);

/// <summary>
/// Manages the optional RtxHdrUnlock proxy DLL (GPL-3.0 external project) that
/// raises the stock 1000-nit ceiling of NVIDIA's RTX HDR CUDA kernel to 2000
/// nits when loaded by a game. The app never modifies system driver files; it
/// only drops/removes the proxy in the selected game's executable folder.
/// </summary>
public static class RtxHdrUnlock
{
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

    public static string? FindSourceDll()
    {
        var candidates = new List<string>();
        string? overridePath = Environment.GetEnvironmentVariable("NVOC_RTX_HDR_UNLOCK_DLL");
        if (!string.IsNullOrWhiteSpace(overridePath))
            candidates.Add(overridePath);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "RtxHdrUnlock.dll"));
        candidates.Add(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OpenNvidia",
            "RtxHdrUnlock.dll"));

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
    /// Copies the proxy DLL into <paramref name="gameDirectory"/> using the first
    /// free proxy name (never overwriting an existing game/third-party DLL).
    /// </summary>
    public static RtxHdrUnlockResult Enable(string gameDirectory, string? sourcePath = null)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
            return new RtxHdrUnlockResult(false, null, "The selected game folder does not exist.");

        string? existing = FindDeployedProxy(gameDirectory);
        if (existing is not null)
            return new RtxHdrUnlockResult(true, Path.GetFileName(existing),
                $"RtxHdrUnlock proxy is already deployed as {Path.GetFileName(existing)}.");

        string? source = sourcePath ?? FindSourceDll();
        if (string.IsNullOrWhiteSpace(source) || !File.Exists(source) || !IsProxyFile(source))
        {
            return new RtxHdrUnlockResult(false, null,
                "RtxHdrUnlock.dll was not found. Place it next to nvoc-gui.exe or in " +
                @"%LOCALAPPDATA%\OpenNvidia\RtxHdrUnlock.dll (or set NVOC_RTX_HDR_UNLOCK_DLL). " +
                "Source/build: https://github.com/JeanueOW/rtx-hdr-unlock (GPL-3.0).");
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
