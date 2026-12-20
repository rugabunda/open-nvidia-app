using System.Buffers.Binary;
using System.Text;

namespace OpenNvidia.Core.NvCamera;

/// <summary>
/// Wire model and proto2 encoder/decoder for NVIDIA MessageBus's <c>BusMessage</c>
/// envelope. Recovered descriptor: <c>BusMessage.proto</c>, package none, syntax
/// proto2 (implicit) — see
/// <c>references/nvidia-reverse/docs/protocols/dd57a82e03ce729ed9f0914c9f48c9c8b702ba7e5c10633926d3578eacb54978.md</c>
/// (NvMessageBus.dll / NvMessageBusBroadcast.dll) and the older variant
/// <c>…7413479803bac8621d89a80e0912c99d521a52c1ad054d9f46d681b2765bf90f.md</c>
/// (NvCamera.dll / MessageBus.dll) which shares fields 1–22 and 200.
/// </summary>
/// <remarks>
/// <para>
/// This type implements the protobuf wire format directly (varint / length-delimited
/// fields) so the Core assembly stays dependency-free. It covers the fields needed
/// to send and inspect filter IPC traffic; the legacy encryption fields (22 / 200)
/// are not modelled because the installed NvMessageBus client's
/// <c>PostEncryptedMessage</c> forwards to <c>PostMessage</c> and no code path was
/// found that populates them.
/// </para>
/// <para>
/// Field presence follows proto2: <c>uniqueid</c> (1), <c>source_system</c> (2) and
/// <c>source_module</c> (3) are required and must be non-empty to encode; every
/// other field is optional and omitted when <c>null</c>.
/// </para>
/// </remarks>
public sealed class BusMessage
{
    public const int FieldUniqueId = 1;
    public const int FieldSourceSystem = 2;
    public const int FieldSourceModule = 3;
    public const int FieldDomain = 4;
    public const int FieldJoined = 5;
    public const int FieldTargetSystem = 6;
    public const int FieldTargetModule = 7;
    public const int FieldSourceSession = 8;
    public const int FieldSourceUsername = 9;
    public const int FieldReferenceUniqueId = 10;
    public const int FieldSourcePid = 11;
    public const int FieldTargetSession = 13;
    public const int FieldTargetUsername = 14;
    public const int FieldBusPeer = 15;
    public const int FieldGeneric = 20;
    public const int FieldStatus = 21;
    public const int FieldProtocolVersion = 300;
    public const int FieldSourceIsElevated = 301;

    /// <summary>Field 1 — required per-request unique id (GUID string).</summary>
    public string UniqueId { get; set; } = "";

    /// <summary>Field 2 — required sender system, e.g. <c>Ansel</c>.</summary>
    public string SourceSystem { get; set; } = "";

    /// <summary>Field 3 — required sender module, e.g. <c>NvCameraControl</c>.</summary>
    public string SourceModule { get; set; } = "";

    /// <summary>Field 4.</summary>
    public string? Domain { get; set; }

    /// <summary>Field 5 — true for join messages; false for leave messages.</summary>
    public bool? Joined { get; set; }

    /// <summary>Field 6 — destination system; both target fields empty means broadcast.</summary>
    public string? TargetSystem { get; set; }

    /// <summary>Field 7 — destination module.</summary>
    public string? TargetModule { get; set; }

    /// <summary>Field 8.</summary>
    public string? SourceSession { get; set; }

    /// <summary>Field 9.</summary>
    public string? SourceUsername { get; set; }

    /// <summary>Field 10 — unique id of the message this one answers, if any.</summary>
    public string? ReferenceUniqueId { get; set; }

    /// <summary>Field 11.</summary>
    public uint? SourcePid { get; set; }

    /// <summary>Field 13.</summary>
    public string? TargetSession { get; set; }

    /// <summary>Field 14.</summary>
    public string? TargetUsername { get; set; }

    /// <summary>Field 15 — repeated peer entries (bus directory / broadcast notifications).</summary>
    public List<BusPeer> Peers { get; } = new();

    /// <summary>Field 20 — application payload: a type tag plus opaque bytes.</summary>
    public BusGeneric? Generic { get; set; }

    /// <summary>Field 21 — status submessage (broadcaster notifications use code 2/3).</summary>
    public BusStatus? Status { get; set; }

    /// <summary>Field 300 (new descriptor only).</summary>
    public uint? ProtocolVersion { get; set; }

    /// <summary>Field 301 (new descriptor only).</summary>
    public bool? SourceIsElevated { get; set; }

