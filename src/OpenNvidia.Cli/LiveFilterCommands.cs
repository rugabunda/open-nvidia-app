using System.Globalization;
using OpenNvidia.Core.NvCamera;

namespace OpenNvidia.Cli;

internal static partial class Program
{
    private sealed record LiveFilterEntry(int StackIndex, string FilterId, string DisplayName, AnselIpc.AnselFilterProperties Properties);

    private static int LiveUsage()
    {
        ConsoleUi.Error("usage: nvoc live list | stack [--json]");
        ConsoleUi.Error("       nvoc live add <filter> [--index N]");
        ConsoleUi.Error("       nvoc live remove <stack-index>");
        ConsoleUi.Error("       nvoc live set <stack-index> <control-id|name> <value>");
        ConsoleUi.Error("       nvoc live reset <stack-index> | --all");
        return ExitUsage;
    }

    private static int LiveCommand(Options options)
    {
        if (options.Positionals.Count == 0)
            return LiveUsage();

        string action = options.Positionals[0].ToLowerInvariant();
        bool json = options.Bool("json");
        return action switch
        {
            "list" when options.Positionals.Count == 1 => WithLiveSession(session => LiveList(session, json)),
            "stack" when options.Positionals.Count == 1 => WithLiveSession(session => LiveStack(session, json)),
            "add" when options.Positionals.Count == 2 => WithLiveSession(session => LiveAdd(session, options.Positionals[1], options, json)),
            "remove" when options.Positionals.Count == 2 => WithLiveSession(session => LiveRemove(session, options.Positionals[1], json)),
            "set" when options.Positionals.Count == 4 => WithLiveSession(session => LiveSet(session, options.Positionals[1], options.Positionals[2], options.Positionals[3], json)),
            "reset" => WithLiveSession(session => LiveReset(session, options, json)),
            _ => LiveUsage(),
        };
    }

    private static int WithLiveSession(Func<NvCameraSession, int> action)
    {
        using NvCameraSession session = NvCameraSession.Connect();
        try
        {
            session.EnableModsSessionAsync().GetAwaiter().GetResult();
            return action(session);
        }
        finally
        {
            try
            {
                if (session.SessionEnabled)
                    session.DisableSessionAsync().GetAwaiter().GetResult();
            }
            catch
            {
                // Session teardown is best-effort; Dispose still releases the bus identity.
            }
        }
    }

    private static int LiveList(NvCameraSession session, bool json)
    {
        IReadOnlyList<(string Id, string Name)> catalogue = session.GetFilterListAsync().GetAwaiter().GetResult();
        if (json)
        {
            ConsoleUi.Json(new
            {
                count = catalogue.Count,
                filters = catalogue.Select(filter => new
                {
                    name = filter.Name,
                    file = Path.GetFileName(filter.Id),
                    id = filter.Id,
                }),
            });
            return ExitOk;
        }

        ConsoleUi.Info($"Connected: IPC {session.IpcVersion.Major}.{session.IpcVersion.Minor}.{session.IpcVersion.Patch}; {catalogue.Count} filter(s) available.");
        var rows = catalogue
            .Select(filter => new[] { filter.Name, Path.GetFileName(filter.Id) })
            .ToList();
        if (rows.Count > 0)
            ConsoleUi.Table(rows, "FILTER", "FILE");
        return ExitOk;
    }

    private static int LiveStack(NvCameraSession session, bool json)
    {
        var (entries, stackIds) = ReadLiveStack(session);
        if (json)
        {
            ConsoleUi.Json(new
            {
                count = entries.Count,
                stack = entries.Select(entry => new
                {
                    stackIndex = entry.StackIndex,
                    filterId = entry.FilterId,
                    file = Path.GetFileName(entry.FilterId),
                    filter = entry.DisplayName,
                    controls = entry.Properties.Controls.Select(ControlToJson).ToList(),
                }),
            });
            return ExitOk;
        }

        if (entries.Count == 0)
        {
            ConsoleUi.Info($"Connected: IPC {session.IpcVersion.Major}.{session.IpcVersion.Minor}.{session.IpcVersion.Patch}; the live filter stack is empty.");
            return ExitOk;
        }

        ConsoleUi.Info($"Live filter stack: {entries.Count} filter(s).");
        foreach (LiveFilterEntry entry in entries)
        {
            ConsoleUi.Info($"[{entry.StackIndex}] {entry.DisplayName} ({Path.GetFileName(entry.FilterId)})");
            foreach (AnselIpc.AnselControlInfo control in entry.Properties.Controls)
                ConsoleUi.Info("    " + DescribeLiveControl(control));
        }

        return ExitOk;
    }

