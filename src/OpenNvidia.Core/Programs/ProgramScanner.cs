using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using OpenNvidia.Core.Profiles;

namespace OpenNvidia.Core.Programs;

/// <summary>
/// One program found on this PC that the driver already has a profile for.
/// </summary>
public sealed record InstalledProgram(
    string Title,
    string ExeName,
    string? Path,
    string ProfileName,
    bool IsPredefinedProfile,
    string Launcher,
    bool IsStrongMatch,
    string Source,
    string? SourceTitle)
{
    public string Subtitle => string.IsNullOrWhiteSpace(Launcher)
        ? $"{ExeName} · {ProfileName} · {Source}"
        : $"{ExeName} · {ProfileName} · {Source} · via {Launcher}";
}

/// <summary>
/// A folder to scan, with the depth limit and where it came from.
/// </summary>
public sealed record ScanRoot(string Path, int Depth, string Source, string? Title = null);

public sealed record ScannedExecutable(string Name, string Path, string Source, string? Title, string Root);

public sealed record InstalledApplication(string? DisplayName, string InstallLocation);

public sealed record ProgramScan(
    IReadOnlyList<InstalledProgram> Programs,
    int ScannedExecutables,
    IReadOnlyList<string> Roots,
    IReadOnlyDictionary<string, int> ScannedBySource);

/// <summary>
/// Offline program detection for the Games tab.
///
/// The root list mirrors what the NVIDIA App's own scanner does
/// (NvBackend64.dll, ApplicationSearchPathsStorage.cpp): launcher-specific
/// discovery first — Steam libraries, Epic manifests, EA/Origin and Ubisoft/GOG
/// registry entries — then installed programs from the uninstall registry, and
/// only on request a broad Program Files sweep. Every executable is then matched
/// against the driver with NvAPI_DRS_FindApplicationByName, the same lookup the
/// NVIDIA App performs through Nvapp.Nvcplplugin.GetProfileNameFromExe.
///
/// NVIDIA decides what counts as a game with a fingerprint database
/// (ApplicationOntology/fingerprint.db) plus cloud metadata; that data is not
/// redistributable, so this scanner uses a folder-name overlap heuristic and
/// reports it per entry instead.
/// </summary>
public static class ProgramScanner
{
    private static readonly Regex SteamLibraryPattern = new("\"path\"\\s*\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex SteamBaseInstallFolderPattern = new("\"BaseInstallFolder\"\\s*\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex SteamManifestNamePattern = new("\"name\"\\s*\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex SteamManifestInstallDirPattern = new("\"installdir\"\\s*\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex OriginDownloadDirPattern = new("DownloadInPlaceDir[^>]*>([^<]+)<", RegexOptions.Compiled);
    private static readonly Regex UbisoftInstallPathPattern = new("game_installation_path:\\s*\"?([^\"\\r\\n]+)\"?", RegexOptions.Compiled);
    private static readonly Regex TokenPattern = new("[A-Za-z0-9]{3,}", RegexOptions.Compiled);

    private static readonly HashSet<string> StopTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "game", "games", "launcher", "client", "setup", "installer", "editor", "demo", "beta", "test",
        "tools", "tool", "utility", "update", "updater", "service", "runtime", "redistributable",
        "driver", "drivers", "app", "apps", "software", "windows", "microsoft", "nvidia", "steam",
        "epic", "origin", "ubisoft", "gog", "xbox", "riot", "the", "and", "for", "with", "pro",
        "plus", "free", "trial", "patch", "pack", "data", "common", "files", "x86", "x64", "bin",
    };

    /// <summary>
    /// Roots in priority order: per-drive Games folders, launchers, then installed
    /// programs (filtered unless <paramref name="includeBroad"/>), and the broad
    /// Program Files sweep only when <paramref name="includeBroad"/> is set.
    /// </summary>
    public static IReadOnlyList<ScanRoot> DefaultRoots(
        bool includeBroad = false,
        Func<InstalledApplication, bool>? installedFilter = null)
    {
        var roots = new List<ScanRoot>();

        void Add(string? path, int depth, string source, string? title = null)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            string full;
            try
            {
                full = System.IO.Path.GetFullPath(path.Trim().Trim('"'));
            }
            catch (Exception)
            {
                return;
            }

            if (roots.Any(root => string.Equals(root.Path, full, StringComparison.OrdinalIgnoreCase)))
                return;

            roots.Add(new ScanRoot(full, depth, source, title));
        }

        foreach (var (path, title) in GamesFolders())
            Add(path, 4, "Games folder", title);

