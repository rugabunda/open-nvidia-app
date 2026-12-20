using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenNvidia.Core.Settings;

/// <summary>
/// Read access to the NVIDIA Overlay's filter-preset store: a Chromium
/// IndexedDB LevelDB whose <c>FilterPresets_v1</c> value is a structured-clone
/// wrapped JSON document keyed by executable path. This implements just the
/// LevelDB write-ahead-log reader (records, CRC32C validation, WriteBatch
/// replay) — writes are a later step and must happen with the overlay closed.
/// </summary>
public static class FilterStore
{
    public const string PresetKey = "FilterPresets_v1";

    // IndexedDB LevelDB keys are binary: a short prefix, then the object-store
    // key name as UTF-16LE (Chromium drops the final code unit's high byte, so
    // match on the distinctive prefix rather than the full name).
    private static readonly byte[] PresetKeyBytes = Encoding.Unicode.GetBytes("FilterPresets");

    public static string StoreDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NVIDIA Corporation",
        "NVIDIA Overlay",
        "CefCache",
        "Default",
        "IndexedDB",
        "https_nvfile_0.indexeddb.leveldb");

    /// <summary>True when compacted .ldb tables exist (log-only reads may then be stale).</summary>
    public static bool HasTables => Directory.Exists(StoreDirectory)
        && Directory.EnumerateFiles(StoreDirectory, "*.ldb").Any();

    /// <summary>
    /// The latest <c>FilterPresets_v1</c> JSON document, or null when the store
    /// or key does not exist yet. Log files are replayed in number order.
    /// </summary>
    public static JsonObject? ReadPresets()
    {
        if (!Directory.Exists(StoreDirectory))
            return null;

        string? latestJson = null;
        foreach (var log in Directory.EnumerateFiles(StoreDirectory, "*.log")
                     .OrderBy(path => LogNumber(path)))
        {
            foreach (var batch in LevelDbLog.ReadBatches(log))
            {
                foreach (var (key, value) in LevelDbLog.ParseWriteBatch(batch))
                {
                    if (key.AsSpan().IndexOf(PresetKeyBytes) < 0)
                        continue;

                    latestJson = value is null ? null : DecodeCloneValue(value) ?? latestJson;
                }
            }
        }

        if (latestJson is null)
            return null;

        return JsonNode.Parse(latestJson) as JsonObject;
    }

    /// <summary>Executable paths that have filter presets stored.</summary>
    public static IReadOnlyList<string> ListPresetExes()
    {
        var presets = ReadPresets()?["filterPresets"] as JsonObject;
        return presets?.Select(pair => pair.Key).ToList() ?? new List<string>();
    }

    /// <summary>
    /// Decodes the V8 structured-clone one-byte-string payload
    /// (… FF 0F 22 &lt;varint length&gt; &lt;latin-1 JSON&gt;) per
    /// references/NvFilterStudio/docs/FORMAT.md.
    /// </summary>
    public static string? DecodeCloneValue(ReadOnlySpan<byte> value)
    {
        var marker = value.IndexOf(new byte[] { 0xFF, 0x0F, 0x22 });
        if (marker < 0)
            return null;

        var pos = marker + 3;
        long length = 0;
        var shift = 0;
        while (pos < value.Length)
        {
            var b = value[pos++];
            length |= (long)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                break;
            shift += 7;
        }

        if (length <= 0 || pos + length > value.Length)
            return null;

        return Encoding.Latin1.GetString(value.Slice(pos, (int)length));
    }

    private static long LogNumber(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return long.TryParse(name, out var number) ? number : 0;
    }
}