    /// <summary>
    /// Serializes this message to protobuf wire bytes. Throws
    /// <see cref="InvalidOperationException"/> when a required field
    /// (<see cref="UniqueId"/>, <see cref="SourceSystem"/>, <see cref="SourceModule"/>)
    /// is missing or empty, matching <c>SerializeToString</c> failing on missing
    /// required fields.
    /// </summary>
    public byte[] Encode()
    {
        if (string.IsNullOrEmpty(UniqueId))
            throw new InvalidOperationException("BusMessage requires a non-empty uniqueid.");
        if (string.IsNullOrEmpty(SourceSystem))
            throw new InvalidOperationException("BusMessage requires a non-empty source_system.");
        if (string.IsNullOrEmpty(SourceModule))
            throw new InvalidOperationException("BusMessage requires a non-empty source_module.");

        var w = new ProtoWriter();
        w.WriteString(FieldUniqueId, UniqueId);
        w.WriteString(FieldSourceSystem, SourceSystem);
        w.WriteString(FieldSourceModule, SourceModule);
        if (Domain is not null)
            w.WriteString(FieldDomain, Domain);
        if (Joined is not null)
            w.WriteBool(FieldJoined, Joined.Value);
        if (TargetSystem is not null)
            w.WriteString(FieldTargetSystem, TargetSystem);
        if (TargetModule is not null)
            w.WriteString(FieldTargetModule, TargetModule);
        if (SourceSession is not null)
            w.WriteString(FieldSourceSession, SourceSession);
        if (SourceUsername is not null)
            w.WriteString(FieldSourceUsername, SourceUsername);
        if (ReferenceUniqueId is not null)
            w.WriteString(FieldReferenceUniqueId, ReferenceUniqueId);
        if (SourcePid is not null)
            w.WriteUInt32(FieldSourcePid, SourcePid.Value);
        if (TargetSession is not null)
            w.WriteString(FieldTargetSession, TargetSession);
        if (TargetUsername is not null)
            w.WriteString(FieldTargetUsername, TargetUsername);
        foreach (var peer in Peers)
            w.WriteMessage(FieldBusPeer, peer.Encode());
        if (Generic is not null)
            w.WriteMessage(FieldGeneric, Generic.Encode());
        if (Status is not null)
            w.WriteMessage(FieldStatus, Status.Encode());
        if (ProtocolVersion is not null)
            w.WriteUInt32(FieldProtocolVersion, ProtocolVersion.Value);
        if (SourceIsElevated is not null)
            w.WriteBool(FieldSourceIsElevated, SourceIsElevated.Value);
        return w.ToArray();
    }

    /// <summary>
    /// Parses protobuf wire bytes into a <see cref="BusMessage"/>. Unknown fields are
    /// skipped (wire types 0, 1, 2 and 5). Malformed or truncated input throws
    /// <see cref="InvalidDataException"/>.
    /// </summary>
    public static BusMessage Decode(ReadOnlySpan<byte> bytes)
    {
        var m = new BusMessage();
        var r = new ProtoReader(bytes);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            switch (field)
            {
                case FieldUniqueId:
                    m.UniqueId = ReadString(ref r, wire, field);
                    break;
                case FieldSourceSystem:
                    m.SourceSystem = ReadString(ref r, wire, field);
                    break;
                case FieldSourceModule:
                    m.SourceModule = ReadString(ref r, wire, field);
                    break;
                case FieldDomain:
                    m.Domain = ReadString(ref r, wire, field);
                    break;
                case FieldJoined:
                    RequireWire(wire, 0, field);
                    m.Joined = r.ReadVarint() != 0;
                    break;
                case FieldTargetSystem:
                    m.TargetSystem = ReadString(ref r, wire, field);
                    break;
                case FieldTargetModule:
                    m.TargetModule = ReadString(ref r, wire, field);
                    break;
                case FieldSourceSession:
                    m.SourceSession = ReadString(ref r, wire, field);
                    break;
                case FieldSourceUsername:
                    m.SourceUsername = ReadString(ref r, wire, field);
                    break;
                case FieldReferenceUniqueId:
                    m.ReferenceUniqueId = ReadString(ref r, wire, field);
                    break;
                case FieldSourcePid:
                    RequireWire(wire, 0, field);
                    m.SourcePid = (uint)r.ReadVarint();
                    break;
                case FieldTargetSession:
                    m.TargetSession = ReadString(ref r, wire, field);
                    break;
                case FieldTargetUsername:
                    m.TargetUsername = ReadString(ref r, wire, field);
                    break;
                case FieldBusPeer:
                    RequireWire(wire, 2, field);
                    m.Peers.Add(BusPeer.Decode(r.ReadBytes()));
                    break;
                case FieldGeneric:
                    RequireWire(wire, 2, field);
                    m.Generic = BusGeneric.Decode(r.ReadBytes());
                    break;
                case FieldStatus:
                    RequireWire(wire, 2, field);
                    m.Status = BusStatus.Decode(r.ReadBytes());
                    break;
                case FieldProtocolVersion:
                    RequireWire(wire, 0, field);
                    m.ProtocolVersion = (uint)r.ReadVarint();
                    break;
                case FieldSourceIsElevated:
                    RequireWire(wire, 0, field);
                    m.SourceIsElevated = r.ReadVarint() != 0;
                    break;
                default:
                    r.Skip(wire);
                    break;
            }
        }

