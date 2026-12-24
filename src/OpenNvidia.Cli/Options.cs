using System.Globalization;

namespace OpenNvidia.Cli;

internal sealed class Options
{
    private static readonly HashSet<string> BooleanFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "all",
        "ansel-control-demo",
        "ansel-enable-session",
        "ansel-requests",
        "broad",
        "dry-run",
        "json",
        "list",
        "live",
        "overlay",
        "remove",
        "send-test",
        "yes",
    };

    private readonly Dictionary<string, string?> _flags = new(StringComparer.OrdinalIgnoreCase);

    private Options()
    {
    }

    public List<string> Positionals { get; } = new();

    public static Options Parse(IEnumerable<string> args)
    {
        var options = new Options();
        var list = args.ToList();

        for (var i = 0; i < list.Count; i++)
        {
            var arg = list[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal) || arg.Length == 2)
            {
                options.Positionals.Add(arg);
                continue;
            }

            var body = arg[2..];
            var equals = body.IndexOf('=');
            if (equals >= 0)
            {
                options._flags[body[..equals]] = body[(equals + 1)..];
                continue;
            }

            if (BooleanFlags.Contains(body))
            {
                options._flags[body] = "true";
                continue;
            }

            if (i + 1 < list.Count && !list[i + 1].StartsWith("--", StringComparison.Ordinal))
                options._flags[body] = list[++i];
            else
                options._flags[body] = null;
        }

        return options;
    }

    public bool Has(string name) => _flags.ContainsKey(name);

    public string? Value(string name) => _flags.TryGetValue(name, out var value) ? value : null;

    public int IntValue(string name, int fallback)
    {
        if (!_flags.TryGetValue(name, out string? text))
            return fallback;
        if (text is not null
            && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            return value;
        throw new ArgumentException($"--{name} requires an integer value.");
    }

    public double DoubleValue(string name, double fallback)
    {
        if (!_flags.TryGetValue(name, out string? text))
            return fallback;
        if (text is not null
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            return value;
        throw new ArgumentException($"--{name} requires a numeric value.");
    }

    public bool Bool(string name)
    {
        if (!_flags.TryGetValue(name, out string? text))
            return false;
        if (text is null)
            return true;
        return !(text.Equals("false", StringComparison.OrdinalIgnoreCase)
                 || text.Equals("0", StringComparison.Ordinal)
                 || text.Equals("no", StringComparison.OrdinalIgnoreCase)
                 || text.Equals("off", StringComparison.OrdinalIgnoreCase));
    }
}
