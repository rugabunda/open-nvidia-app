using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace OpenNvidia.Core.Settings;

/// <summary>Raised when the filter-preset store cannot be written safely.</summary>
public sealed class FilterStoreWriteException(string message) : Exception(message);

/// <summary>Outcome of a successful append to the overlay's filter-preset store.</summary>
public sealed record FilterStoreWriteResult(
    string LogPath,
    string BackupDirectory,
    ulong Sequence,
    ulong ValueVersion,
    long BytesBefore,
    long BytesAfter,
    string Json);

/// <summary>
/// Directory-scoped read and guarded append helpers for the NVIDIA Overlay's
/// filter-preset store (the Chromium IndexedDB LevelDB directory).
/// </summary>
/// <remarks>
/// <para>
/// Reading builds on the existing <see cref="LevelDbLog"/> reader. It differs
/// from <see cref="FilterStore"/> in two deliberate ways: it reads any store
/// directory (so tests and backups never touch the live path), and it handles
/// both V8 string tags — <c>0x22</c> (Latin-1) and <c>0x63</c> (UTF-16LE, which
/// V8 uses when the document contains characters above U+00FF, e.g. Cyrillic
/// or CJK overlay labels; see <c>references/NvFilterStudio/docs/FORMAT.md</c>
/// lines 173–198 and NvFilterStudio's <c>StoreValueCodec.cs</c>, MIT,
/// https://github.com/6uhrmittag/NvFilterStudio, licence at
/// <c>references/NvFilterStudio/LICENSE</c>). <see cref="FilterStore.DecodeCloneValue"/>
/// only handles the one-byte tag.
/// </para>
/// <para>
/// Writing appends one LevelDB write batch to the highest-numbered
/// <c>*.log</c> (never a hard-coded filename), reusing the exact IndexedDB key
/// bytes of the existing preset record, bumping the IndexedDB value version,
/// and choosing a sequence number above both the log high-water mark and the
/// MANIFEST's <c>kLastSequence</c> so compacted tables cannot shadow the write.
/// The key layout was observed as <c>00 03 0A 01 01 10</c> + UTF-16BE
/// <c>FilterPresets_v1</c> for object data (index id 1) and index id 2 for
/// Chromium's separate <c>ExistsEntry</c> record; only index id 1 is treated as
/// the document key. Reading and writing around a live Chromium database is
/// unsafe: Chromium keeps its own memtable and discards outside appends on its
/// next flush. <see cref="WriteOverlayClosed"/> therefore refuses unless the
/// active log opens exclusively, and it takes an explicit backup verified by
/// SHA-256 before appending.
/// </para>
/// <para>
/// <b>Not implemented here:</b> parsing compacted <c>.ldb</c> tables. When no
/// readable preset record exists in the logs (e.g. after compaction moved it
/// into a table), reading returns null and writing refuses rather than guessing
/// key bytes or a sequence. Opening the overlay once rewrites the record into
/// a fresh log.
/// </para>
/// </remarks>
public static class FilterStoreIo
{
    private const string CloneJsonMarker = "{\"filterPresets\":";
    private const byte OneByteStringTag = 0x22;
    private const byte TwoByteStringTag = 0x63;

    /// <summary>Header between the value-version varint and the V8 string tag.</summary>
    private static readonly byte[] ClonePreamble =
    [
        0xFF, 0x15, 0xFE,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0x0F,
    ];

    // IndexedDB stores the key name as UTF-16BE (the existing FilterStore's
    // UTF-16LE search happens to match it shifted by one byte).
    private static readonly byte[] PresetNamePrefix = Encoding.BigEndianUnicode.GetBytes("FilterPresets");

    private sealed record PresetRecord(byte[] Key, ulong ValueVersion, string Json);

    /// <summary>
    /// The highest-numbered <c>*.log</c> in <paramref name="storeDirectory"/>,
    /// or null when the directory or any numbered log is missing.
    /// </summary>
    public static string? FindActiveLog(string storeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storeDirectory);
        if (!Directory.Exists(storeDirectory))
            return null;