        foreach (var (path, title) in SteamGames())
            Add(path, 3, "Steam", title);

        foreach (var (path, title) in EpicGames())
            Add(path, 3, "Epic", title);

        foreach (var (path, title) in EaGames())
            Add(path, 3, "EA", title);

        foreach (var (path, title) in UbisoftGames())
            Add(path, 3, "Ubisoft", title);

        foreach (var (path, title) in GogGames())
            Add(path, 3, "GOG", title);

        foreach (var (path, title) in XboxGames())
            Add(path, 3, "Xbox", title);

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        Add(System.IO.Path.Combine(programFiles, "Riot Games"), 3, "Riot");
        Add(System.IO.Path.Combine(programFiles, "Rockstar Games"), 3, "Rockstar");
        Add(System.IO.Path.Combine(programFilesX86, "Wargaming.net"), 3, "Wargaming");

        foreach (var application in RegistryInstalledApplications())
        {
            if (!includeBroad && installedFilter is not null && !installedFilter(application))
                continue;

            Add(application.InstallLocation, 3, "Installed", application.DisplayName);
        }

        if (includeBroad)
        {
            Add(programFiles, 3, "Program Files");
            Add(programFilesX86, 3, "Program Files");
            Add(Environment.GetEnvironmentVariable("ProgramW6432"), 3, "Program Files");
        }