    private static int LiveAdd(NvCameraSession session, string query, Options options, bool json)
    {
        IReadOnlyList<(string Id, string Name)> catalogue = session.GetFilterListAsync().GetAwaiter().GetResult();
        var matches = MatchCatalogue(catalogue, query);
        if (matches.Count == 0)
        {
            ReportLiveError(json, $"No filter matches '{query}'. Run 'nvoc live list' to see available filters.");
            return ExitUsage;
        }
        if (matches.Count > 1)
        {
            ReportLiveError(json,
                $"Filter '{query}' is ambiguous: " + string.Join(", ", matches.Select(m => $"{m.Name} ({Path.GetFileName(m.Id)})")) + ".");
            return ExitUsage;
        }

        var (id, name) = matches[0];
        int index;
        if (options.Has("index"))
        {
            if (!int.TryParse(options.Value("index"), out index) || index < 0)
            {
                ReportLiveError(json, "--index must be a non-negative stack index.");
                return ExitUsage;
            }
        }
        else
        {
            IReadOnlyList<string> stack = session.GetStackInfoAsync().GetAwaiter().GetResult();
            index = stack.Count(stackId => !IsNoneFilter(stackId));
        }

        int status = session.SetFilterAsync(id, index).GetAwaiter().GetResult();
        bool ok = status == NvCameraSession.StatusOk;
        if (!ok)
        {
            ReportLiveError(json, $"Add {name} at stack index {index} failed: game returned status {status}.");
            return ExitBlocked;
        }

        Thread.Sleep(200);
        var (entries, _) = ReadLiveStack(session);
        if (json)
        {
            ConsoleUi.Json(new
            {
                ok,
                action = "add",
                status,
                filter = name,
                file = Path.GetFileName(id),
                id,
                stackIndex = index,
                stack = StackToJson(entries),
            });
        }
        else
        {
            ConsoleUi.Info($"Added {name} ({Path.GetFileName(id)}) at stack index {index}.");
            PrintStackSummary(entries);
        }

        return ExitOk;
    }

    private static int LiveRemove(NvCameraSession session, string indexText, bool json)
    {
        if (!int.TryParse(indexText, out int index) || index < 0)
        {
            ReportLiveError(json, "Stack index must be a non-negative integer.");
            return ExitUsage;
        }

        int status = session.RemoveFilterAsync(index).GetAwaiter().GetResult();
        bool ok = status == NvCameraSession.StatusOk;
        if (!ok)
        {
            ReportLiveError(json, $"Remove stack index {index} failed: game returned status {status}.");
            return ExitBlocked;
        }

        Thread.Sleep(200);
        var (entries, _) = ReadLiveStack(session);
        if (json)
        {
            ConsoleUi.Json(new
            {
                ok,
                action = "remove",
                status,
                stackIndex = index,
                stack = StackToJson(entries),
            });
        }
        else
        {
            ConsoleUi.Info($"Removed stack index {index}.");
            PrintStackSummary(entries);
        }

        return ExitOk;
    }

    private static int LiveSet(NvCameraSession session, string indexText, string controlQuery, string valueText, bool json)
    {
        if (!int.TryParse(indexText, out int index) || index < 0)
        {
            ReportLiveError(json, "Stack index must be a non-negative integer.");
            return ExitUsage;
        }

        IReadOnlyList<string> stackIds = session.GetStackInfoAsync().GetAwaiter().GetResult();
        if (index >= stackIds.Count || IsNoneFilter(stackIds[index]))
        {
            ReportLiveError(json, $"No live filter at stack index {index}. Run 'nvoc live stack' to list indices.");
            return ExitUsage;
        }

        AnselIpc.AnselFilterProperties info = session.GetFilterInfoAsync(index).GetAwaiter().GetResult();
        string filterId = string.IsNullOrWhiteSpace(info.FilterId) ? stackIds[index] : info.FilterId;
        AnselIpc.AnselControlInfo? control = FindControl(info, controlQuery);
        if (control is null)
        {
            ReportLiveError(json,
                $"No control matches '{controlQuery}' in stack index {index}. Controls: " +
                string.Join(", ", info.Controls.Select(c => $"#{c.ControlId} {ControlName(c)}")) + ".");
            return ExitUsage;
        }

        int status;
        object value;
        if (IsBooleanControl(control))
        {
            if (!TryParseBool(valueText, out bool boolValue))
            {
                ReportLiveError(json, $"Value '{valueText}' is not a boolean (use on/off or true/false).");
                return ExitUsage;
            }

            status = session.SetFilterAttributeBoolAsync(filterId, index, control.ControlId, new[] { boolValue }).GetAwaiter().GetResult();
            value = boolValue;
        }
        else if (IsSliderControl(control))
        {
            if (!double.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out double uiValue))
            {
                ReportLiveError(json, $"Value '{valueText}' is not a number.");
                return ExitUsage;
            }

            AnselIpc.AnselFloatValue floatValue = control.FloatValues[0];
            float raw = SliderUiToRaw(control, floatValue, uiValue);
            status = session.SetFilterAttributeFloatAsync(filterId, index, control.ControlId, new[] { raw }).GetAwaiter().GetResult();
            value = new { ui = Math.Clamp(uiValue, SliderMinUi(control), SliderMaxUi(control)), raw };
        }
        else
        {
            ReportLiveError(json, $"Control #{control.ControlId} {ControlName(control)} has no slider or boolean values.");
            return ExitUsage;
        }

