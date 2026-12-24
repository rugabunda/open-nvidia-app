using Microsoft.Win32;

namespace OpenNvidia.Core.Startup;

/// <summary>
/// Per-user "Start with Windows" registration under HKCU Run (no elevation,
/// no service, no machine-wide changes).
/// </summary>
public static class StartupRegistration
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "OpenNvidiaApp";
    public const string StartupArgument = "--startup";

    /// <summary>True when the HKCU Run value exists.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Adds/removes the HKCU Run value pointing at the current executable
    /// (or <paramref name="executablePath"/>), quoted for paths with spaces.
    /// </summary>
    public static void SetEnabled(bool enabled, string? executablePath = null)
    {
        if (!enabled)
        {
            using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            runKey?.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        string path = executablePath ?? Environment.ProcessPath
            ?? throw new InvalidOperationException("Could not determine the application executable path for startup registration.");
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("The application executable path is empty.");

        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath)
            ?? throw new InvalidOperationException("Could not open the per-user Run registry key.");
        key.SetValue(ValueName, BuildCommand(path), RegistryValueKind.String);
    }

    /// <summary>Quotes a path for the Run key and escapes embedded quotes.</summary>
    public static string QuoteExecutable(string executablePath)
        => "\"" + executablePath.Replace("\"", "\\\"") + "\"";

    /// <summary>Run command for the current executable with the Windows-startup marker.</summary>
    public static string BuildCommand(string executablePath)
        => QuoteExecutable(executablePath) + " " + StartupArgument;
}
