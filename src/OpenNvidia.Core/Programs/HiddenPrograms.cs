using System.IO;
using System.Text.Json;

namespace OpenNvidia.Core.Programs;

/// <summary>
/// Programs the user removed from the Games list. Stored per user in
/// %LOCALAPPDATA%\OpenNvidia\hidden-programs.json and keyed by the normalized
/// executable path (or exe + profile when no path was detected), so a re-scan
/// cannot bring a hidden entry back under a different title.
/// </summary>
public static class HiddenPrograms
{
    private static string StorePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OpenNvidia",
        "hidden-programs.json");

    public static string KeyFor(InstalledProgram program)
        => KeyFor(program.Path, program.ExeName, program.ProfileName);

    public static string KeyFor(string? exePath, string exeName, string profileName)
    {
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return "exe:" + exeName.Trim().ToLowerInvariant()
                   + "|profile:" + profileName.Trim().ToLowerInvariant();
        }

        return NormalizePath(exePath);
    }

    private static string NormalizePath(string path)
    {
        var trimmed = path.Trim().Replace('/', '\\');
        try
        {
            return Path.GetFullPath(trimmed).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return trimmed.ToLowerInvariant();
        }
        catch (NotSupportedException)
        {
            return trimmed.ToLowerInvariant();
        }
        catch (PathTooLongException)
        {
            return trimmed.ToLowerInvariant();
        }
    }

    public static HashSet<string> Load()
    {
        try
        {
            if (!File.Exists(StorePath))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var keys = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(StorePath));
            return keys is null
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        }
        catch (IOException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (UnauthorizedAccessException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Persists the hidden set; returns the store path, or empty on failure.</summary>
    public static string Save(IEnumerable<string> keys)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            var ordered = keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToList();
            File.WriteAllText(StorePath, JsonSerializer.Serialize(ordered));
            return StorePath;
        }
        catch (IOException)
        {
            return string.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
