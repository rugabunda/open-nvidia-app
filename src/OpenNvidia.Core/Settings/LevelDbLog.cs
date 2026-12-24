using System.IO;

namespace OpenNvidia.Core.Settings;

/// <summary>
/// Minimal LevelDB write-ahead-log codec: 32 KiB blocks of records with
/// masked CRC32C checksums, reassembled into WriteBatch payloads. Supports
/// legacy record types (1–4) on read and write, plus recyclable types (5–8)
/// on read. Used to read the NVIDIA Overlay's filter store and, later, to
/// append preset updates with the overlay closed.
/// </summary>
public static class LevelDbLog
{
    private const int BlockSize = 32768;
    private const uint MaskDelta = 0xA282EAD8;

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>All reassembled WriteBatch payloads from one .log file, in order.</summary>
    public static IReadOnlyList<byte[]> ReadBatches(string path)
    {
        byte[] data;
        using (var stream = new FileStream(
                   path,
                   FileMode.Open,
                   FileAccess.Read,
                   FileShare.ReadWrite | FileShare.Delete))
        {
            data = new byte[stream.Length];
            stream.ReadExactly(data, 0, data.Length);
        }
        var batches = new List<byte[]>();
        var fragment = new List<byte>();
        var pos = 0;

        while (pos + 7 <= data.Length)
        {
            var blockRemaining = BlockSize - (pos % BlockSize);
            if (blockRemaining < 7)
            {
                pos += blockRemaining;
                continue;
            }

            var masked = BitConverter.ToUInt32(data, pos);
            var length = BitConverter.ToUInt16(data, pos + 4);
            var type = data[pos + 6];

            if (length == 0 && type == 0 && masked == 0)
            {
                pos += blockRemaining;
                continue;
            }

            var recyclable = type >= 5;
            var headerSize = recyclable ? 11 : 7;
            var logicalType = recyclable ? type - 4 : type;
            if (pos + headerSize + length > data.Length)
                break;

            var payloadStart = pos + headerSize;
            var payload = data.AsSpan(payloadStart, length);

            var crcInput = new byte[1 + (recyclable ? 4 : 0) + length];
            crcInput[0] = type;
            if (recyclable)
                Array.Copy(data, pos + 7, crcInput, 1, 4);
            payload.CopyTo(crcInput.AsSpan(recyclable ? 5 : 1));

            if (Crc32C(crcInput) == Unmask(masked))
            {
                switch (logicalType)
                {
                    case 1:
                        batches.Add(payload.ToArray());
                        fragment.Clear();
                        break;
                    case 2:
                        fragment.Clear();
                        fragment.AddRange(payload.ToArray());
                        break;
                    case 3:
                        fragment.AddRange(payload.ToArray());
                        break;
                    case 4:
                        fragment.AddRange(payload.ToArray());
                        batches.Add(fragment.ToArray());
                        fragment.Clear();
                        break;
                }
            }

            pos += headerSize + length;
        }

        return batches;
    }

    /// <summary>Decodes one WriteBatch payload into its put/delete operations.</summary>
    public static IReadOnlyList<(byte[] Key, byte[]? Value)> ParseWriteBatch(byte[] batch)
    {
        var ops = new List<(byte[], byte[]?)>();
        if (batch.Length < 12)
            return ops;

        var count = BitConverter.ToUInt32(batch, 8);
        var pos = 12;

        for (var i = 0; i < count && pos < batch.Length; i++)
        {
            var kind = batch[pos++];
            var keyLength = ReadVarint(batch, ref pos);
            if (keyLength < 0 || pos + keyLength > batch.Length)
                break;

            var key = batch.AsSpan(pos, (int)keyLength).ToArray();
            pos += (int)keyLength;

            if (kind == 1)
            {
                var valueLength = ReadVarint(batch, ref pos);
                if (valueLength < 0 || pos + valueLength > batch.Length)
                    break;

                ops.Add((key, batch.AsSpan(pos, (int)valueLength).ToArray()));
                pos += (int)valueLength;
            }
            else
            {
                ops.Add((key, null));
            }
        }

        return ops;
    }

