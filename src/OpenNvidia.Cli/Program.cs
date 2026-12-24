using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using OpenNvidia.Core.Backup;
using OpenNvidia.Core.Hdr;
using OpenNvidia.Core.Nvapi;
using OpenNvidia.Core.NvCamera;
using OpenNvidia.Core.Profiles;
using OpenNvidia.Core.Programs;
using OpenNvidia.Core.Safety;
using OpenNvidia.Core.Settings;

namespace OpenNvidia.Cli;

internal static partial class Program
{
    private const int ExitOk = 0;
    private const int ExitUsage = 1;
    private const int ExitNvapi = 2;
    private const int ExitBlocked = 3;
    private const int ExitWrite = 4;

    private static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "0.3.0";

    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (NvapiException ex)
        {
            ConsoleUi.Error(ex.Message);
            return ExitNvapi;
        }
        catch (DllNotFoundException ex)
        {
            ConsoleUi.Error("nvapi64.dll not found. Install the NVIDIA driver first. " + ex.Message);
            return ExitNvapi;
        }
        catch (Exception ex)
        {
            ConsoleUi.Error(ex.Message);
            return ExitUsage;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length == 0)
        {
            PrintHelp();
            return ExitUsage;
        }

        var working = args.ToList();
        if (working.Contains("--elevate", StringComparer.OrdinalIgnoreCase))
        {
            if (!GameStateGuard.IsElevated)
                return Elevate(args);
            working.RemoveAll(a => string.Equals(a, "--elevate", StringComparison.OrdinalIgnoreCase));
            if (working.Count == 0)
            {
                PrintHelp();
                return ExitUsage;
            }
        }

        var command = working[0].ToLowerInvariant();
        var options = Options.Parse(working.Skip(1));