        bool ok = status == NvCameraSession.StatusOk;
        if (!ok)
        {
            ReportLiveError(json, $"Set {ControlName(control)} on stack index {index} failed: game returned status {status}.");
            return ExitBlocked;
        }

        Thread.Sleep(120);
        string readback = string.Empty;
        try
        {
            AnselIpc.AnselFilterProperties after = session.GetFilterInfoAsync(index).GetAwaiter().GetResult();
            AnselIpc.AnselControlInfo? updated = after.Controls.FirstOrDefault(c => c.ControlId == control.ControlId);
            if (updated is not null)
                readback = DescribeLiveControl(updated);
        }
        catch
        {
            // Read-back is informational only; the set request already succeeded.
        }

        if (json)
        {
            ConsoleUi.Json(new
            {
                ok,
                action = "set",
                status,
                stackIndex = index,
                filter = FirstNonEmpty(info.FilterDisplayNameEnglish, info.FilterDisplayName, Path.GetFileNameWithoutExtension(filterId)),
                controlId = control.ControlId,
                control = ControlName(control),
                value,
                readback,
            });
        }
        else
        {
            ConsoleUi.Info($"Set {ControlName(control)} on stack index {index} (status {status}).");
            if (readback.Length > 0)
                ConsoleUi.Info("  " + readback);
        }