        return m;
    }

    private static string ReadString(ref ProtoReader r, int wire, int field)
    {
        RequireWire(wire, 2, field);
        return Encoding.UTF8.GetString(r.ReadBytes());
    }

    private static void RequireWire(int actual, int expected, int field)
    {
        if (actual != expected)
            throw new InvalidDataException($"BusMessage field {field}: expected wire type {expected}, got {actual}.");
    }
}

/// <summary>Field 20 submessage: application payload type tag and bytes.</summary>
public sealed class BusGeneric
{
    /// <summary>Field 1 — opaque type tag; no enum exists in the recovered descriptors.</summary>
    public uint? Type { get; set; }

    /// <summary>Field 2 — payload bytes (for the AnselIpc channel: a serialized AnselIPCMessage).</summary>
    public byte[]? Data { get; set; }

    public byte[] Encode()
    {
        var w = new ProtoWriter();
        if (Type is not null)
            w.WriteUInt32(1, Type.Value);
        if (Data is not null)
            w.WriteBytes(2, Data);
        return w.ToArray();
    }

    public static BusGeneric Decode(ReadOnlySpan<byte> bytes)
    {
        var g = new BusGeneric();
        var r = new ProtoReader(bytes);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            switch (field)
            {
                case 1:
                    if (wire != 0)
                        throw new InvalidDataException($"BusMessage.Generic field 1: expected wire type 0, got {wire}.");
                    g.Type = (uint)r.ReadVarint();
                    break;
                case 2:
                    if (wire != 2)
                        throw new InvalidDataException($"BusMessage.Generic field 2: expected wire type 2, got {wire}.");
                    g.Data = r.ReadBytes().ToArray();
                    break;
                default:
                    r.Skip(wire);
                    break;
            }
        }

        return g;
    }
}

/// <summary>Field 21 submessage: status code (broadcaster notifications use 2 and 3).</summary>
public sealed class BusStatus
{
    public const int Received = 1;
    public const int Completed = 2;
    public const int AddressCollision = 3;

    /// <summary>Field 1 — <c>BusMessage.Status.Code</c>.</summary>
    public int? Code { get; set; }

    public byte[] Encode()
    {
        var w = new ProtoWriter();
        if (Code is not null)
            w.WriteUInt32(1, (uint)Code.Value);
        return w.ToArray();
    }

    public static BusStatus Decode(ReadOnlySpan<byte> bytes)
    {
        var s = new BusStatus();
        var r = new ProtoReader(bytes);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (field == 1 && wire == 0)
                s.Code = (int)r.ReadVarint();
            else if (field == 1)
                throw new InvalidDataException($"BusMessage.Status field 1: expected wire type 0, got {wire}.");
            else
                r.Skip(wire);
        }

        return s;
    }
}

/// <summary>Field 15 repeated submessage: one peer directory entry.</summary>
public sealed class BusPeer
{
    public string System { get; set; } = "";
    public string Module { get; set; } = "";
    public string? Session { get; set; }
    public string? Username { get; set; }
    public uint? Pid { get; set; }
    public bool? IsElevated { get; set; }

    public byte[] Encode()
    {
        var w = new ProtoWriter();
        w.WriteString(1, System);
        w.WriteString(2, Module);
        if (Session is not null)
            w.WriteString(3, Session);
        if (Username is not null)
            w.WriteString(4, Username);
        if (Pid is not null)
            w.WriteUInt32(5, Pid.Value);
        if (IsElevated is not null)
            w.WriteBool(6, IsElevated.Value);
        return w.ToArray();
    }

    public static BusPeer Decode(ReadOnlySpan<byte> bytes)
    {
        var p = new BusPeer();
        var r = new ProtoReader(bytes);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            switch (field)
            {
                case 1:
                    p.System = RequireString(ref r, wire, 1);
                    break;
                case 2:
                    p.Module = RequireString(ref r, wire, 2);
                    break;
                case 3:
                    p.Session = RequireString(ref r, wire, 3);
                    break;
                case 4:
                    p.Username = RequireString(ref r, wire, 4);
                    break;
                case 5:
                    if (wire != 0)
                        throw new InvalidDataException($"BusMessage.Peer field 5: expected wire type 0, got {wire}.");
                    p.Pid = (uint)r.ReadVarint();
                    break;
                case 6:
                    if (wire != 0)
                        throw new InvalidDataException($"BusMessage.Peer field 6: expected wire type 0, got {wire}.");
                    p.IsElevated = r.ReadVarint() != 0;
                    break;
                default:
                    r.Skip(wire);
                    break;
            }
        }

