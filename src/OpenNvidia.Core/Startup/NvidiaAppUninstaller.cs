using System.Diagnostics;
using Microsoft.Win32;

namespace OpenNvidia.Core.Startup;

/// <summary>One installed NVIDIA App entry from Windows' uninstall registry.</summary>
public sealed record NvidiaAppInstall(
    string DisplayName,
    string? DisplayVersion,
    string UninstallString);

/// <summary>
/// Finds the official NVIDIA App uninstall entry and builds the elevated
/// uninstaller launch command from it. Never removes anything itself; the
/// vendor uninstaller and its UI own the actual removal.
/// </summary>
public static class NvidiaAppUninstaller
{
    public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>
    /// Returns the registered NVIDIA App uninstall entry (HKLM/HKCU, 64- and
    /// 32-bit views), or null when the app is not installed.
    /// </summary>
    public static NvidiaAppInstall? FindInstalled()
    {
        (RegistryHive Hive, RegistryView View)[] views =
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Registry64),
            (RegistryHive.CurrentUser, RegistryView.Registry32),
        };

        foreach ((RegistryHive hive, RegistryView view) in views)
        {
            try
            {
                using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? uninstall = baseKey.OpenSubKey(UninstallKeyPath, writable: false);
                if (uninstall is null)
                    continue;

                foreach (string subKeyName in uninstall.GetSubKeyNames())
                {
                    try
                    {
                        using RegistryKey? entry = uninstall.OpenSubKey(subKeyName, writable: false);
                        string? name = entry?.GetValue("DisplayName") as string;
                        if (!IsNvidiaAppDisplayName(name))
                            continue;
                        string? uninstallString = entry?.GetValue("UninstallString") as string;
                        if (string.IsNullOrWhiteSpace(uninstallString))
                            continue;
                        string? version = entry?.GetValue("DisplayVersion") as string;
                        return new NvidiaAppInstall(
                            name!.Trim(),
                            string.IsNullOrWhiteSpace(version) ? null : version.Trim(),
                            uninstallString.Trim());
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                    {
                        // Skip entries that cannot be read.
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or PlatformNotSupportedException)
            {
                // Registry view/hive unavailable on this system.
            }
        }

        return null;
    }

    /// <summary>
    /// Matches the official NVIDIA App uninstall entry ("NVIDIA App" or
    /// "NVIDIA App &lt;version&gt;") while excluding components such as
    /// "NVIDIA App driver settings".
    /// </summary>
    public static bool IsNvidiaAppDisplayName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;
        string name = displayName.Trim();
        const string prefix = "NVIDIA App";
        if (name.Equals(prefix, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!name.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase))
            return false;
        string rest = name[(prefix.Length + 1)..].TrimStart();
        return rest.Length > 0 && char.IsDigit(rest[0]);
    }

    /// <summary>
    /// Splits a registry <c>UninstallString</c> into executable and arguments.
    /// Handles quoted executable paths and unquoted paths ending at ".exe".
    /// </summary>
    public static (string FileName, string Arguments) ParseUninstallCommand(string uninstallString)
    {
        string command = (uninstallString ?? string.Empty).Trim();
        if (command.Length == 0)
            throw new ArgumentException("UninstallString is empty.", nameof(uninstallString));

        if (command[0] == '"')
        {
            int closing = command.IndexOf('"', 1);
            if (closing < 0)
                throw new FormatException("UninstallString has an unterminated quoted executable path.");
            string file = command[1..closing];
            if (file.Length == 0)
                throw new FormatException("UninstallString has an empty executable path.");
            return (file, command[(closing + 1)..].Trim());
        }

        int exeEnd = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeEnd >= 0)
        {
            int end = exeEnd + 4;
            return (command[..end], command[end..].Trim());
        }

        int space = command.IndexOf(' ');
        return space < 0
            ? (command, string.Empty)
            : (command[..space], command[(space + 1)..].Trim());
    }

    /// <summary>Builds an elevated shell launch of the registered vendor uninstaller.</summary>
    public static ProcessStartInfo CreateUninstallStartInfo(NvidiaAppInstall install)
    {
        ArgumentNullException.ThrowIfNull(install);
        (string fileName, string arguments) = ParseUninstallCommand(install.UninstallString);
        return new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
        };
    }
}