        return ExitOk;
    }

    private static int LiveReset(NvCameraSession session, Options options, bool json)
    {
        bool all = options.Bool("all");
        if (all)
        {
            if (options.Positionals.Count > 1)
                return LiveUsage();

            int status = session.ResetEntireStackAsync().GetAwaiter().GetResult();
            bool ok = status == NvCameraSession.StatusOk;
            if (!ok)
            {
                ReportLiveError(json, $"Reset entire stack failed: game returned status {status}.");
                return ExitBlocked;
            }

            if (json)
                ConsoleUi.Json(new { ok, action = "reset", status, all = true });
            else
                ConsoleUi.Info($"Reset the entire live filter stack to defaults (status {status}).");
            return ExitOk;
        }

        if (options.Positionals.Count != 2 || !int.TryParse(options.Positionals[1], out int index) || index < 0)
            return LiveUsage();

        int filterStatus = session.ResetFilterValuesAsync(index).GetAwaiter().GetResult();
        bool filterOk = filterStatus == NvCameraSession.StatusOk;
        if (!filterOk)
        {
            ReportLiveError(json, $"Reset stack index {index} failed: game returned status {filterStatus}.");
            return ExitBlocked;
        }

        if (json)
            ConsoleUi.Json(new { ok = filterOk, action = "reset", status = filterStatus, stackIndex = index });
        else
            ConsoleUi.Info($"Reset stack index {index} to defaults (status {filterStatus}).");
        return ExitOk;
    }

    private static (List<LiveFilterEntry> Entries, IReadOnlyList<string> StackIds) ReadLiveStack(NvCameraSession session)
    {
        IReadOnlyList<string> stackIds = session.GetStackInfoAsync().GetAwaiter().GetResult();
        var entries = new List<LiveFilterEntry>();
        for (int i = 0; i < stackIds.Count; i++)
        {
            string stackId = stackIds[i];
            if (IsNoneFilter(stackId))
                continue;

            AnselIpc.AnselFilterProperties info = session.GetFilterInfoAsync(i).GetAwaiter().GetResult();
            string filterId = string.IsNullOrWhiteSpace(info.FilterId) ? stackId : info.FilterId;
            string display = FirstNonEmpty(
                info.FilterDisplayNameEnglish,
                info.FilterDisplayName,
                Path.GetFileNameWithoutExtension(filterId),
                filterId);
            entries.Add(new LiveFilterEntry(i, filterId, display, info));
        }

        return (entries, stackIds);
    }

    private static List<(string Id, string Name)> MatchCatalogue(IReadOnlyList<(string Id, string Name)> catalogue, string query)
    {
        string needle = query.Trim();
        var exact = catalogue.Where(filter =>
            string.Equals(filter.Name, needle, StringComparison.OrdinalIgnoreCase)
            || string.Equals(filter.Id, needle, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(filter.Id), needle, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileNameWithoutExtension(filter.Id), needle, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count > 0)
            return exact;

        return catalogue.Where(filter =>
            filter.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || filter.Id.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(filter.Id).Contains(needle, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static AnselIpc.AnselControlInfo? FindControl(AnselIpc.AnselFilterProperties info, string query)
    {
        string needle = query.Trim();
        if (int.TryParse(needle, out int controlId))
        {
            AnselIpc.AnselControlInfo? byId = info.Controls.FirstOrDefault(c => c.ControlId == controlId);
            if (byId is not null)
                return byId;
        }

        var exact = info.Controls.Where(c =>
            string.Equals(ControlName(c), needle, StringComparison.OrdinalIgnoreCase)
            || string.Equals(c.DisplayName, needle, StringComparison.OrdinalIgnoreCase)
            || string.Equals(c.DisplayNameEnglish, needle, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count > 0)
            return exact[0];

        var partial = info.Controls.Where(c =>
            ControlName(c).Contains(needle, StringComparison.OrdinalIgnoreCase)
            || c.DisplayName.Contains(needle, StringComparison.OrdinalIgnoreCase)).ToList();
        return partial.Count == 1 ? partial[0] : null;
    }

    private static bool IsSliderControl(AnselIpc.AnselControlInfo control)
    {
        if (control.ControlType == AnselIpc.ControlTypeSlider)
            return control.FloatValues.Count > 0;
        if (control.ControlType == AnselIpc.ControlTypeBoolean)
            return false;
        return control.FloatValues.Count > 0 && control.BoolValues.Count == 0;
    }

    private static bool IsBooleanControl(AnselIpc.AnselControlInfo control)
    {
        if (control.ControlType == AnselIpc.ControlTypeBoolean)
            return control.BoolValues.Count > 0;
        if (control.ControlType == AnselIpc.ControlTypeSlider)
            return false;
        return control.BoolValues.Count > 0 && control.FloatValues.Count == 0;
    }

    private static object ControlToJson(AnselIpc.AnselControlInfo control)
    {
        string name = ControlName(control);
        if (IsBooleanControl(control))
        {
            AnselIpc.AnselBoolValue value = control.BoolValues[0];
            return new
            {
                controlId = control.ControlId,
                name,
                kind = "boolean",
                value = value.Current,
                defaultValue = value.Default,
            };
        }

        if (IsSliderControl(control))
        {
            AnselIpc.AnselFloatValue value = control.FloatValues[0];
            double minUi = SliderMinUi(control);
            double maxUi = SliderMaxUi(control);
            return new
            {
                controlId = control.ControlId,
                name,
                kind = "slider",
                unit = string.IsNullOrWhiteSpace(control.MeasurementUnit) ? null : control.MeasurementUnit.Trim(),
                ui = SliderRawToUi(control, value, value.Current),
                defaultUi = SliderRawToUi(control, value, value.Default),
                minUi,
                maxUi,
                raw = value.Current,
                rawDefault = value.Default,
                rawMin = value.Minimum,
                rawMax = value.Maximum,
                rawStep = value.StepSize,
                decimals = SliderDecimals(control),
            };
        }

        return new
        {
            controlId = control.ControlId,
            name,
            kind = "unsupported",
            controlType = control.ControlType,
        };
    }

    private static string DescribeLiveControl(AnselIpc.AnselControlInfo control)
    {
        string name = ControlName(control);
        if (IsBooleanControl(control))
        {
            AnselIpc.AnselBoolValue value = control.BoolValues[0];
            return $"#{control.ControlId} {name} [boolean] = {(value.Current ? "on" : "off")} (default {(value.Default ? "on" : "off")})";
        }

        if (IsSliderControl(control))
        {
            AnselIpc.AnselFloatValue value = control.FloatValues[0];
            double ui = SliderRawToUi(control, value, value.Current);
            double defaultUi = SliderRawToUi(control, value, value.Default);
            string unit = string.IsNullOrWhiteSpace(control.MeasurementUnit) ? string.Empty : control.MeasurementUnit.Trim();
            return $"#{control.ControlId} {name} [slider] = {FormatUi(control, ui)}{unit} (default {FormatUi(control, defaultUi)}{unit}; range " +
                   $"{FormatUi(control, SliderMinUi(control))}..{FormatUi(control, SliderMaxUi(control))}; raw {value.Current.ToString("0.###", CultureInfo.InvariantCulture)})";
        }

        return $"#{control.ControlId} {name} [type {control.ControlType}]";
    }

    private static double SliderMinUi(AnselIpc.AnselControlInfo control)
        => float.IsFinite(control.MinValueUi) ? control.MinValueUi : 0;

    private static double SliderMaxUi(AnselIpc.AnselControlInfo control)
    {
        double min = SliderMinUi(control);
        double max = float.IsFinite(control.MaxValueUi) ? control.MaxValueUi : min + 1;
        return max > min ? max : min + 1;
    }

    private static int SliderDecimals(AnselIpc.AnselControlInfo control)
        => Math.Clamp(control.UiPrecision, 0, 4);

    private static double SliderRawToUi(AnselIpc.AnselControlInfo control, AnselIpc.AnselFloatValue value, double raw)
    {
        double rawMin = double.IsFinite(value.Minimum) ? value.Minimum : 0;
        double rawMax = double.IsFinite(value.Maximum) ? value.Maximum : rawMin;
        double rawRange = rawMax - rawMin;
        double minUi = SliderMinUi(control);
        double uiRange = SliderMaxUi(control) - minUi;
        if (!(rawRange > 0) || !(uiRange > 0))
            return minUi;
        double t = Math.Clamp((raw - rawMin) / rawRange, 0.0, 1.0);
        return minUi + t * uiRange;
    }

    private static float SliderUiToRaw(AnselIpc.AnselControlInfo control, AnselIpc.AnselFloatValue value, double ui)
    {
        double rawMin = double.IsFinite(value.Minimum) ? value.Minimum : 0;
        double rawMax = double.IsFinite(value.Maximum) ? value.Maximum : rawMin;
        double rawStep = double.IsFinite(value.StepSize) ? value.StepSize : 0;
        double rawRange = rawMax - rawMin;
        double minUi = SliderMinUi(control);
        double maxUi = SliderMaxUi(control);
        double uiRange = maxUi - minUi;

        if (!(rawRange > 0))
            return (float)rawMin;
        if (!(uiRange > 0))
            return (float)(ui >= maxUi ? rawMax : rawMin);

        double clamped = Math.Clamp(double.IsFinite(ui) ? ui : minUi, minUi, maxUi);
        double raw = rawMin + (clamped - minUi) / uiRange * rawRange;
        if (double.IsFinite(rawStep) && rawStep > 0 && rawStep <= rawRange)
            raw = rawMin + Math.Round((raw - rawMin) / rawStep, MidpointRounding.AwayFromZero) * rawStep;
        double lo = Math.Min(rawMin, rawMax);
        double hi = Math.Max(rawMin, rawMax);
        return (float)Math.Clamp(raw, lo, hi);
    }

    private static string FormatUi(AnselIpc.AnselControlInfo control, double value)
        => value.ToString("F" + SliderDecimals(control), CultureInfo.InvariantCulture);

    private static bool TryParseBool(string text, out bool value)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "on":
            case "true":
            case "1":
            case "yes":
                value = true;
                return true;
            case "off":
            case "false":
            case "0":
            case "no":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private static string ControlName(AnselIpc.AnselControlInfo control)
        => FirstNonEmpty(control.DisplayNameEnglish, control.DisplayName, $"Control {control.ControlId}");

    private static string FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? string.Empty;

    private static bool IsNoneFilter(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return true;
        string trimmed = id.Trim();
        return string.Equals(trimmed, "None", StringComparison.OrdinalIgnoreCase)
               || string.Equals(Path.GetFileNameWithoutExtension(trimmed), "None", StringComparison.OrdinalIgnoreCase);
    }

    private static void PrintStackSummary(List<LiveFilterEntry> entries)
    {
        if (entries.Count == 0)
        {
            ConsoleUi.Info("The live filter stack is now empty.");
            return;
        }

        foreach (LiveFilterEntry entry in entries)
            ConsoleUi.Info($"  [{entry.StackIndex}] {entry.DisplayName} ({Path.GetFileName(entry.FilterId)})");
    }

    private static List<object> StackToJson(List<LiveFilterEntry> entries)
        => entries.Select(entry => (object)new
        {
            stackIndex = entry.StackIndex,
            filterId = entry.FilterId,
            file = Path.GetFileName(entry.FilterId),
            filter = entry.DisplayName,
        }).ToList();

    private static void ReportLiveError(bool json, string message)
    {
        if (json)
            ConsoleUi.Json(new { ok = false, error = message });
        else
            ConsoleUi.Error(message);
    }
}