        return p;
    }

    private static string RequireString(ref ProtoReader r, int wire, int field)
    {
        if (wire != 2)
            throw new InvalidDataException($"BusMessage.Peer field {field}: expected wire type 2, got {wire}.");
        return Encoding.UTF8.GetString(r.ReadBytes());
    }
}

/// <summary>Minimal protobuf wire writer (varint + length-delimited fields).</summary>
internal struct ProtoWriter
{
    private byte[] _buffer;
    private int _length;

    public ProtoWriter()
    {
        _buffer = new byte[64];
        _length = 0;
    }

    public void WriteUInt32(int field, uint value)
    {
        WriteVarint((ulong)field << 3);
        WriteVarint(value);
    }

    public void WriteBool(int field, bool value)
    {
        WriteVarint((ulong)field << 3);
        WriteVarint(value ? 1UL : 0UL);
    }

    public void WriteFloat(int field, float value)
    {
        WriteVarint(((ulong)field << 3) | 5);
        Ensure(4);
        BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(_length, 4), BitConverter.SingleToUInt32Bits(value));
        _length += 4;
    }

    public void WriteString(int field, string value)
    {
        WriteBytes(field, Encoding.UTF8.GetBytes(value));
    }

    public void WriteBytes(int field, ReadOnlySpan<byte> value)
    {
        WriteVarint(((ulong)field << 3) | 2);
        WriteVarint((ulong)value.Length);
        Ensure(value.Length);
        value.CopyTo(_buffer.AsSpan(_length));
        _length += value.Length;
    }

    public void WriteMessage(int field, byte[] encoded)
    {
        WriteBytes(field, encoded);
    }

    private void WriteVarint(ulong value)
    {
        Ensure(10);
        while (value >= 0x80)
        {
            _buffer[_length++] = (byte)(value | 0x80);
            value >>= 7;
        }

        _buffer[_length++] = (byte)value;
    }

    private void Ensure(int extra)
    {
        var needed = _length + extra;
        if (needed <= _buffer.Length)
            return;
        var size = _buffer.Length;
        while (size < needed)
            size *= 2;
        Array.Resize(ref _buffer, size);
    }

    public byte[] ToArray() => _buffer.AsSpan(0, _length).ToArray();
}

/// <summary>Minimal strict protobuf wire reader for the codec above.</summary>
internal ref struct ProtoReader
{
    private readonly ReadOnlySpan<byte> _bytes;
    private int _position;

    public ProtoReader(ReadOnlySpan<byte> bytes)
    {
        _bytes = bytes;
        _position = 0;
    }

    public bool End => _position >= _bytes.Length;

    public ulong ReadVarint()
    {
        ulong result = 0;
        var shift = 0;
        while (true)
        {
            if (_position >= _bytes.Length)
                throw new InvalidDataException("Truncated varint.");
            if (shift >= 64)
                throw new InvalidDataException("Varint is too long.");
            var b = _bytes[_position++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return result;
            shift += 7;
        }
    }

    public ReadOnlySpan<byte> ReadBytes()
    {
        var len = ReadVarint();
        if (len > (ulong)(_bytes.Length - _position))
            throw new InvalidDataException("Length-delimited field exceeds the buffer.");
        var slice = _bytes.Slice(_position, (int)len);
        _position += (int)len;
        return slice;
    }

    public uint ReadFixed32()
    {
        if (_position + 4 > _bytes.Length)
            throw new InvalidDataException("Truncated fixed32 field.");
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(_bytes.Slice(_position, 4));
        _position += 4;
        return value;
    }

    public void Skip(int wireType)
    {
        switch (wireType)
        {
            case 0:
                ReadVarint();
                break;
            case 1:
                SkipRaw(8);
                break;
            case 2:
                var len = ReadVarint();
                if (len > (ulong)(_bytes.Length - _position))
                    throw new InvalidDataException("Length-delimited field exceeds the buffer.");
                _position += (int)len;
                break;
            case 5:
                SkipRaw(4);
                break;
            default:
                throw new InvalidDataException($"Unsupported protobuf wire type {wireType}.");
        }
    }

    private void SkipRaw(int count)
    {
        if (_position + count > _bytes.Length)
            throw new InvalidDataException("Truncated fixed-width field.");
        _position += count;
    }
}
