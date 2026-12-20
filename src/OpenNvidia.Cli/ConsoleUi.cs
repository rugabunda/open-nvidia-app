using System.Text.Json;

namespace OpenNvidia.Cli;

internal static class ConsoleUi
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public static void Info(string message) => Console.Out.WriteLine(message);

    public static void Warn(string message) => Console.Error.WriteLine("warning: " + message);

    public static void Error(string message) => Console.Error.WriteLine("error: " + message);

    public static void Json(object value) => Console.Out.WriteLine(JsonSerializer.Serialize(value, JsonOptions));

    public static void Table(IReadOnlyList<string[]> rows, params string[] headers)
    {
        var widths = new int[headers.Length];
        for (var i = 0; i < headers.Length; i++)
            widths[i] = headers[i].Length;

        foreach (var row in rows)
        {
            for (var i = 0; i < row.Length && i < widths.Length; i++)
                widths[i] = Math.Max(widths[i], row[i].Length);
        }

        Info(string.Join("  ", headers.Select((h, i) => h.PadRight(widths[i]))).TrimEnd());
        Info(string.Join("  ", widths.Select(w => new string('-', w))));
        foreach (var row in rows)
            Info(string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd());
    }
}