        return command switch
        {
            "status" => Status(options),
            "discover" => Discover(options),
            "profiles" => Profiles(options),
            "programs" => Programs(options),
            "settings" => SettingsList(options),
            "profile" => Profile(options),
            "get" => Get(options),
            "set" => Set(options),
            "hdr" => Hdr(options),
            "dv" => DynamicVibrance(options),
            "windows-hdr" => WindowsHdrCommand(options),
            "unlock" => UnlockCommand(options),
            "live" => LiveCommand(options),
            "backup" => Backup(options),
            "reset" => Reset(options),
            "doctor" => Doctor(options),
            "filters" => FiltersCommand(options),
            "live-probe" => LiveProbe(options),
            "bus-probe" => BusProbe(options),
            "about" or "--version" or "-v" or "/v" => About(),
            "help" or "--help" or "-h" or "/?" => PrintHelp(),
            _ => Unknown(command),
        };
    }

    private static int Elevate(string[] args)
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(processPath))
        {
            ConsoleUi.Error("Cannot determine the executable path for elevation.");
            return ExitUsage;
        }

        var fileArgs = Environment.GetCommandLineArgs().Skip(1)
            .Where(a => !string.Equals(a, "--elevate", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            // Single-file publish-safe: use the app base directory + entry assembly name
            // instead of Assembly.Location (which is empty inside a single-file bundle).
            var entryName = Assembly.GetEntryAssembly()?.GetName().Name;
            fileArgs.Insert(0, string.IsNullOrEmpty(entryName)
                ? string.Empty
                : Path.Combine(AppContext.BaseDirectory, entryName + ".dll"));
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = processPath,
                UseShellExecute = true,
                Verb = "runas",
            };

            foreach (var argument in fileArgs)
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                ConsoleUi.Error("Elevation was cancelled.");
                return ExitBlocked;
            }

            process.WaitForExit();
            return process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            ConsoleUi.Error("Elevation was cancelled (UAC declined).");
            return ExitBlocked;
        }
    }

    private static int Status(Options options)
    {
        var view = new Dictionary<string, object?>
        {
            ["version"] = Version,
            ["elevated"] = GameStateGuard.IsElevated,
            ["foreground"] = GameStateGuard.QueryForegroundState().ToString(),
            ["storeDirectory"] = DrsBackupService.StoreDirectory,
            ["storeExists"] = DrsBackupService.StoreExists,
            ["backups"] = DrsBackupService.ListBackups().Count,
            ["nvidiaProcesses"] = NvidiaProcessNames(),
        };

        DrsSession? session = null;
        try
        {
            session = DrsSession.Open();
            view["nvapi"] = "ok";
            view["interfaceVersion"] = session.InterfaceVersion;
            view["driverVersion"] = session.DriverVersion;
            view["driverBranch"] = session.DriverBranch;
            view["profileCount"] = session.ProfileCount;
            view["globalProfile"] = session.GetGlobalProfile().Name;
        }
        catch (NvapiException ex)
        {
            view["nvapi"] = "failed";
            view["nvapiError"] = ex.Message;
        }
        finally
        {
            session?.Dispose();
        }

        if (options.Bool("json"))
        {
            ConsoleUi.Json(view);
            return view["nvapi"] as string == "ok" ? ExitOk : ExitNvapi;
        }

        ConsoleUi.Info($"nvoc {Version} — Open NVIDIA App (P0)");
        ConsoleUi.Info("");
        ConsoleUi.Info($"NVAPI          {(view["nvapi"] as string == "ok" ? "initialized" : "FAILED — " + view["nvapiError"])}");
        if (view.TryGetValue("driverVersion", out var driver) && driver is not null)
            ConsoleUi.Info($"Driver         {driver} (branch {view["driverBranch"]})");
        if (view.TryGetValue("interfaceVersion", out var iface) && iface is not null)
            ConsoleUi.Info($"Interface      {iface}");
        if (view.TryGetValue("profileCount", out var count) && count is not null)
            ConsoleUi.Info($"DRS profiles   {count}");
        if (view.TryGetValue("globalProfile", out var global) && global is not null)
            ConsoleUi.Info($"Global profile {global}");
        ConsoleUi.Info($"Elevation      {(GameStateGuard.IsElevated ? "elevated" : "not elevated (some writes unavailable)")}");
        ConsoleUi.Info($"DRS store      {(DrsBackupService.StoreExists ? DrsBackupService.StoreDirectory : "missing")}");
        ConsoleUi.Info($"Backups        {view["backups"]} under {DrsBackupService.BackupRoot}");
        ConsoleUi.Info($"Foreground     {view["foreground"]}");
        ConsoleUi.Info($"NVIDIA procs   {string.Join(", ", (string[])view["nvidiaProcesses"]!)}");

        return view["nvapi"] as string == "ok" ? ExitOk : ExitNvapi;
    }

    private static int Discover(Options options)
    {
        var terms = options.Value("filter") is { } filter
            ? filter.Split(new[] { ',', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : SettingDiscovery.DefaultTerms;

        using var session = DrsSession.Open();
        var found = SettingDiscovery.Discover(terms);

        if (options.Bool("json"))
        {
            ConsoleUi.Json(new
            {
                driver = session.DriverVersion,
                terms,
                count = found.Count,
                settings = found.Select(setting => new
                {
                    id = $"0x{setting.Id:X8}",
                    name = setting.Name,
                }),
            });
            return ExitOk;
        }

        if (found.Count == 0)
        {
            ConsoleUi.Info($"No exposed DRS settings matched: {string.Join(", ", terms)}");
            return ExitOk;
        }

        var rows = found.Select(setting => new[]
        {
            $"0x{setting.Id:X8}",
            setting.Name,
        }).ToList();

        ConsoleUi.Info($"Driver {session.DriverVersion ?? "unknown"}; terms: {string.Join(", ", terms)}");
        ConsoleUi.Table(rows, "ID", "NAME");
        ConsoleUi.Info("");
        ConsoleUi.Info($"{found.Count} match(es).");
        return ExitOk;
    }

    private static int Profiles(Options options)    {
        using var session = DrsSession.Open();
        var filter = options.Value("filter");
        var profiles = session.ListProfiles()
            .Select(p => p.Info)
            .Where(p => string.IsNullOrWhiteSpace(filter)
                        || p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (options.Bool("json"))
        {
            ConsoleUi.Json(profiles.Select(p => new
            {
                name = p.Name,
                predefined = p.IsPredefined,
                applications = p.ApplicationCount,
                settings = p.SettingCount,
            }));
            return ExitOk;
        }

        var rows = profiles
            .Select(p => new[]
            {
                p.Name,
                p.IsPredefined ? "yes" : "no",
                p.ApplicationCount.ToString(),
                p.SettingCount.ToString(),
            })
            .ToList();

        ConsoleUi.Table(rows, "PROFILE", "PREDEFINED", "APPS", "SETTINGS");
        ConsoleUi.Info("");
        ConsoleUi.Info($"{profiles.Count} profile(s). Special names: global, base.");
        return ExitOk;
    }

    private static int Programs(Options options)
    {
        using var session = DrsSession.Open();
        var extraRoots = options.Value("root") is { } root ? new[] { root } : Array.Empty<string>();
        var scan = ProgramScanner.Detect(session, extraRoots, options.Bool("broad"));
        var showAll = options.Bool("all");
        var programs = showAll
            ? scan.Programs
            : scan.Programs.Where(program => program.IsStrongMatch).ToList();
        var weak = scan.Programs.Count - scan.Programs.Count(program => program.IsStrongMatch);

        if (options.Bool("json"))
        {
            ConsoleUi.Json(new
            {
                driver = session.DriverVersion,
                scannedExecutables = scan.ScannedExecutables,
                scannedBySource = scan.ScannedBySource,
                roots = scan.Roots,
                matched = scan.Programs.Count,
                strong = scan.Programs.Count(program => program.IsStrongMatch),
                weak,
                count = programs.Count,
                programs = programs.Select(program => new
                {
                    title = program.Title,
                    exe = program.ExeName,
                    path = program.Path,
                    profile = program.ProfileName,
                    predefined = program.IsPredefinedProfile,
                    launcher = program.Launcher,
                    strongMatch = program.IsStrongMatch,
                    source = program.Source,
                }),
            });
            return ExitOk;
        }

        ConsoleUi.Info($"Driver {session.DriverVersion ?? "unknown"}; scanned {scan.ScannedExecutables} executable(s) " +
                       $"under {scan.Roots.Count} root(s); {scan.Programs.Count} driver profile match(es).");
        ConsoleUi.Info("  by source: " + string.Join(", ",
            scan.ScannedBySource.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key} {pair.Value}")));

        if (programs.Count == 0)
        {
            ConsoleUi.Info("No installed program matched a driver profile.");
            return ExitOk;
        }

        var rows = programs
            .Select(program => new[]
            {
                program.Title,
                program.ExeName,
                program.ProfileName,
                program.Path ?? string.Empty,
            })
            .ToList();

        ConsoleUi.Table(rows, "PROGRAM", "EXE", "PROFILE", "PATH");
        ConsoleUi.Info("");
        ConsoleUi.Info($"{programs.Count} program(s) shown." +
                       (showAll ? $" ({weak} name-collision match(es) included.)" : $" {weak} weak name-collision match(es) hidden; use --all."));
        return ExitOk;
    }

    private static int SettingsList(Options options)
    {
        if (options.Positionals.Count < 1)
        {
            ConsoleUi.Error("usage: nvoc settings <profile|global|base> [--all] [--json]");
            return ExitUsage;
        }

        using var session = DrsSession.Open();
        var profile = session.Resolve(options.Positionals[0]);

        if (options.Bool("all"))
            return AllSettings(session, profile, options);

        var settings = session.ListSettings(profile)
            .OrderBy(setting => setting.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (options.Bool("json"))
        {
            ConsoleUi.Json(new
            {
                profile = profile.Name,
                count = settings.Count,
                settings = settings.Select(setting => new
                {
                    id = $"0x{setting.Id:X8}",
                    name = setting.Name,
                    current = $"0x{setting.CurrentRaw:X8}",
                    predefined = $"0x{setting.PredefinedRaw:X8}",
                    explicitValue = setting.IsExplicit,
                    type = setting.Type,
                    location = setting.Location,
                }),
            });
            return ExitOk;
        }

        ConsoleUi.Info($"Profile: {profile.Name} — {settings.Count} stored setting(s) (read-only).");
        if (settings.Count == 0)
            return ExitOk;

        var rows = settings
            .Select(setting => new[]
            {
                $"0x{setting.Id:X8}",
                setting.Name,
                $"0x{setting.CurrentRaw:X8}",
                setting.IsExplicit ? "explicit" : setting.IsCurrentPredefined ? "predefined" : "inherited",
            })
            .ToList();

        ConsoleUi.Table(rows, "ID", "NAME", "VALUE", "STATE");
        return ExitOk;
    }

    private static int AllSettings(DrsSession session, ProfileHandle profile, Options options)
    {
        var rows = DriverSettings.ReadAll(session, profile);

        if (options.Bool("json"))
        {
            ConsoleUi.Json(new
            {
                profile = profile.Name,
                count = rows.Count,
                settings = rows.Select(row => new
                {
                    id = row.HexId,
                    name = row.Name,
                    value = row.Value,
                    state = row.State,
                    type = row.Type,
                }),
            });
            return ExitOk;
        }

        ConsoleUi.Info($"Profile: {profile.Name} — {rows.Count} driver setting(s) exposed (read-only).");
        if (rows.Count == 0)
            return ExitOk;

        ConsoleUi.Table(
            rows.Select(row => new[] { row.HexId, row.Name, row.Value, row.State }).ToList(),
            "ID", "NAME", "VALUE", "STATE");
        return ExitOk;
    }

    private static int Profile(Options options)
    {
        if (options.Positionals.Count < 2)
        {
            ConsoleUi.Error("usage: nvoc profile create <name> | profile delete <name> --yes");
            return ExitUsage;
        }

        var action = options.Positionals[0].ToLowerInvariant();
        var name = options.Positionals[1];

        using var session = DrsSession.Open();

        if (action == "create")
        {
            if (SessionHasProfile(session, name))
            {
                ConsoleUi.Error($"Profile '{name}' already exists.");
                return ExitUsage;
            }

            if (!PrepareWrite(options, name))
                return ExitBlocked;

            session.CreateProfile(name);
            session.Save();
            ConsoleUi.Info($"Created profile '{name}' (no applications associated yet).");
            return ExitOk;
        }

        if (action == "delete")
        {
            if (!options.Bool("yes"))
            {
                ConsoleUi.Error("Refusing to delete without --yes.");
                return ExitUsage;
            }

            var profile = session.Resolve(name);
            if (profile.Kind != ProfileKind.Named)
            {
                ConsoleUi.Error($"Refusing to delete the {profile.Kind} profile.");
                return ExitUsage;
            }

            var listed = session.ListProfiles()
                .FirstOrDefault(p => string.Equals(p.Info.Name, name, StringComparison.OrdinalIgnoreCase));
            if (listed.Info is not null && listed.Info.IsPredefined)
            {
                ConsoleUi.Error($"Profile '{name}' is a predefined NVIDIA profile; refusing to delete it.");
                return ExitUsage;
            }

            if (!PrepareWrite(options, name))
                return ExitBlocked;

            session.DeleteProfile(profile);
            session.Save();
            ConsoleUi.Info($"Deleted profile '{name}'.");
            return ExitOk;
        }

        ConsoleUi.Error($"Unknown profile action '{action}'. Use create or delete.");
        return ExitUsage;
    }

    private static bool SessionHasProfile(DrsSession session, string name)
        => session.ListProfiles().Any(p => string.Equals(p.Info.Name, name, StringComparison.OrdinalIgnoreCase));

    private static int Get(Options options)    {
        if (options.Positionals.Count < 1)
        {
            ConsoleUi.Error("usage: nvoc get <profile|global|base> [setting]");
            return ExitUsage;
        }

        using var session = DrsSession.Open();
        var profile = session.Resolve(options.Positionals[0]);

        if (options.Positionals.Count >= 2)
            return GetOne(session, profile, options.Positionals[1], options);

        if (options.Bool("json"))
        {
            ConsoleUi.Json(SettingCatalog.All.Select(def => DescribeSetting(session, profile, def)));
            return ExitOk;
        }

        var rows = SettingCatalog.All
            .Select(def => SettingRow(session, profile, def))
            .ToList();

        ConsoleUi.Info($"Profile: {profile.Name}");
        ConsoleUi.Table(rows, "KEY", "ID", "VALUE", "STATE");
        return ExitOk;
    }

    private static int GetOne(DrsSession session, ProfileHandle profile, string settingText, Options options)
    {
        var definition = SettingCatalog.Find(settingText);
        if (definition is null)
        {
            if (!SettingCatalog.TryParseId(settingText, out var rawId))
            {
                ConsoleUi.Error($"Unknown setting '{settingText}'. Use a key from `nvoc get <profile>` or a numeric ID.");
                return ExitUsage;
            }

            var raw = session.Read(profile, rawId);
            if (options.Bool("json"))
            {
                ConsoleUi.Json(new
                {
                    id = $"0x{rawId:X8}",
                    found = raw is not null,
                    current = raw is null ? null : $"0x{raw.CurrentRaw:X8}",
                    predefined = raw is null ? null : $"0x{raw.PredefinedRaw:X8}",
                    location = raw?.Location,
                    explicitValue = raw?.IsExplicit,
                });
                return ExitOk;
            }

            if (raw is null)
            {
                ConsoleUi.Info($"0x{rawId:X8}: not found in profile {profile.Name}.");
                return ExitOk;
            }

            ConsoleUi.Info($"0x{rawId:X8}: current 0x{raw.CurrentRaw:X8}, predefined 0x{raw.PredefinedRaw:X8}, " +
                           $"location {raw.Location}, explicit {raw.IsExplicit}");
            return ExitOk;
        }

        if (options.Bool("json"))
        {
            ConsoleUi.Json(DescribeSetting(session, profile, definition));
            return ExitOk;
        }

        ConsoleUi.Info($"Profile: {profile.Name}");
        ConsoleUi.Info($"{definition.Key}  ({definition.Name})");
        ConsoleUi.Info($"ID: 0x{definition.Id:X8}");
        ConsoleUi.Info($"Value: {SettingRow(session, profile, definition)[2]}");
        ConsoleUi.Info($"State: {SettingRow(session, profile, definition)[3]}");
        ConsoleUi.Info($"Note: {definition.Notes}");
        if (definition.RequiresElevation)
            ConsoleUi.Info($"Elevation: required for writes{(GameStateGuard.IsElevated ? " (currently elevated)" : " (not elevated)")}");
        return ExitOk;
    }

    private static object DescribeSetting(DrsSession session, ProfileHandle profile, SettingDefinition definition)
    {
        var value = session.Read(profile, definition.Id);
        return new
        {
            key = definition.Key,
            name = definition.Name,
            id = $"0x{definition.Id:X8}",
            found = value is not null,
            current = value is null ? null : $"0x{value.CurrentRaw:X8}",
            currentValue = value is null ? (long?)null : ValueCodec.Decode(value.CurrentRaw, definition),
            predefined = value is null ? null : $"0x{value.PredefinedRaw:X8}",
            location = value?.Location,
            explicitValue = value?.IsExplicit,
            requiresElevation = definition.RequiresElevation,
            notes = definition.Notes,
        };
    }

    private static string[] SettingRow(DrsSession session, ProfileHandle profile, SettingDefinition definition)
    {
        var value = session.Read(profile, definition.Id);
        if (value is null)
            return new[] { definition.Key, $"0x{definition.Id:X8}", "(not found)", "driver default" };

        var state = value.IsExplicit ? "explicit"
            : value.IsCurrentPredefined ? "default"
            : value.Location switch
            {
                1 => "global",
                2 => "base",
                3 => "default",
                _ => "inherited",
            };

        return new[]
        {
            definition.Key,
            $"0x{definition.Id:X8}",
            ValueCodec.Format(value.CurrentRaw, definition),
            state,
        };
    }

    private static int Set(Options options)
    {
        if (options.Positionals.Count < 3)
        {
            ConsoleUi.Error("usage: nvoc set <profile|global> <setting> <value> [--dry-run] [--elevate]");
            return ExitUsage;
        }

        var profileName = options.Positionals[0];
        var settingText = options.Positionals[1];
        var valueText = options.Positionals[2];

        var definition = SettingCatalog.Find(settingText);
        if (definition is null)
        {
            if (!SettingCatalog.TryParseId(settingText, out var rawId))
            {
                ConsoleUi.Error($"Unknown setting '{settingText}'.");
                return ExitUsage;
            }

            definition = new SettingDefinition(
                $"0x{rawId:X8}", $"Raw setting 0x{rawId:X8}", rawId,
                ValueEncoding.Unsigned, 0, uint.MaxValue, false, "Raw", "Uncatalogued setting ID.");
        }

        long logical;
        try
        {
            logical = ValueCodec.Parse(valueText, definition);
        }
        catch (FormatException ex)
        {
            ConsoleUi.Error(ex.Message);
            return ExitUsage;
        }

        if (definition.Labels is not null && !ValueCodec.IsKnownLabel(ValueCodec.Encode(logical, definition), definition))
            ConsoleUi.Warn($"{logical} is not a documented value for {definition.Key}; writing anyway.");

        using var session = DrsSession.Open();
        var profile = session.Resolve(profileName);
        var value = ValueCodec.Encode(logical, definition);

        return ApplyWrites(
            session, profile,
            new[] { (definition, value) },
            options,
            $"set-{definition.Key}");
    }

    private static int Hdr(Options options)
    {
        if (options.Positionals.Count < 2)
        {
            ConsoleUi.Error("usage: nvoc hdr <profile|global> on|off|status [--driver|--overlay] [--peak N] [--gamma G] [--saturation N] [--flags 0xNN] [--live] [--pid N]");
            return ExitUsage;
        }

        var profileName = options.Positionals[0];
        var action = options.Positionals[1].ToLowerInvariant();
        if (action == "status" && options.Bool("live"))
        {
            ConsoleUi.Error("hdr status does not support --live.");
            return ExitUsage;
        }

        using var session = DrsSession.Open();
        var profile = session.Resolve(profileName);

        if (action == "status")
        {
            var rows = SettingCatalog.RtxHdr.Select(def => SettingRow(session, profile, def)).ToList();
            ConsoleUi.Info($"Profile: {profile.Name}");
            ConsoleUi.Table(rows, "KEY", "ID", "VALUE", "STATE");
            return ExitOk;
        }

        if (action is not ("on" or "off"))
        {
            ConsoleUi.Error($"Unknown hdr action '{action}'. Use on, off or status.");
            return ExitUsage;
        }

        if (options.Bool("live") && action == "on" && !options.Bool("overlay"))
        {
            ConsoleUi.Error("--live requires --overlay when turning RTX HDR on (driver mode ignores the overlay tone rows).");
            return ExitUsage;
        }

        var writes = new List<(SettingDefinition, uint)>();
        int livePeak = 1000, liveMiddle = 44, liveContrast = 25, liveSaturation = -25;
        if (action == "off")
        {
            writes.Add((SettingCatalog.RtxHdrEnable, 0));
        }
        else if (options.Bool("overlay"))
        {
            var peak = options.DoubleValue("peak", 1000);
            if (peak < 400 || peak > 2000)
            {
                ConsoleUi.Error($"--peak must be between 400 and 2000 nits; got {peak}.");
                return ExitUsage;
            }

            var gamma = options.DoubleValue("gamma", 2.2);
            if (gamma < 1.0 || gamma > 3.0)
            {
                ConsoleUi.Error($"--gamma must be between 1.0 and 3.0; got {gamma}.");
                return ExitUsage;
            }

            var saturation = options.IntValue("saturation", -25);
            var paperWhite = HdrCalculator.PaperWhiteBt2408(peak);
            var middleGrey = HdrCalculator.MiddleGrey(paperWhite, gamma);
            var contrast = HdrCalculator.ContrastRawFromOverlay(
                (int)Math.Round((gamma - 2.0) / 0.008, MidpointRounding.AwayFromZero));

            var currentFlags = session.Read(profile, SettingCatalog.RtxHdrDriverFlags.Id);
            if (currentFlags is not null && currentFlags.CurrentRaw != 0)
                writes.Add((SettingCatalog.RtxHdrDriverFlags, 0));

            writes.Add((SettingCatalog.RtxHdrEnable, 1));
            writes.Add((SettingCatalog.RtxHdrPeakBrightness, (uint)Math.Round(peak)));
            writes.Add((SettingCatalog.RtxHdrMiddleGrey, (uint)middleGrey));
            writes.Add((SettingCatalog.RtxHdrContrast, (uint)contrast));
            writes.Add((SettingCatalog.RtxHdrSaturation, ValueCodec.Encode(saturation, SettingCatalog.RtxHdrSaturation)));

            livePeak = (int)Math.Round(peak);
            liveMiddle = (int)middleGrey;
            liveContrast = contrast;
            liveSaturation = saturation;
        }
        else
        {
            var flags = options.Value("flags") ?? "0x06";
            var flagsValue = ParseFlags(flags);
            writes.Add((SettingCatalog.RtxHdrEnable, 1));
            writes.Add((SettingCatalog.RtxHdrDriverFlags, flagsValue));
            writes.Add((SettingCatalog.RtxHdrAllow, 1));
            writes.Add((SettingCatalog.GameFiltersEnable, 1));
        }

        int writeExit = ApplyWrites(session, profile, writes, options, "hdr-" + action);
        if (writeExit != ExitOk || !options.Bool("live"))
            return writeExit;
        if (options.Bool("dry-run"))
        {
            ConsoleUi.Info("  (live NVAPI apply skipped in --dry-run)");
            return writeExit;
        }

        return ApplyLiveHdr(session, profile.Name, options, action == "on", livePeak, liveMiddle, liveContrast, liveSaturation);
    }

    private static uint ParseFlags(string text)
    {
        if (SettingCatalog.TryParseId(text, out var value))
            return value;
        throw new FormatException($"Invalid --flags value '{text}'.");
    }

    private static int DynamicVibrance(Options options)
    {
        if (options.Positionals.Count < 2)
        {
            ConsoleUi.Error("usage: nvoc dv <profile|global> on|off|set|status [--intensity N] [--saturation N] [--live] [--pid N]");
            return ExitUsage;
        }

        var profileName = options.Positionals[0];
        var action = options.Positionals[1].ToLowerInvariant();
        if (action == "status" && options.Bool("live"))
        {
            ConsoleUi.Error("dv status does not support --live.");
            return ExitUsage;
        }

        using var session = DrsSession.Open();
        var profile = session.Resolve(profileName);

        if (action == "status")
        {
            var rows = SettingCatalog.DynamicVibrance.Select(def => SettingRow(session, profile, def)).ToList();
            ConsoleUi.Info($"Profile: {profile.Name}");
            ConsoleUi.Table(rows, "KEY", "ID", "VALUE", "STATE");
            return ExitOk;
        }

        var writes = new List<(SettingDefinition, uint)>();
        switch (action)
        {
            case "on":
                writes.Add((SettingCatalog.DynamicVibranceEnable, 1));
                break;
            case "off":
                writes.Add((SettingCatalog.DynamicVibranceEnable, 0));
                break;
            case "set":
                break;
            default:
                ConsoleUi.Error($"Unknown dv action '{action}'. Use on, off, set or status.");
                return ExitUsage;
        }

        int? liveIntensityOverride = null;
        int? liveSaturationOverride = null;
        if (options.Value("intensity") is { } intensityText)
        {
            if (!int.TryParse(intensityText, out var intensity))
            {
                ConsoleUi.Error($"Invalid --intensity value '{intensityText}'.");
                return ExitUsage;
            }

            writes.Add((SettingCatalog.DynamicVibranceIntensity,
                (uint)ValueCodec.Validate(intensity, SettingCatalog.DynamicVibranceIntensity)));
            liveIntensityOverride = intensity;
        }

        if (options.Value("saturation") is { } saturationText)
        {
            if (!int.TryParse(saturationText, out var saturation))
            {
                ConsoleUi.Error($"Invalid --saturation value '{saturationText}'.");
                return ExitUsage;
            }

            writes.Add((SettingCatalog.DynamicVibranceSaturation,
                (uint)ValueCodec.Validate(saturation, SettingCatalog.DynamicVibranceSaturation)));
            liveSaturationOverride = saturation;
        }

        if (writes.Count == 0)
        {
            ConsoleUi.Error("Nothing to write. Pass on/off, or set with --intensity and/or --saturation.");
            return ExitUsage;
        }

        int liveIntensity = liveIntensityOverride
            ?? (int)Math.Clamp(session.Read(profile, SettingCatalog.DynamicVibranceIntensity.Id)?.CurrentRaw ?? 50, 0, 100);
        int liveSaturation = liveSaturationOverride
            ?? (int)Math.Clamp(session.Read(profile, SettingCatalog.DynamicVibranceSaturation.Id)?.CurrentRaw ?? 50, 0, 100);
        uint currentEnable = session.Read(profile, SettingCatalog.DynamicVibranceEnable.Id)?.CurrentRaw ?? 0;
        bool liveEnabled = action == "on" || (action == "set" && currentEnable != 0);

        int writeExit = ApplyWrites(session, profile, writes, options, "dv-" + action);
        if (writeExit != ExitOk || !options.Bool("live"))
            return writeExit;
        if (options.Bool("dry-run"))
        {
            ConsoleUi.Info("  (live NVAPI apply skipped in --dry-run)");
            return writeExit;
        }

        return ApplyLiveDv(session, profile.Name, options, liveEnabled, liveIntensity, liveSaturation);
    }

    private static int Reset(Options options)
    {
        if (options.Positionals.Count < 2)
        {
            ConsoleUi.Error("usage: nvoc reset <profile|global> <setting> [--dry-run]");
            return ExitUsage;
        }

        var definition = SettingCatalog.Find(options.Positionals[1]);
        uint settingId;
        if (definition is not null)
        {
            settingId = definition.Id;
        }
        else if (!SettingCatalog.TryParseId(options.Positionals[1], out settingId))
        {
            ConsoleUi.Error($"Unknown setting '{options.Positionals[1]}'.");
            return ExitUsage;
        }

        using var session = DrsSession.Open();
        var profile = session.Resolve(options.Positionals[0]);

        if (definition?.RequiresElevation == true && !GameStateGuard.IsElevated)
        {
            ConsoleUi.Error($"{definition.Key} requires elevation. Re-run with --elevate.");
            return ExitBlocked;
        }

        if (options.Bool("dry-run"))
        {
            ConsoleUi.Info($"Would reset 0x{settingId:X8} in {profile.Name}.");
            return ExitOk;
        }

        if (!PrepareWrite(options, profile.Name))
            return ExitBlocked;

        session.ResetSetting(profile, settingId);
        session.Save();
        ConsoleUi.Info($"Reset setting 0x{settingId:X8} in {profile.Name}.");
        return ExitOk;
    }

    private static int ApplyWrites(
        DrsSession session,
        ProfileHandle profile,
        IReadOnlyList<(SettingDefinition Definition, uint Value)> writes,
        Options options,
        string backupLabel)
    {
        var needsElevation = writes.Where(w => w.Definition.RequiresElevation).ToList();

        if (options.Bool("dry-run"))
        {
            ConsoleUi.Info($"Would write to profile '{profile.Name}':");
            foreach (var (definition, value) in writes)
                ConsoleUi.Info($"  {definition.Key,-18} 0x{definition.Id:X8} = {ValueCodec.Format(value, definition)}");
            if (needsElevation.Count > 0 && !GameStateGuard.IsElevated)
                ConsoleUi.Info($"  (would require --elevate: {string.Join(", ", needsElevation.Select(w => w.Definition.Key))})");
            return ExitOk;
        }

        if (needsElevation.Count > 0 && !GameStateGuard.IsElevated)
        {
            var names = string.Join(", ", needsElevation.Select(w => w.Definition.Key));
            ConsoleUi.Error($"These rows require elevation: {names}. Re-run with --elevate (UAC prompt).");
            return ExitBlocked;
        }

        if (!PrepareWrite(options, profile.Name))
            return ExitBlocked;

        foreach (var (definition, value) in writes)
            session.WriteDword(profile, definition.Id, value);

        session.Save();

        var verified = new List<string>();
        foreach (var (definition, value) in writes)
        {
            var readBack = session.Read(profile, definition.Id);
            if (readBack is null || readBack.CurrentRaw != value)
            {
                ConsoleUi.Error(
                    $"Read-back mismatch for {definition.Key}: wrote 0x{value:X8}, got " +
                    (readBack is null ? "not found" : $"0x{readBack.CurrentRaw:X8}"));
                return ExitWrite;
            }

            verified.Add($"{definition.Key}={ValueCodec.Format(value, definition)}");
        }

        ConsoleUi.Info($"Wrote {verified.Count} row(s) to profile '{profile.Name}':");
        foreach (var line in verified)
            ConsoleUi.Info("  " + line);
        ConsoleUi.Info("Read-back verified.");
        return ExitOk;
    }

    private static bool PrepareWrite(Options options, string profileName)
    {
        var (blocked, state) = GameStateGuard.CheckCanWrite();
        if (blocked)
        {
            ConsoleUi.Error(
                $"Refusing to write while a fullscreen game/presentation is active ({state}). " +
                "Close the game and retry.");
            return false;
        }

        try
        {
            var backup = DrsBackupService.CreateBackup($"pre-write-{profileName}");
            ConsoleUi.Info($"Backup: {backup.Directory} ({backup.Manifest.Files.Count} file(s), SHA-256 verified)");
            return true;
        }
        catch (Exception ex)
        {
            ConsoleUi.Error($"Backup failed; refusing to write: {ex.Message}");
            return false;
        }
    }

    private static int Backup(Options options)
    {
        if (options.Bool("list"))
        {
            var backups = DrsBackupService.ListBackups();
            if (options.Bool("json"))
            {
                ConsoleUi.Json(backups.Select(b => new
                {
                    directory = b.Directory,
                    createdUtc = b.Manifest.CreatedUtc,
                    files = b.Manifest.Files.Select(f => new { f.File, f.Length, f.Sha256 }),
                }));
                return ExitOk;
            }

            if (backups.Count == 0)
            {
                ConsoleUi.Info($"No backups under {DrsBackupService.BackupRoot}.");
                return ExitOk;
            }

            var rows = backups.Select(b => new[]
            {
                b.Manifest.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                b.Manifest.Files.Count.ToString(),
                b.Directory,
            }).ToList();

            ConsoleUi.Table(rows, "CREATED", "FILES", "DIRECTORY");
            return ExitOk;
        }

        var result = DrsBackupService.CreateBackup(options.Value("label"));
        if (options.Bool("json"))
        {
            ConsoleUi.Json(new
            {
                directory = result.Directory,
                createdUtc = result.Manifest.CreatedUtc,
                verification = result.Manifest.Verification,
                files = result.Manifest.Files,
            });
            return ExitOk;
        }

        ConsoleUi.Info($"Backup created: {result.Directory}");
        foreach (var file in result.Manifest.Files)
            ConsoleUi.Info($"  {file.File}  {file.Length} bytes  {file.Sha256[..16]}…");
        return ExitOk;
    }

    private static int Doctor(Options options)
    {
        var checks = new List<(string Check, string Result)>();
        checks.Add(("nvapi64.dll", File.Exists(Path.Combine(Environment.SystemDirectory, "nvapi64.dll")) ? "present" : "MISSING"));
        checks.Add(("Elevation", GameStateGuard.IsElevated ? "elevated" : "not elevated (driver HDR rows unavailable)"));
        checks.Add(("DRS store", DrsBackupService.StoreExists ? "present" : "MISSING"));
        checks.Add(("Backup root", Directory.Exists(DrsBackupService.BackupRoot) ? "present" : "not created yet"));
        checks.Add(("Foreground", GameStateGuard.QueryForegroundState().ToString()));

        using var session = DrsSession.Open();
        var global = session.GetGlobalProfile();
        var missing = SettingCatalog.All.Where(def => session.Read(global, def.Id) is null).Select(def => def.Key).ToList();
        checks.Add(("Catalog rows in global", missing.Count == 0
            ? "all found"
            : "not set (normal for driver rows): " + string.Join(", ", missing)));

        if (options.Bool("json"))
        {
            ConsoleUi.Json(new
            {
                checks = checks.Select(c => new { c.Check, c.Result }),
                driver = session.DriverVersion,
                branch = session.DriverBranch,
                profiles = session.ProfileCount,
                globalProfile = global.Name,
            });
            return ExitOk;
        }

        ConsoleUi.Info($"nvoc {Version} doctor");
        ConsoleUi.Info($"Driver: {session.DriverVersion ?? "unknown"} (branch {session.DriverBranch ?? "unknown"})");
        ConsoleUi.Info($"Profiles: {session.ProfileCount} (global: {global.Name})");
        ConsoleUi.Info("");
        ConsoleUi.Table(checks.Select(c => new[] { c.Check, c.Result }).ToList(), "CHECK", "RESULT");
        return ExitOk;
    }

    private static int About()
    {
        ConsoleUi.Info($"nvoc {Version} — Open NVIDIA App");
        ConsoleUi.Info("Offline, zero-telemetry controller for NVIDIA's built-in filters.");
        ConsoleUi.Info("P0: RTX HDR + RTX Dynamic Vibrance (public DRS/NVAPI). MIT licence.");
        ConsoleUi.Info("The official NVIDIA App is not required; nothing is redistributed.");
        return ExitOk;
    }

    private static int Unknown(string command)
    {
        ConsoleUi.Error($"Unknown command '{command}'.");
        PrintHelp();
        return ExitUsage;
    }

    private static int FiltersCommand(Options options)
    {
        string sub = options.Positionals.Count > 0 ? options.Positionals[0].ToLowerInvariant() : "list";
        bool json = options.Bool("json");
        JsonObject? document = FilterStoreIo.ReadPresets(FilterStore.StoreDirectory);
        if (document is null)
        {
            ConsoleUi.Error($"No NVIDIA Overlay filter presets found in {FilterStore.StoreDirectory}.");
            return ExitUsage;
        }

        return sub switch
        {
            "list" => FiltersList(document, json),
            "show" => options.Positionals.Count >= 2
                ? FiltersShow(document, options.Positionals[1], json)
                : FiltersUsage(),
            _ => FiltersUsage(),
        };
    }

    private static int FiltersUsage()
    {
        ConsoleUi.Error("usage: nvoc filters list [--json] | nvoc filters show <exe-path-fragment> [--json]");
        return ExitUsage;
    }

    private static int FiltersList(JsonObject document, bool json)
    {
        var rows = new List<object>();
        foreach (string exe in ClassicFilterPresets.GameExePaths(document))
        {
            JsonObject? game = ClassicFilterPresets.FindGame(document, exe);
            if (game is null)
                continue;
            (int gameSlots, int gameFilters) = SlotSummary(game, SlotGroupKind.GameFilters);
            (int anselSlots, int anselFilters) = SlotSummary(game, SlotGroupKind.Ansel);
            rows.Add(new
            {
                exe,
                gameFilterSlots = gameSlots,
                gameFilters,
                anselSlots,
                anselFilters,
            });
            if (!json)
            {
                ConsoleUi.Info($"{exe}  [game filters: {gameFilters} in {gameSlots} slot(s); ansel: {anselFilters} in {anselSlots} slot(s)]");
            }
        }

        if (json)
            ConsoleUi.Json(rows);
        else if (rows.Count == 0)
            ConsoleUi.Info("No game filter presets are stored.");
        return ExitOk;
    }

    private static int FiltersShow(JsonObject document, string query, bool json)
    {
        var matches = ClassicFilterPresets.GameExePaths(document)
            .Where(exe => exe.Contains(query, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(exe).Equals(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0)
        {
            ConsoleUi.Error($"No stored filter preset matches '{query}'.");
            return ExitUsage;
        }

        var output = new List<object>();
        foreach (string exe in matches)
        {
            JsonObject? game = ClassicFilterPresets.FindGame(document, exe);
            if (game is null)
                continue;
            var gameEntry = new Dictionary<string, object?>
            {
                ["exe"] = exe,
                ["gameFilters"] = new List<object>(),
                ["ansel"] = new List<object>(),
            };
            if (!json)
                ConsoleUi.Info(exe);

            foreach ((SlotGroupKind kind, string key, string label) in new[]
            {
                (SlotGroupKind.GameFilters, "gameFilters", "game filters"),
                (SlotGroupKind.Ansel, "ansel", "ansel"),
            })
            {
                JsonObject? group = ClassicFilterPresets.GetSlotGroup(game, kind);
                var entries = (List<object>)gameEntry[key]!;
                if (group is null)
                {
                    if (!json)
                        ConsoleUi.Info($"  {label}: none");
                    continue;
                }

                int selectedSlot = ClassicFilterPresets.GetSelectedSlotId(group);
                if (!json)
                    ConsoleUi.Info($"  {label}: selected slot {selectedSlot}");
                foreach (JsonObject slot in ClassicFilterPresets.GetSlots(group))
                {
                    var filters = ClassicFilterPresets.GetFilters(slot);
                    if (filters.Count == 0)
                        continue;
                    int slotId = ClassicFilterPresets.GetSlotId(slot);
                    if (!json)
                        ConsoleUi.Info($"    slot {slotId}{(slotId == selectedSlot ? " (selected)" : "")}:");
                    var filterEntries = new List<object>();
                    entries.Add(new { slotId, selected = slotId == selectedSlot, filters = filterEntries });

                    foreach (JsonObject filter in filters)
                    {
                        string filterId = filter["id"]?.GetValue<string>() ?? "";
                        string shader = ClassicFilterPresets.ShaderNameOf(filterId);
                        ClassicFilterDefinition? definition = ClassicFilterCatalog.Find(shader);
                        string name = definition?.DisplayName
                            ?? filter["name"]?.GetValue<string>()
                            ?? shader;
                        var controlEntries = new List<object>();
                        filterEntries.Add(new { shader, name, filterId, controls = controlEntries });
                        if (!json)
                            ConsoleUi.Info($"      {name} ({shader})");

                        foreach (JsonNode? controlNode in filter["controls"] is JsonArray controls ? controls : new JsonArray())
                        {
                            if (controlNode is not JsonObject control)
                                continue;
                            int controlId = (int)(JsonNumber(control["id"]) ?? 0);
                            string controlType = control["controlType"]?.GetValue<string>() ?? "slider";
                            string controlName = definition?.FindControl(controlId)?.DisplayName
                                ?? control["displayName"]?.GetValue<string>()
                                ?? $"control {controlId}";
                            if (controlType.Equals("boolean", StringComparison.OrdinalIgnoreCase))
                            {
                                bool on = control["currentValue"] is JsonValue value && value.TryGetValue<bool>(out bool b) && b;
                                controlEntries.Add(new { id = controlId, name = controlName, type = "boolean", on });
                                if (!json)
                                    ConsoleUi.Info($"        - {controlName}: {(on ? "on" : "off")}");
                            }
                            else
                            {
                                double? current = JsonNumber(control["currentUIValue"]) ?? JsonNumber(control["currentValue"]);
                                double? min = JsonNumber(control["uiMinValue"]) ?? JsonNumber(control["minValue"]);
                                double? max = JsonNumber(control["uiMaxValue"]) ?? JsonNumber(control["maxValue"]);
                                controlEntries.Add(new { id = controlId, name = controlName, type = "slider", value = current, min, max });
                                if (!json)
                                    ConsoleUi.Info($"        - {controlName}: {current?.ToString("0.###") ?? "?"} ({min?.ToString("0.###") ?? "?"}..{max?.ToString("0.###") ?? "?"})");
                            }
                        }
                    }
                }

                if (!json && entries.Count == 0)
                    ConsoleUi.Info("    (no filters in any slot)");
            }

            output.Add(gameEntry);
        }

        if (json)
            ConsoleUi.Json(matches.Count == 1 ? output[0] : output);
        return ExitOk;
    }

    private static (int Slots, int Filters) SlotSummary(JsonObject game, SlotGroupKind kind)
    {
        JsonObject? group = ClassicFilterPresets.GetSlotGroup(game, kind);
        if (group is null)
            return (0, 0);
        int slots = 0;
        int filters = 0;
        foreach (JsonObject slot in ClassicFilterPresets.GetSlots(group))
        {
            int count = ClassicFilterPresets.GetFilters(slot).Count;
            if (count > 0)
            {
                slots++;
                filters += count;
            }
        }

        return (slots, filters);
    }

    private static double? JsonNumber(JsonNode? node)
    {
        if (node is JsonValue value && value.TryGetValue<double>(out double number))
            return number;
        return null;
    }

    private static int LiveProbe(Options options)
    {
        bool json = options.Bool("json");
        using var session = NvCameraSession.Connect();
        if (!json)
            ConsoleUi.Info($"connected as {session.System}:{session.Module}");
        int enabled = session.EnableModsSessionAsync().GetAwaiter().GetResult();
        var (major, minor, patch) = session.IpcVersion;
        if (!json)
            ConsoleUi.Info($"mods session: status={enabled} ipc={major}.{minor}.{patch}");
        var stack = session.GetStackInfoAsync().GetAwaiter().GetResult();
        if (!json)
            ConsoleUi.Info($"stack({stack.Count}): [{string.Join(", ", stack.Select(Path.GetFileName))}]");
        var catalogue = session.GetFilterListAsync().GetAwaiter().GetResult();
        if (!json)
            ConsoleUi.Info($"catalogue: {catalogue.Count} filters");

        string? query = options.Value("add");
        if (!string.IsNullOrWhiteSpace(query))
        {
            string needle = query.Trim();
            var match = catalogue.FirstOrDefault(f => f.Id.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || f.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || (Path.GetFileName(f.Id) ?? "").Contains(needle, StringComparison.OrdinalIgnoreCase));
            if (match.Id is null)
            {
                ConsoleUi.Error($"No filter matches '{query}'.");
                return ExitUsage;
            }

            int index = options.IntValue("index", 0);
            int addStatus = session.SetFilterAsync(match.Id, index).GetAwaiter().GetResult();
            if (!json)
                ConsoleUi.Info($"SetFilter({Path.GetFileName(match.Id)}, stackIdx {index}) -> status {addStatus}");
            Thread.Sleep(300);
            stack = session.GetStackInfoAsync().GetAwaiter().GetResult();
            if (!json)
                ConsoleUi.Info($"stack after add({stack.Count}): [{string.Join(", ", stack.Select(Path.GetFileName))}]");
            try
            {
                var props = session.GetFilterInfoAsync(index).GetAwaiter().GetResult();
                if (!json)
                    ConsoleUi.Info($"GetFilterInfo({index}) -> {Path.GetFileName(props.FilterId)} ({props.FilterDisplayNameEnglish ?? props.FilterDisplayName}) {props.Controls.Count} controls");
            }
            catch (Exception ex)
            {
                if (!json)
                    ConsoleUi.Warn($"GetFilterInfo({index}) failed: {ex.Message}");
            }

            if (options.Bool("remove"))
            {
                int removeStatus = session.RemoveFilterAsync(index).GetAwaiter().GetResult();
                if (!json)
                    ConsoleUi.Info($"RemoveFilter({index}) -> status {removeStatus}");
                Thread.Sleep(300);
                var after = session.GetStackInfoAsync().GetAwaiter().GetResult();
                if (!json)
                    ConsoleUi.Info($"stack after remove({after.Count}): [{string.Join(", ", after.Select(Path.GetFileName))}]");
            }
        }

        int disabled = session.DisableSessionAsync().GetAwaiter().GetResult();
        if (!json)
            ConsoleUi.Info($"session disabled: status={disabled}");
        return ExitOk;
    }

    private static int BusProbe(Options options)
    {
        string system = options.Value("system") ?? "Nvoc";
        string module = options.Value("module") ?? "Probe";
        int seconds = Math.Clamp(options.IntValue("seconds", 6), 1, 120);
        bool sendTest = options.Bool("send-test");
        bool json = options.Bool("json");

        var received = new ConcurrentQueue<(DateTime At, BusMessage Message, byte[] Raw)>();
        string? failure = null;
        AnselIpc.AnselFilterProperties? latestProps = null;
        object propsLock = new();
        using var client = MessageBusClient.Connect(system, module);
        client.MessageReceived += (message, raw) =>
        {
            received.Enqueue((DateTime.UtcNow, message, raw));
            try
            {
                if (message.Generic?.Data is { Length: > 0 } data)
                {
                    var props = AnselIpc.GetFilterProperties(AnselIpc.Parse(data));
                    if (props is not null)
                    {
                        lock (propsLock)
                            latestProps = props;
                    }
                }
            }
            catch
            {
                // Not an AnselIpc payload.
            }
        };
        client.ReceiveFailed += reason => failure ??= reason;

        if (!json)
        {
            ConsoleUi.Info($"joined MessageBus as {client.System}:{client.Module}");
            ConsoleUi.Info($"library: {client.LibraryPath}");
        }

        if (sendTest)
        {
            var probe = new BusMessage
            {
                UniqueId = MessageBusClient.NewUniqueId(),
                SourceSystem = client.System,
                SourceModule = client.Module,
                TargetSystem = "Nvoc",
                TargetModule = "ProbeSink",
                Generic = new BusGeneric
                {
                    Type = 0,
                    Data = Encoding.UTF8.GetBytes("{\"nvoc\":\"bus-probe\"}"),
                },
            };
            bool posted = client.PostMessage(probe);
            if (!json)
                ConsoleUi.Info($"send-test: posted={posted} target=Nvoc:ProbeSink bytes={probe.Encode().Length}");
        }

        if (options.Bool("ansel-requests"))
        {
            // Handshake first (the in-game NvCamera answered IpcVersionRequest in live
            // testing before any other request did), then the filter queries.
            bool enableSession = options.Bool("ansel-enable-session");
            var requestList = new List<(string Label, byte[] Payload, int PauseMs)>
            {
                ("IpcVersionRequest", AnselIpc.IpcVersionRequest(), 700),
            };
            if (enableSession)
            {
                requestList.Add(("SetAnselEnabledRequest(enable)", AnselIpc.SetAnselEnabledRequest(7, 9, 0, enabled: true), 700));
                requestList.Add(("GetAnselEnabledRequest", AnselIpc.WrapRequest(AnselIpc.EncodeRequest(AnselIpc.RequestGetAnselEnabled)), 500));
            }

            requestList.Add(("IsAnselAvailableRequest", AnselIpc.WrapRequest(AnselIpc.EncodeRequest(AnselIpc.RequestIsAnselAvailable)), 500));
            requestList.Add(("GetProcessInfoRequest", AnselIpc.WrapRequest(AnselIpc.EncodeRequest(AnselIpc.RequestGetProcessInfo)), 500));
            requestList.Add(("GetFeatureSetRequest", AnselIpc.WrapRequest(AnselIpc.EncodeRequest(AnselIpc.RequestGetFeatureSet)), 500));
            requestList.Add(("GetEnabledFeatureSetRequest", AnselIpc.WrapRequest(AnselIpc.EncodeRequest(AnselIpc.RequestGetEnabledFeatureSet)), 500));
            requestList.Add(("GetFilterListRequest", AnselIpc.GetFilterListRequest(), 700));
            requestList.Add(("GetStackInfoRequest", AnselIpc.GetStackInfoRequest(), 700));
            var requests = requestList.ToArray();
            foreach ((string label, byte[] payload, int pauseMs) in requests)
            {
                var request = new BusMessage
                {
                    UniqueId = MessageBusClient.NewUniqueId(),
                    SourceSystem = client.System,
                    SourceModule = client.Module,
                    TargetSystem = "Ansel",
                    TargetModule = "NvCamera",
                    Generic = new BusGeneric { Type = 0, Data = payload },
                };
                bool posted = client.PostMessage(request);
                if (!json)
                    ConsoleUi.Info($"ansel-probe: {label} posted={posted} target=Ansel:NvCamera ansel={payload.Length}B");
                Thread.Sleep(pauseMs);
            }
        }

        if (options.Bool("ansel-control-demo"))
        {
            int stackIdx = options.IntValue("stack", 1);
            double targetUi = options.DoubleValue("intensity", 85);
            BusMessage MakeRequest(byte[] payload) => new()
            {
                UniqueId = MessageBusClient.NewUniqueId(),
                SourceSystem = client.System,
                SourceModule = client.Module,
                TargetSystem = "Ansel",
                TargetModule = "NvCamera",
                Generic = new BusGeneric { Type = 0, Data = payload },
            };

            client.PostMessage(MakeRequest(AnselIpc.GetFilterInfoRequest(stackIdx)));
            Thread.Sleep(800);
            AnselIpc.AnselFilterProperties? props;
            lock (propsLock)
                props = latestProps;
            var control = props?.Controls.FirstOrDefault(c => c.FloatValues.Count > 0);
            if (props is null || control is null)
            {
                if (!json)
                    ConsoleUi.Info($"ansel-control-demo: no float control captured for stack {stackIdx}");
            }
            else
            {
                var f = control.FloatValues[0];
                float targetRaw = (float)(f.Minimum + (targetUi - control.MinValueUi) / (control.MaxValueUi - control.MinValueUi) * (f.Maximum - f.Minimum));
                float originalRaw = f.Current;
                if (!json)
                    ConsoleUi.Info($"ansel-control-demo: {Path.GetFileName(props.FilterId)} stack {stackIdx} control #{control.ControlId} ({control.DisplayNameEnglish ?? control.DisplayName}) raw {originalRaw:0.###} -> {targetRaw:0.###} (UI {targetUi})");
                client.PostMessage(MakeRequest(AnselIpc.SetFilterAttributeFloatRequest(props.FilterId, stackIdx, control.ControlId, targetRaw)));
                Thread.Sleep(700);
                client.PostMessage(MakeRequest(AnselIpc.GetFilterInfoRequest(stackIdx)));
                Thread.Sleep(700);
                if (!json)
                    ConsoleUi.Info($"ansel-control-demo: restoring raw {originalRaw:0.###}");
                client.PostMessage(MakeRequest(AnselIpc.SetFilterAttributeFloatRequest(props.FilterId, stackIdx, control.ControlId, originalRaw)));
                Thread.Sleep(700);
                client.PostMessage(MakeRequest(AnselIpc.GetFilterInfoRequest(stackIdx)));
                Thread.Sleep(600);
            }
        }

        if (!json)
            ConsoleUi.Info($"listening for {seconds}s ...");

        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
            Thread.Sleep(100);

        if (options.Bool("ansel-enable-session"))
        {
            var disable = new BusMessage
            {
                UniqueId = MessageBusClient.NewUniqueId(),
                SourceSystem = client.System,
                SourceModule = client.Module,
                TargetSystem = "Ansel",
                TargetModule = "NvCamera",
                Generic = new BusGeneric { Type = 0, Data = AnselIpc.SetAnselEnabledRequest(7, 9, 0, enabled: false, leaveFiltersEnabled: true, pauseApplication: false) },
            };
            bool posted = client.PostMessage(disable);
            if (!json)
                ConsoleUi.Info($"ansel-probe: SetAnselEnabledRequest(disable) posted={posted}");
            Thread.Sleep(300);
        }

        var items = received.ToArray();
        if (json)
        {
            ConsoleUi.Json(items.Select(i => new
            {
                at = i.At.ToString("O"),
                sourceSystem = i.Message.SourceSystem,
                sourceModule = i.Message.SourceModule,
                targetSystem = i.Message.TargetSystem,
                targetModule = i.Message.TargetModule,
                joined = i.Message.Joined,
                statusCode = i.Message.Status?.Code,
                genericType = i.Message.Generic?.Type,
                genericLength = i.Message.Generic?.Data?.Length ?? 0,
                genericPreview = BusPreview(i.Message.Generic?.Data),
                peers = i.Message.Peers.Count,
                peerNames = i.Message.Peers.Select(p => p.System + ":" + p.Module).ToArray(),
                ansel = BusAnselSummary(i.Message.Generic?.Data),
                referenceUniqueId = i.Message.ReferenceUniqueId,
                bytes = i.Raw.Length,
            }).ToArray());
            return ExitOk;
        }

        ConsoleUi.Info($"received {items.Length} message(s)" + (failure is null ? "" : $" (last decode failure: {failure})"));
        foreach (var item in items)
        {
            var m = item.Message;
            string target = string.IsNullOrEmpty(m.TargetSystem) && string.IsNullOrEmpty(m.TargetModule)
                ? "*"
                : $"{m.TargetSystem}:{m.TargetModule}";
            var extras = new List<string>();
            if (m.Joined is not null)
                extras.Add($"joined={m.Joined}");
            if (m.Status?.Code is not null)
                extras.Add($"status={m.Status.Code}");
            if (m.Peers.Count > 0)
            {
                var names = string.Join(", ", m.Peers.Take(8).Select(p => p.System + ":" + p.Module));
                extras.Add($"peers={m.Peers.Count}[{names}{(m.Peers.Count > 8 ? ", ..." : "")}]");
            }
            if (m.Generic is not null)
                extras.Add($"generic.type={m.Generic.Type?.ToString() ?? "-"} data={m.Generic.Data?.Length ?? 0}B {BusPreview(m.Generic.Data)}");
            string? ansel = BusAnselSummary(m.Generic?.Data);
            if (ansel is not null)
                extras.Add("ansel: " + ansel);
            if (!string.IsNullOrEmpty(m.ReferenceUniqueId))
                extras.Add($"ref={m.ReferenceUniqueId}");
            ConsoleUi.Info($"[{item.At:HH:mm:ss.fff}] {m.SourceSystem}:{m.SourceModule} -> {target}  {string.Join(" ", extras)}".TrimEnd());
        }

        return ExitOk;
    }

    private static string? BusAnselSummary(byte[]? data)
    {
        if (data is null || data.Length == 0)
            return null;
        try
        {
            return AnselIpc.Summarize(AnselIpc.Parse(data));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string BusPreview(byte[]? data)
    {
        if (data is null || data.Length == 0)
            return "";
        int n = Math.Min(data.Length, 96);
        for (var i = 0; i < n; i++)
        {
            if (data[i] < 0x20 || data[i] > 0x7E)
                return "";
        }

        string text = Encoding.ASCII.GetString(data, 0, n);
        return "\"" + (text.Length > 72 ? text[..72] : text) + (data.Length > n ? "..." : "") + "\"";
    }

    private static int PrintHelp()
    {
        ConsoleUi.Info($"nvoc {Version} — Open NVIDIA App");
        ConsoleUi.Info("");
        ConsoleUi.Info("usage: nvoc <command> [options]");
        ConsoleUi.Info("");
        ConsoleUi.Info("commands:");
        ConsoleUi.Info("  status                                  NVAPI, driver, DRS store and backup state");
        ConsoleUi.Info("  discover [--filter TERM[,TERM]]         enumerate matching driver setting IDs by name");
        ConsoleUi.Info("  profiles [--filter TEXT] [--json]       list DRS profiles");
        ConsoleUi.Info("  programs [--root DIR] [--broad] [--all] [--json] installed programs with a driver profile");
        ConsoleUi.Info("            --broad also sweep Program Files (apps); --all shows name-collision matches");
        ConsoleUi.Info("  settings <profile|global|base> [--json] list the settings stored in one profile (read-only)");
        ConsoleUi.Info("  profile create <name> | delete <name> --yes  create/delete a named profile");
        ConsoleUi.Info("  get <profile|global|base> [setting]     read P0 settings (or one setting)");
        ConsoleUi.Info("  set <profile|global> <setting> <value>  write one setting through NVAPI/DRS");
        ConsoleUi.Info("  hdr <profile|global> on|off|status      apply RTX HDR (driver path by default)");
        ConsoleUi.Info("      --overlay --peak N --gamma G --saturation N --flags 0xNN [--live] [--pid N]");
        ConsoleUi.Info("  dv <profile|global> on|off|set|status   RTX Dynamic Vibrance");
        ConsoleUi.Info("      --intensity N --saturation N [--live] [--pid N]");
        ConsoleUi.Info("      --live applies to the running game over NVAPI (--pid overrides auto-detection)");
        ConsoleUi.Info("  windows-hdr [status|on|off] [--json]    Windows HDR on the primary display (as Win + Alt + B)");
        ConsoleUi.Info("  unlock [status|on|off] [game-dir] [--json]");
        ConsoleUi.Info("                                          RtxHdrUnlock 2000-nit proxy: GPU/SM build + deploy/remove");
        ConsoleUi.Info("  live list|stack [--json]                live NvCamera filter catalogue / stack + controls");
        ConsoleUi.Info("  live add <filter> [--index N]           add a filter at the next stack index (or --index N)");
        ConsoleUi.Info("  live remove <stack-index>               remove a filter from the live stack");
        ConsoleUi.Info("  live set <stack-index> <control> <value>  set a slider (UI value) or boolean (on/off)");
        ConsoleUi.Info("  live reset <stack-index> | --all        reset one filter or the whole stack to defaults");
        ConsoleUi.Info("  backup [--label TEXT] | --list          back up the DRS store (SHA-256 verified)");
        ConsoleUi.Info("  reset <profile|global> <setting>        restore a setting to the driver default");
        ConsoleUi.Info("  doctor [--json]                         environment and catalog checks");
        ConsoleUi.Info("  filters list | show <exe-fragment> [--json]  stored classic-filter presets (read-only)");
        ConsoleUi.Info("  live-probe [--add FILTER] [--index N] [--remove] [--json]  live NvCamera session check (driver)");
        ConsoleUi.Info("  bus-probe [--system S] [--module M] [--seconds N] [--send-test] [--json]");
        ConsoleUi.Info("                                          MessageBus transport probe (diagnostic; default Nvoc:Probe)");
        ConsoleUi.Info("  about                                   version and scope");
        ConsoleUi.Info("");
        ConsoleUi.Info("global options:");
        ConsoleUi.Info("  --dry-run       show intended writes, change nothing");
        ConsoleUi.Info("  --version       print version;  --help  print this help");
        ConsoleUi.Info("  --elevate       relaunch elevated via UAC (needed for driver HDR rows)");
        ConsoleUi.Info("  --json          machine-readable output (status/profiles/get/doctor/backup)");
        return ExitOk;
    }

    private static string[] NvidiaProcessNames()
    {
        try
        {
            var wanted = new[] { "NVIDIA app", "NVIDIA Overlay", "NvContainer", "NVIDIA Share" };
            return Process.GetProcesses()
                .Select(p => p.ProcessName)
                .Where(name => wanted.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}