    /// <summary>Highest sequence number found in the log(s), or 0 when empty.</summary>
    public static ulong MaxSequence(string logPath)
    {
        ulong max = 0;
        foreach (var batch in ReadBatches(logPath))
        {
            if (batch.Length >= 8)
                max = Math.Max(max, BitConverter.ToUInt64(batch, 0));
        }

        return max;
    }

    /// <summary>Serializes a WriteBatch payload (sequence + count + operations).</summary>
    public static byte[] BuildWriteBatch(
        ulong sequence,
        IReadOnlyList<(byte[] Key, byte[]? Value)> ops)
    {
        using var stream = new MemoryStream();
        Span<byte> header = stackalloc byte[12];
        BitConverter.TryWriteBytes(header, sequence);
        BitConverter.TryWriteBytes(header[8..], (uint)ops.Count);
        stream.Write(header);

        foreach (var (key, value) in ops)
        {
            stream.WriteByte(value is null ? (byte)0 : (byte)1);
            WriteVarint(stream, (ulong)key.Length);
            stream.Write(key, 0, key.Length);
            if (value is not null)
            {
                WriteVarint(stream, (ulong)value.Length);
                stream.Write(value, 0, value.Length);
            }
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Appends one batch to a .log file, fragmenting across 32 KiB blocks with
    /// legacy record types. The file handle is opened append-only.
    /// </summary>
    public static void AppendBatch(string logPath, byte[] batchPayload)
    {
        using var stream = new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.Read);
        AppendBatch(stream, batchPayload);
    }

    /// <summary>
    /// Appends to an existing stream (keeping the caller's exclusive lock held),
    /// then flushes to disk.
    /// </summary>
    public static void AppendBatch(FileStream stream, byte[] batchPayload)
    {
        stream.Position = stream.Length;
        var offset = stream.Length;
        var blockRemaining = BlockSize - (int)(offset % BlockSize);
        if (blockRemaining < 7)
        {
            Span<byte> pad = stackalloc byte[BlockSize];
            stream.Write(pad[..blockRemaining]);
            offset += blockRemaining;
            blockRemaining = BlockSize;
        }

        var pos = 0;
        var first = true;
        Span<byte> header = stackalloc byte[7];
        while (pos < batchPayload.Length)
        {
            var avail = blockRemaining - 7;
            var chunk = Math.Min(avail, batchPayload.Length - pos);
            var isLast = pos + chunk >= batchPayload.Length;
            var type = (byte)(first ? (isLast ? 1 : 2) : (isLast ? 4 : 3));

            var crcInput = new byte[1 + chunk];
            crcInput[0] = type;
            Array.Copy(batchPayload, pos, crcInput, 1, chunk);

            BitConverter.TryWriteBytes(header, Mask(Crc32C(crcInput)));
            BitConverter.TryWriteBytes(header[4..], (ushort)chunk);
            header[6] = type;

            stream.Write(header);
            stream.Write(batchPayload, pos, chunk);

            pos += chunk;
            first = false;
            blockRemaining = BlockSize;
        }

        stream.Flush(flushToDisk: true);
    }

    internal static uint Crc32C(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    private static uint Mask(uint crc)
        => (((crc >> 15) | (crc << 17)) + MaskDelta);

    private static uint Unmask(uint masked)
    {
        var tmp = masked - MaskDelta;
        return (tmp >> 17) | (tmp << 15);
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            var crc = (uint)i;
            for (var j = 0; j < 8; j++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0x82F63B78u : crc >> 1;
            table[i] = crc;
        }

        return table;
    }

    private static long ReadVarint(byte[] buffer, ref int pos)
    {
        long result = 0;
        var shift = 0;
        while (pos < buffer.Length)
        {
            var b = buffer[pos++];
            result |= (long)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return result;
            shift += 7;
            if (shift > 63)
                return -1;
        }

        return -1;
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
