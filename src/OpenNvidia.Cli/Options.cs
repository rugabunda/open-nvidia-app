namespace OpenNvidia.Cli;

internal sealed class Options
{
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

            if (i + 1 < list.Count && !list[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                options._flags[body] = list[++i];
            }
            else
            {
                options._flags[body] = null;
            }
        }

        return options;
    }

    public bool Has(string name) => _flags.ContainsKey(name);

    public string? Value(string name) => _flags.TryGetValue(name, out var value) ? value : null;

    public int IntValue(string name, int fallback)
        => Value(name) is { } text && int.TryParse(text, out var value) ? value : fallback;

    public double DoubleValue(string name, double fallback)
        => Value(name) is { } text && double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    public bool Bool(string name) => Has(name);
}