        string? best = null;
        long bestNumber = -1;
        foreach (string path in Directory.EnumerateFiles(storeDirectory, "*.log"))
        {
            if (long.TryParse(Path.GetFileNameWithoutExtension(path), NumberStyles.None, CultureInfo.InvariantCulture, out long number) &&
                number > bestNumber)
            {
                bestNumber = number;
                best = path;
            }
        }

        return best;
    }

    /// <summary>
    /// Whether the active log can be opened exclusively right now. False when
    /// the store is missing or any process (normally the running NVIDIA
    /// Overlay) holds the log open; true is necessary but not sufficient —
    /// the overlay must stay closed for the whole write.
    /// </summary>
    public static bool IsLogUnlocked(string storeDirectory)
    {
        string? log = FindActiveLog(storeDirectory);
        if (log is null)
            return false;

        try
        {
            using var stream = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the newest <c>FilterPresets_v1</c> document from the logs of
    /// <paramref name="storeDirectory"/>, or null when the directory or record
    /// does not exist. Logs are replayed in number order and the last put of
    /// the object-data key wins; a delete clears it.
    /// </summary>
    /// <exception cref="InvalidDataException">The stored record is not a valid preset document.</exception>
    public static JsonObject? ReadPresets(string storeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storeDirectory);
        if (!Directory.Exists(storeDirectory))
            return null;

        if (!TryReadLatestRecord(storeDirectory, out PresetRecord? record) || record is null)
            return null;

        return ClassicFilterPresets.Parse(record.Json);
    }

    /// <summary>
    /// Replaces the stored preset document by appending one write batch to the
    /// active log. <b>The NVIDIA Overlay must be closed</b> (switched off in
    /// the NVIDIA App, with no <c>NVIDIA Overlay.exe</c> process running) —
    /// the method name states the precondition because the overlay keeps an
    /// in-memory copy and silently discards outside appends. The active log
    /// must open with <see cref="FileShare.None"/>; otherwise the call throws
    /// without touching anything.
    /// </summary>
    /// <param name="storeDirectory">Store directory to append to (never the live store from tests).</param>
    /// <param name="document">Complete new preset document.</param>
    /// <param name="backupRoot">Directory under which a verified backup folder is created.</param>
    /// <returns>What was written and where the backup went.</returns>
    /// <exception cref="FilterStoreWriteException">
    /// Store missing, log locked (overlay/App running), no locatable preset
    /// record in the logs, compacted tables without a readable MANIFEST
    /// sequence, backup verification failure, or read-back mismatch.
    /// </exception>
    public static FilterStoreWriteResult WriteOverlayClosed(string storeDirectory, JsonObject document, string backupRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storeDirectory);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupRoot);

        // Also validates the document shape before anything is touched.
        string json = ClassicFilterPresets.Serialize(document);

        if (!Directory.Exists(storeDirectory))
            throw new FilterStoreWriteException($"Store directory not found: {storeDirectory}");

        string activeLog = FindActiveLog(storeDirectory)
            ?? throw new FilterStoreWriteException($"No numbered .log file in {storeDirectory}");

        // Hold the lock from the overlay-closed probe through backup, append and
        // read-back so the Overlay cannot reopen the log mid-write.
        using FileStream logLock = OpenExclusiveLog(activeLog);

        if (!TryReadLatestRecord(storeDirectory, out PresetRecord? current) || current is null)
        {
            throw new FilterStoreWriteException(
                "No FilterPresets record with reusable key bytes was found in the store's .log files. " +
                "If the record was compacted into an .ldb table, open the NVIDIA Overlay once so it " +
                "rewrites the log, then retry.");
        }

        ulong highestUsed = HighestUsedLogSequence(storeDirectory);
        ulong? manifestSequence = ReadManifestLastSequence(storeDirectory);
        bool hasTables = Directory.EnumerateFiles(storeDirectory, "*.ldb").Any();
        if (hasTables && manifestSequence is null)
        {
            throw new FilterStoreWriteException(
                "Compacted .ldb tables are present but CURRENT/MANIFEST carries no readable last sequence; " +
                "refusing to append a sequence that a table entry could shadow.");
        }

        if (manifestSequence is ulong manifest && manifest > highestUsed)
            highestUsed = manifest;

        // Next batch starts one past the highest sequence already used, whether
        // logged or recorded as kLastSequence in the MANIFEST.
        ulong nextSequence = highestUsed + 1;
        ulong newVersion = current.ValueVersion + 1;
        byte[] key = current.Key;
        byte[] value = EncodeValue(json, newVersion);
        byte[] batch = LevelDbLog.BuildWriteBatch(nextSequence, [(key, (byte[]?)value)]);

        string backupDirectory = CreateVerifiedBackup(storeDirectory, backupRoot);

        long bytesBefore = logLock.Length;
        LevelDbLog.AppendBatch(logLock, batch);
        long bytesAfter = logLock.Length;

        if (!TryReadLatestRecord(storeDirectory, out PresetRecord? check) ||
            check is null ||
            !string.Equals(check.Json, json, StringComparison.Ordinal) ||
            check.ValueVersion != newVersion ||
            !check.Key.AsSpan().SequenceEqual(key))
        {
            bool rolledBack = TryRollback(logLock, bytesBefore);
            throw new FilterStoreWriteException(
                $"Read-back verification failed after appending to {activeLog}. " +
                (rolledBack
                    ? $"The partial append was rolled back to {bytesBefore} bytes. "
                    : "Rollback of the partial append ALSO failed. ") +
                $"The pre-write backup is at {backupDirectory}.");
        }

        return new FilterStoreWriteResult(activeLog, backupDirectory, nextSequence, newVersion, bytesBefore, bytesAfter, json);
    }

    private static FileStream OpenExclusiveLog(string activeLog)
    {
        try
        {
            // FileShare.Read allows our own read-back verification while denying
            // write access to the Overlay/other writers for the whole operation.
            return new FileStream(activeLog, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new FilterStoreWriteException(
                "The filter store log cannot be opened exclusively for writing; the NVIDIA Overlay or NVIDIA App is " +
                "probably still holding it. WriteOverlayClosed requires the In-Game Overlay to be closed " +
                $"(and must stay closed until the call returns). Log: {activeLog}. Detail: {ex.Message}");
        }
    }

    private static bool TryRollback(FileStream log, long bytesBefore)
    {
        try
        {
            log.SetLength(bytesBefore);
            log.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string CreateVerifiedBackup(string storeDirectory, string backupRoot)
    {
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string destination = Path.Combine(backupRoot, $"{stamp}-{Guid.NewGuid().ToString("N")[..8]}");
        Directory.CreateDirectory(destination);

        foreach (string file in Directory.EnumerateFiles(storeDirectory))
        {
            string name = Path.GetFileName(file);
            if (string.Equals(name, "LOCK", StringComparison.OrdinalIgnoreCase))
                continue;

            byte[] bytes = ReadShared(file);
            string target = Path.Combine(destination, name);
            File.WriteAllBytes(target, bytes);

            string sourceHash = Convert.ToHexString(SHA256.HashData(bytes));
            string copyHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(target)));
            if (!string.Equals(sourceHash, copyHash, StringComparison.Ordinal))
            {
                throw new FilterStoreWriteException(
                    $"Backup copy of {name} failed SHA-256 verification; refusing to write.");
            }
        }

        if (!TryReadLatestRecord(destination, out _))
        {
            throw new FilterStoreWriteException(
                $"Backup at {destination} does not decode to a filter-preset document; refusing to write.");
        }

        return destination;
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes, 0, bytes.Length);
        return bytes;
    }

    private static bool TryReadLatestRecord(string storeDirectory, out PresetRecord? record)
    {
        record = null;
        foreach (string log in EnumerateLogs(storeDirectory))
        {
            foreach (byte[] batch in LevelDbLog.ReadBatches(log))
            {
                foreach ((byte[] key, byte[]? value) in LevelDbLog.ParseWriteBatch(batch))
                {
                    if (!IsPresetDataKey(key))
                        continue;

                    if (value is null)
                    {
                        record = null;
                        continue;
                    }

                    if (TryDecodeValue(value, out string json, out ulong version, out _))
                        record = new PresetRecord(key, version, json);
                }
            }
        }

        return record is not null;
    }

    private static IEnumerable<string> EnumerateLogs(string storeDirectory)
    {
        if (!Directory.Exists(storeDirectory))
            yield break;

        var logs = new List<(long Number, string Path)>();
        foreach (string path in Directory.EnumerateFiles(storeDirectory, "*.log"))
        {
            if (long.TryParse(
                    Path.GetFileNameWithoutExtension(path),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out long number))
            {
                logs.Add((number, path));
            }
        }

        logs.Sort((left, right) => left.Number.CompareTo(right.Number));
        foreach ((long _, string path) in logs)
            yield return path;
    }

    private static ulong HighestUsedLogSequence(string storeDirectory)
    {
        ulong highest = 0;
        foreach (string log in EnumerateLogs(storeDirectory))
        {
            foreach (byte[] batch in LevelDbLog.ReadBatches(log))
            {
                if (batch.Length < 12)
                    continue;

                // A batch consumes one sequence number per entry: a batch with
                // start S and count C uses S .. S + C - 1.
                ulong start = BinaryPrimitives.ReadUInt64LittleEndian(batch);
                uint count = BinaryPrimitives.ReadUInt32LittleEndian(batch.AsSpan(8));
                if (count == 0)
                    continue;

                ulong lastUsed = start + count - 1;
                if (lastUsed > highest)
                    highest = lastUsed;
            }
        }

        return highest;
    }

    private static ulong? ReadManifestLastSequence(string storeDirectory)
    {
        string currentPath = Path.Combine(storeDirectory, "CURRENT");
        if (!File.Exists(currentPath))
            return null;

        string manifestName;
        try
        {
            manifestName = File.ReadAllText(currentPath).Trim();
        }
        catch (IOException)
        {
            return null;
        }

        if (manifestName.Length == 0 || manifestName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;

        string manifestPath = Path.Combine(storeDirectory, manifestName);
        if (!File.Exists(manifestPath))
            return null;

        ulong? best = null;
        foreach (byte[] edit in LevelDbLog.ReadBatches(manifestPath))
        {
            if (!TryReadLastSequenceFromVersionEdit(edit, out ulong sequence))
                continue;
            best = best is null ? sequence : Math.Max(best.Value, sequence);
        }

        return best;
    }

    /// <summary>
    /// Walks one MANIFEST VersionEdit record, skipping every field by its
    /// tag-specific shape, and returns the last <c>kLastSequence</c> (tag 4)
    /// it carries. Tag shapes follow LevelDB's <c>VersionEdit</c> encoding as
    /// documented in FORMAT.md lines 212–216 and NvFilterStudio's
    /// <c>ManifestReader.cs</c>.
    /// </summary>
    private static bool TryReadLastSequenceFromVersionEdit(ReadOnlySpan<byte> edit, out ulong lastSequence)
    {
        lastSequence = 0;
        bool found = false;
        int pos = 0;

        while (pos < edit.Length)
        {
            if (!TryReadVarint(edit, ref pos, out ulong tag))
                return found;

            switch (tag)
            {
                case 1: // comparator: length-prefixed string
                    if (!SkipLengthPrefixed(edit, ref pos))
                        return found;
                    break;

                case 2: // log number
                case 3: // prev log number / next file number (varint in either numbering)
                case 9:
                    if (!SkipVarint(edit, ref pos))
                        return found;
                    break;

                case 4: // last sequence
                    if (!TryReadVarint(edit, ref pos, out ulong sequence))
                        return found;
                    lastSequence = sequence;
                    found = true;
                    break;

                case 5: // compact pointer: level + length-prefixed key
                    if (!SkipVarint(edit, ref pos) || !SkipLengthPrefixed(edit, ref pos))
                        return found;
                    break;

                case 6: // deleted file: level + file number
                    if (!SkipVarint(edit, ref pos) || !SkipVarint(edit, ref pos))
                        return found;
                    break;

                case 7: // new file: level, number, size, smallest key, largest key
                    if (!SkipVarint(edit, ref pos) ||
                        !SkipVarint(edit, ref pos) ||
                        !SkipVarint(edit, ref pos) ||
                        !SkipLengthPrefixed(edit, ref pos) ||
                        !SkipLengthPrefixed(edit, ref pos))
                    {
                        return found;
                    }

                    break;

                default:
                    // Unknown tag: payload shape unknown, stop walking safely.
                    return found;
            }
        }

        return found;
    }

    private static bool SkipVarint(ReadOnlySpan<byte> data, ref int pos) =>
        TryReadVarint(data, ref pos, out _);

    private static bool SkipLengthPrefixed(ReadOnlySpan<byte> data, ref int pos)
    {
        if (!TryReadVarint(data, ref pos, out ulong length) || length > (ulong)(data.Length - pos))
            return false;
        pos += (int)length;
        return true;
    }

    // ------------------------------------------------------------------
    // IndexedDB key and value encoding
    // ------------------------------------------------------------------

    private static bool IsPresetDataKey(ReadOnlySpan<byte> key) =>
        key.IndexOf(PresetNamePrefix) >= 0 && ReadIndexId(key) == 1;

    /// <summary>
    /// Reads the IndexedDB object-store-data index id from a key's KeyPrefix.
    /// The first byte packs the widths (minus one) of database, object store
    /// and index ids: bits 7-5 database, bits 4-2 object store, bits 1-0 index.
    /// </summary>
    private static int? ReadIndexId(ReadOnlySpan<byte> key)
    {
        if (key.Length < 1)
            return null;

        int databaseBytes = ((key[0] >> 5) & 0x07) + 1;
        int storeBytes = ((key[0] >> 2) & 0x07) + 1;
        int indexBytes = (key[0] & 0x03) + 1;
        int offset = 1 + databaseBytes + storeBytes;
        if (offset + indexBytes > key.Length)
            return null;

        int indexId = 0;
        for (int i = indexBytes - 1; i >= 0; i--)
            indexId = (indexId << 8) | key[offset + i];
        return indexId;
    }

    private static bool TryDecodeValue(ReadOnlySpan<byte> value, out string json, out ulong version, out byte stringTag)
    {
        json = string.Empty;
        version = 0;
        stringTag = 0;

        int pos = 0;
        if (!TryReadVarint(value, ref pos, out version))
            return false;
        if (pos + ClonePreamble.Length + 1 > value.Length)
            return false;
        if (!value.Slice(pos, ClonePreamble.Length).SequenceEqual(ClonePreamble))
            return false;

        pos += ClonePreamble.Length;
        stringTag = value[pos++];
        if (stringTag is not (OneByteStringTag or TwoByteStringTag))
            return false;

        if (!TryReadVarint(value, ref pos, out ulong byteLength) || byteLength > (ulong)(value.Length - pos))
            return false;

        ReadOnlySpan<byte> payload = value.Slice(pos, (int)byteLength);
        string text = stringTag == OneByteStringTag
            ? Encoding.Latin1.GetString(payload)
            : Encoding.Unicode.GetString(payload);

        if (!text.StartsWith(CloneJsonMarker, StringComparison.Ordinal))
            return false;

        json = text;
        return true;
    }

    private static byte[] EncodeValue(string json, ulong version)
    {
        bool twoByte = false;
        foreach (char c in json)
        {
            if (c > 0xFF)
            {
                twoByte = true;
                break;
            }
        }

        byte[] payload = twoByte ? Encoding.Unicode.GetBytes(json) : Encoding.Latin1.GetBytes(json);
        using var stream = new MemoryStream(payload.Length + 32);

        WriteVarint(stream, version);
        stream.Write(ClonePreamble);
        stream.WriteByte(twoByte ? TwoByteStringTag : OneByteStringTag);
        WriteVarint(stream, (ulong)payload.Length);
        stream.Write(payload, 0, payload.Length);
        return stream.ToArray();
    }

    private static bool TryReadVarint(ReadOnlySpan<byte> data, ref int pos, out ulong result)
    {
        result = 0;
        int shift = 0;
        while (pos < data.Length && shift < 64)
        {
            byte b = data[pos++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return true;
            shift += 7;
        }

        return false;
    }

    private static void WriteVarint(Stream stream, ulong value)
    {
        while (value >= 0x80)
        {
            stream.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }

        stream.WriteByte((byte)value);
    }
}