        return roots;
    }

    public static string? SteamInstallPath()
    {
        var candidates = new (RegistryKey Hive, string Path, string Value)[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
        };

        foreach (var (hive, path, valueName) in candidates)
        {
            try
            {
                using var key = hive.OpenSubKey(path);
                if (key?.GetValue(valueName) is string value && !string.IsNullOrWhiteSpace(value))
                    return value.Trim().Replace('/', '\\');
            }
            catch (Exception)
            {
                // Registry view unavailable: try the next candidate.
            }
        }

        return null;
    }

    public static IReadOnlyList<string> SteamLibraries()
    {
        var libraries = new List<string>();

        var steamPath = SteamInstallPath()
                        ?? System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");

        libraries.Add(steamPath);

        foreach (var configFile in new[]
                 {
                     System.IO.Path.Combine(steamPath, "Config", "config.vdf"),
                     System.IO.Path.Combine(steamPath, "config", "config.vdf"),
                 })
        {
            try
            {
                if (!File.Exists(configFile))
                    continue;

                foreach (Match match in SteamBaseInstallFolderPattern.Matches(File.ReadAllText(configFile)))
                    libraries.Add(match.Groups[1].Value.Replace("\\\\", "\\"));
            }
            catch (Exception)
            {
                // Unreadable config: keep what was collected.
            }
        }

        var libraryIndex = System.IO.Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(libraryIndex))
            {
                foreach (Match match in SteamLibraryPattern.Matches(File.ReadAllText(libraryIndex)))
                    libraries.Add(match.Groups[1].Value.Replace("\\\\", "\\"));
            }
        }
        catch (Exception)
        {
            // Unreadable library index: fall back to the paths found so far.
        }

        return libraries
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Installed Steam games, from each library's appmanifest files.</summary>
    public static IReadOnlyList<(string Path, string? Title)> SteamGames()
    {
        var games = new List<(string, string?)>();

        foreach (var library in SteamLibraries())
        {
            var steamApps = System.IO.Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps))
                continue;

            try
            {
                foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
                {
                    string text;
                    try
                    {
                        text = File.ReadAllText(manifest);
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    var installDir = SteamManifestInstallDirPattern.Match(text);
                    if (!installDir.Success || string.IsNullOrWhiteSpace(installDir.Groups[1].Value))
                        continue;

                    var path = System.IO.Path.Combine(steamApps, "common", installDir.Groups[1].Value);
                    if (!Directory.Exists(path))
                        continue;

                    var name = SteamManifestNamePattern.Match(text);
                    games.Add((path, name.Success ? name.Groups[1].Value : null));
                }
            }
            catch (Exception)
            {
                // Unreadable library: skip it.
            }
        }

        return games;
    }

    public static IReadOnlyList<(string Path, string? Title)> EpicGames()
    {
        var games = new List<(string, string?)>();
        var manifests = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");

        if (!Directory.Exists(manifests))
            return games;

        try
        {
            foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(file));
                    var root = document.RootElement;

                    if (!root.TryGetProperty("InstallLocation", out var location)
                        || location.GetString() is not { Length: > 0 } path
                        || !Directory.Exists(path))
                    {
                        continue;
                    }

                    var title = root.TryGetProperty("DisplayName", out var name) ? name.GetString() : null;
                    games.Add((path, title));
                }
                catch (Exception)
                {
                    // Malformed manifest: skip it.
                }
            }
        }
        catch (Exception)
        {
            // Unreadable manifest folder.
        }

        return games;
    }

    public static IReadOnlyList<(string Path, string? Title)> EaGames()
    {
        var games = new List<(string, string?)>();

        foreach (var view in new[] { @"SOFTWARE\Electronic Arts", @"SOFTWARE\WOW6432Node\Electronic Arts" })
        {
            foreach (var (subKey, values) in ReadSubKeys(Registry.LocalMachine, view))
            {
                if (FirstValue(values, "Install Dir", "InstallDir", "InstallLocation") is { } path
                    && Directory.Exists(path))
                {
                    games.Add((path, subKey));
                }
            }
        }

        var originConfig = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Origin", "local.xml");
        try
        {
            if (File.Exists(originConfig))
            {
                var match = OriginDownloadDirPattern.Match(File.ReadAllText(originConfig));
                if (match.Success && Directory.Exists(match.Groups[1].Value.Trim()))
                    games.Add((match.Groups[1].Value.Trim(), null));
            }
        }
        catch (Exception)
        {
            // Unreadable Origin config.
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        foreach (var fallback in new[]
                 {
                     System.IO.Path.Combine(programFiles, "EA Games"),
                     System.IO.Path.Combine(programFiles, "Origin Games"),
                     System.IO.Path.Combine(programFilesX86, "Origin Games"),
                 })
        {
            if (Directory.Exists(fallback))
                games.Add((fallback, null));
        }

        return games;
    }

    public static IReadOnlyList<(string Path, string? Title)> UbisoftGames()
    {
        var games = new List<(string, string?)>();

        foreach (var view in new[]
                 {
                     @"SOFTWARE\Ubisoft\Launcher\Installs",
                     @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs",
                 })
        {
            foreach (var (subKey, values) in ReadSubKeys(Registry.LocalMachine, view))
            {
                if (FirstValue(values, "InstallDir", "Install Dir", "InstallLocation") is { } path
                    && Directory.Exists(path))
                {
                    games.Add((path, subKey));
                }
            }
        }

        var settings = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Ubisoft", "Ubisoft Game Launcher", "settings.yml");
        try
        {
            if (File.Exists(settings))
            {
                var match = UbisoftInstallPathPattern.Match(File.ReadAllText(settings));
                if (match.Success && Directory.Exists(match.Groups[1].Value.Trim()))
                    games.Add((match.Groups[1].Value.Trim(), null));
            }
        }
        catch (Exception)
        {
            // Unreadable Ubisoft config.
        }

        return games;
    }

    public static IReadOnlyList<(string Path, string? Title)> GogGames()
    {
        var games = new List<(string, string?)>();

        foreach (var view in new[] { @"SOFTWARE\WOW6432Node\GOG.com\Games", @"SOFTWARE\GOG.com\Games" })
        {
            foreach (var (subKey, values) in ReadSubKeys(Registry.LocalMachine, view))
            {
                if (FirstValue(values, "PATH", "InstallLocation", "Install Dir") is not { } path
                    || !Directory.Exists(path))
                {
                    continue;
                }

                games.Add((path, FirstValue(values, "GAMENAME", "GameName") ?? subKey));
            }
        }

        return games;
    }

    public static IReadOnlyList<(string Path, string? Title)> XboxGames()
    {
        var games = new List<(string, string?)>();
        const string root = @"C:\XboxGames";

        if (!Directory.Exists(root))
            return games;

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(root))
                games.Add((directory, System.IO.Path.GetFileName(directory)));
        }
        catch (Exception)
        {
            // Unreadable Xbox Games folder.
        }

        return games;
    }

    public static IReadOnlyList<string> RegistryInstallLocations()
        => RegistryInstalledApplications().Select(application => application.InstallLocation).ToList();

    public static IReadOnlyList<InstalledApplication> RegistryInstalledApplications()
    {
        var applications = new List<InstalledApplication>();
        var uninstallPaths = new[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        };

        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var uninstallPath in uninstallPaths)
            {
                foreach (var (_, values) in ReadSubKeys(hive, uninstallPath))
                {
                    if (FirstValue(values, "InstallLocation") is not { } location
                        || string.IsNullOrWhiteSpace(location))
                    {
                        continue;
                    }

                    applications.Add(new InstalledApplication(FirstValue(values, "DisplayName"), location));
                }
            }
        }

        return applications;
    }

    /// <summary>
    /// Per-drive Games folders (C:\Games\*, D:\Games\*, ...). Each immediate
    /// subdirectory is treated as one game, which is how a lot of people install.
    /// </summary>
    public static IReadOnlyList<(string Path, string? Title)> GamesFolders()
    {
        var folders = new List<(string, string?)>();

        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (Exception)
        {
            return folders;
        }

        foreach (var drive in drives)
        {
            bool ready;
            try
            {
                ready = drive.DriveType == DriveType.Fixed && drive.IsReady;
            }
            catch (Exception)
            {
                continue;
            }

            if (!ready)
                continue;

            foreach (var name in new[] { "Games", "Game" })
            {
                var root = System.IO.Path.Combine(drive.RootDirectory.FullName, name);
                if (!Directory.Exists(root))
                    continue;

                try
                {
                    foreach (var directory in Directory.EnumerateDirectories(root))
                        folders.Add((directory, System.IO.Path.GetFileName(directory)));
                }
                catch (Exception)
                {
                    // Unreadable Games folder.
                }
            }
        }

        return folders;
    }

    /// <summary>
    /// Tokens taken from every driver profile name, minus generic words. Used to
    /// decide which uninstall-registry entries are worth scanning.
    /// </summary>
    public static HashSet<string> BuildProfileTokens(DrsSession session)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (_, info) in session.ListProfiles())
        {
            foreach (Match match in TokenPattern.Matches(info.Name))
            {
                var token = match.Value;
                if (token.Length >= 4 && !StopTokens.Contains(token))
                    tokens.Add(token);
            }
        }

        return tokens;
    }

    public static bool MatchesProfileTokens(InstalledApplication application, HashSet<string> profileTokens)
    {
        var texts = new List<string>();

        if (!string.IsNullOrWhiteSpace(application.DisplayName))
            texts.Add(application.DisplayName);

        try
        {
            var folder = System.IO.Path.GetFileName(
                System.IO.Path.TrimEndingDirectorySeparator(application.InstallLocation));
            if (!string.IsNullOrWhiteSpace(folder))
                texts.Add(folder);
        }
        catch (Exception)
        {
            // Unusable install location: fall back to the display name only.
        }

        foreach (var text in texts)
        {
            foreach (Match match in TokenPattern.Matches(text))
            {
                if (match.Value.Length >= 4 && profileTokens.Contains(match.Value))
                    return true;
            }
        }

        return false;
    }

    private static IEnumerable<(string SubKey, Dictionary<string, string> Values)> ReadSubKeys(
        RegistryKey hive, string path)
    {
        var results = new List<(string, Dictionary<string, string>)>();

        try
        {
            using var key = hive.OpenSubKey(path);
            if (key is null)
                return results;

            foreach (var name in key.GetSubKeyNames())
            {
                try
                {
                    using var subKey = key.OpenSubKey(name);
                    if (subKey is null)
                        continue;

                    var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var valueName in subKey.GetValueNames())
                    {
                        if (subKey.GetValue(valueName) is string text && !string.IsNullOrWhiteSpace(text))
                            values[valueName] = text.Trim().Trim('"');
                    }

                    results.Add((name, values));
                }
                catch (Exception)
                {
                    // Unreadable subkey: skip it.
                }
            }
        }
        catch (Exception)
        {
            // Registry view unavailable: skip this hive/path.
        }

        return results;
    }

    private static string? FirstValue(Dictionary<string, string> values, params string[] names)
    {
        foreach (var name in names)
        {
            if (values.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value))
                return value;
        }

        return null;
    }

    /// <summary>
    /// Builds a file-name → executable index under the given roots. The first
    /// path seen for a name wins, so root order decides which source is reported.
    /// </summary>
    public static IReadOnlyList<ScannedExecutable> ScanExecutables(
        IEnumerable<ScanRoot> roots,
        int maxFiles = 200_000)
    {
        var seen = new Dictionary<string, ScannedExecutable>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            if (seen.Count >= maxFiles)
                break;
            if (!Directory.Exists(root.Path))
                continue;

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                MaxRecursionDepth = Math.Max(0, root.Depth),
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                ReturnSpecialDirectories = false,
            };

            try
            {
                foreach (var file in Directory.EnumerateFiles(root.Path, "*.exe", options))
                {
                    var name = System.IO.Path.GetFileName(file);
                    if (string.IsNullOrEmpty(name))
                        continue;

                    if (seen.TryAdd(name, new ScannedExecutable(name, file, root.Source, root.Title, root.Path))
                        && seen.Count >= maxFiles)
                    {
                        break;
                    }
                }
            }
            catch (Exception)
            {
                // Unreadable root: keep what was indexed so far.
            }
        }

        return seen.Values.ToList();
    }

    /// <summary>
    /// Keeps only the executables the driver has a profile for, one entry per
    /// installed program: executables that share a source title (a launcher or
    /// uninstall-registry name) collapse into the best candidate, so one game
    /// folder does not produce eight rows.
    /// </summary>
    public static IReadOnlyList<InstalledProgram> MatchPrograms(
        DrsSession session,
        IReadOnlyList<ScannedExecutable> executables)
    {
        var candidates = new List<InstalledProgram>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var executable in executables.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!session.TryFindApplication(executable.Name, out var profile, out var application))
                continue;

            if (!seen.Add(executable.Name + "|" + profile.Name))
                continue;

            var title = !string.IsNullOrWhiteSpace(executable.Title)
                ? executable.Title
                : !string.IsNullOrWhiteSpace(application.FriendlyName)
                    ? application.FriendlyName
                    : System.IO.Path.GetFileNameWithoutExtension(executable.Name);

            var exeName = executable.Name;

            candidates.Add(new InstalledProgram(
                title,
                exeName,
                executable.Path,
                profile.Name,
                session.GetInfo(profile).IsPredefined,
                application.Launcher,
                HasNameOverlap(executable.Path, profile.Name, executable.Name),
                executable.Source,
                executable.Title));
        }

        var programs = candidates
            .GroupBy(candidate => string.IsNullOrWhiteSpace(candidate.SourceTitle)
                ? candidate.ExeName + "|" + candidate.ProfileName
                : candidate.Source + "|" + candidate.SourceTitle, StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderByDescending(candidate => candidate.IsStrongMatch)
                .ThenBy(candidate => candidate.Path?.Length ?? int.MaxValue)
                .ThenBy(candidate => candidate.ExeName, StringComparer.OrdinalIgnoreCase)
                .First())
            .OrderBy(program => program.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return programs;
    }

    /// <summary>
    /// Heuristic, not a driver fact: the driver matches profiles by executable
    /// name only, so unrelated tools (Git's wc.exe, Photoshop's convert.exe) can
    /// claim a game's profile. An entry counts as a strong match when a folder
    /// name in its install path shares a token with the driver profile name or
    /// with the executable's own name.
    /// </summary>
    public static bool HasNameOverlap(string? path, string profileName, string exeName)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        string directory;
        try
        {
            directory = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
        }
        catch (Exception)
        {
            return false;
        }

        var folderTokens = TokenPattern.Matches(directory).Select(match => match.Value).ToList();
        if (folderTokens.Count == 0)
            return false;

        string exeBase;
        try
        {
            exeBase = System.IO.Path.GetFileNameWithoutExtension(exeName);
        }
        catch (Exception)
        {
            exeBase = exeName;
        }

        var wantedTokens = TokenPattern.Matches(profileName + " " + exeBase)
            .Select(match => match.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var wanted in wantedTokens)
        {
            foreach (var folder in folderTokens)
            {
                if (wanted.Length >= 4 && folder.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (folder.Length >= 4 && wanted.Contains(folder, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (wanted.Length == 3 && string.Equals(wanted, folder, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    public static ProgramScan Detect(
        DrsSession session,
        IEnumerable<string>? extraRoots = null,
        bool includeBroad = false)
    {
        Func<InstalledApplication, bool>? installedFilter = null;
        if (!includeBroad)
        {
            var profileTokens = BuildProfileTokens(session);
            installedFilter = application => MatchesProfileTokens(application, profileTokens);
        }

        var roots = DefaultRoots(includeBroad, installedFilter).ToList();

        if (extraRoots is not null)
        {
            foreach (var extra in extraRoots)
            {
                if (string.IsNullOrWhiteSpace(extra) || !Directory.Exists(extra))
                    continue;
                if (roots.Any(root => string.Equals(root.Path, extra, StringComparison.OrdinalIgnoreCase)))
                    continue;

                roots.Add(new ScanRoot(extra, 4, "Custom"));
            }
        }

        var executables = ScanExecutables(roots);
        var programs = MatchPrograms(session, executables);

        var bySource = executables
            .GroupBy(executable => executable.Source, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

        return new ProgramScan(programs, executables.Count, roots.Select(root => root.Path).ToList(), bySource);
    }
}
