using System.Text;

namespace OpenNvidia.Core.NvCamera;

/// <summary>Which oneof branch an <see cref="AnselIpcMessage"/> carries.</summary>
public enum AnselIpcDirection
{
    Request,
    Response,
}

/// <summary>
/// Decoded envelope of one <c>AnselIpc.AnselIPCMessage</c>: the outer message is
/// a oneof <c>request</c> (field 1) or <c>response</c> (field 2), each wrapping
/// an <c>AnselIPCRequest</c> / <c>AnselIPCResponse</c> whose own oneof selects
/// the concrete operation by field number.
/// </summary>
/// <param name="Direction">Request or response branch.</param>
/// <param name="OneofField">Field number inside <c>AnselIPCRequest/Response</c>.</param>
/// <param name="OneofName">Known operation name, or null for an unmapped field.</param>
/// <param name="Payload">Raw bytes of the operation submessage.</param>
public sealed record AnselIpcMessage(AnselIpcDirection Direction, int OneofField, string? OneofName, byte[] Payload);

/// <summary>
/// Minimal hand-rolled proto2 codec for the AnselIpc messages needed to drive
/// NvCamera filters over MessageBus. Field numbers come from the recovered
/// <c>ipc.proto</c> descriptor (package <c>AnselIpc</c>):
/// <c>references/nvidia-reverse/docs/protocols/5662602366aa773bfebd4793f19a99f1c2452ed9c4a77c5e388482d16587d111.md</c>.
/// </summary>
/// <remarks>
/// Envelope:
/// <code>
/// AnselIPCMessage { oneof message { request = 1 ([AnselIPCRequest]); response = 2 ([AnselIPCResponse]); } }
/// AnselIPCRequest { oneof request { getFilterListRequest = 3; setFilterRequest = 13; ... getStackInfoRequest = 47; ... setFilterAndAttributesRequest = 60; } }
/// AnselIPCResponse { oneof response { getFilterListResponse = 1; setFilterResponse = 17; ... setFilterAndAttributesResponse = 61; } }
/// </code>
/// Empty requests are encoded as a zero-length submessage (e.g. GetFilterListRequest
/// is <c>1A 00</c> inside the request wrapper).
/// </remarks>
public static class AnselIpc
{
    // AnselIPCMessage oneof fields.
    public const int OuterRequestField = 1;
    public const int OuterResponseField = 2;

    // AnselIPCRequest oneof fields (selection).
    public const int RequestSetAnselEnabled = 1;
    public const int RequestGetFilterList = 3;
    public const int RequestGetAnselEnabled = 11;
    public const int RequestSetFilter = 13;
    public const int RequestSetFilterAttribute = 14;
    public const int RequestIsAnselAvailable = 17;
    public const int RequestGetFilterInfo = 22;
    public const int RequestResetFilterValues = 23;
    public const int RequestResetAllFilterValues = 24;
    public const int RequestIpcVersion = 26;
    public const int RequestUIReady = 28;
    public const int RequestGetProcessInfo = 33;
    public const int RequestResetEntireStack = 37;
    public const int RequestGetFeatureSet = 38;
    public const int RequestInsertFilter = 44;
    public const int RequestRemoveFilter = 45;
    public const int RequestMoveFilter = 46;
    public const int RequestGetStackInfo = 47;
    public const int RequestGetEnabledFeatureSet = 56;
    public const int RequestAnselReady = 58;
    public const int RequestSetFilterAndAttributes = 60;

    // AnselIPCResponse oneof fields (selection).
    public const int ResponseGetFilterList = 1;
    public const int ResponseSetAnselEnabled = 11;
    public const int ResponseGetAnselEnabled = 13;
    public const int ResponseIsAnselAvailable = 19;
    public const int ResponseGetProcessInfo = 34;
    public const int ResponseGetFeatureSet = 39;
    public const int ResponseSetFilter = 17;
    public const int ResponseSetFilterAttribute = 18;
    public const int ResponseGetFilterInfo = 24;
    public const int ResponseResetFilterValues = 25;
    public const int ResponseIpcVersion = 27;
    public const int ResponseResetEntireStack = 38;
    public const int ResponseMoveFilter = 45;
    public const int ResponseGetStackInfo = 46;
    public const int ResponseInsertFilter = 47;
    public const int ResponseRemoveFilter = 48;
    public const int ResponseSetFilterAndAttributes = 61;

    // FilterProperties.ControlDescription control-type enum values (ControlType).
    public const int ControlTypeSlider = 1;
    public const int ControlTypeBoolean = 2;

    private static readonly Dictionary<int, string> RequestNames = new()
    {
        [RequestSetAnselEnabled] = "SetAnselEnabledRequest",
        [RequestGetFilterList] = "GetFilterListRequest",
        [RequestGetAnselEnabled] = "GetAnselEnabledRequest",
        [RequestSetFilter] = "SetFilterRequest",
        [RequestSetFilterAttribute] = "SetFilterAttributeRequest",
        [RequestIsAnselAvailable] = "IsAnselAvailableRequest",
        [RequestGetFilterInfo] = "GetFilterInfoRequest",
        [RequestResetFilterValues] = "ResetFilterValuesRequest",
        [RequestResetAllFilterValues] = "ResetAllFilterValuesRequest",
        [RequestIpcVersion] = "IpcVersionRequest",
        [RequestUIReady] = "UIReadyRequest",
        [RequestGetProcessInfo] = "GetProcessInfoRequest",
        [RequestResetEntireStack] = "ResetEntireStackRequest",
        [RequestGetFeatureSet] = "GetFeatureSetRequest",
        [RequestGetEnabledFeatureSet] = "GetEnabledFeatureSetRequest",
        [RequestAnselReady] = "AnselReadyRequest",
        [RequestInsertFilter] = "InsertFilterRequest",
        [RequestRemoveFilter] = "RemoveFilterRequest",
        [RequestMoveFilter] = "MoveFilterRequest",
        [RequestGetStackInfo] = "GetStackInfoRequest",
        [RequestSetFilterAndAttributes] = "SetFilterAndAttributesRequest",
    };

    private static readonly Dictionary<int, string> ResponseNames = new()
    {
        [ResponseGetFilterList] = "GetFilterListResponse",
        [ResponseSetAnselEnabled] = "SetAnselEnabledResponse",
        [ResponseGetAnselEnabled] = "GetAnselEnabledResponse",
        [ResponseIsAnselAvailable] = "IsAnselAvailableResponse",
        [ResponseGetProcessInfo] = "GetProcessInfoResponse",
        [ResponseGetFeatureSet] = "GetFeatureSetResponse",
        [ResponseSetFilter] = "SetFilterResponse",
        [ResponseSetFilterAttribute] = "SetFilterAttributeResponse",
        [ResponseGetFilterInfo] = "GetFilterInfoResponse",
        [ResponseResetFilterValues] = "ResetFilterValuesResponse",
        [ResponseIpcVersion] = "IpcVersionResponse",
        [ResponseResetEntireStack] = "ResetEntireStackResponse",
        [ResponseMoveFilter] = "MoveFilterResponse",
        [ResponseGetStackInfo] = "GetStackInfoResponse",
        [ResponseInsertFilter] = "InsertFilterResponse",
        [ResponseRemoveFilter] = "RemoveFilterResponse",
        [ResponseSetFilterAndAttributes] = "SetFilterAndAttributesResponse",
    };

    /// <summary>Wraps an already-encoded <c>AnselIPCRequest</c> in an <c>AnselIPCMessage</c>.</summary>
    public static byte[] WrapRequest(byte[] request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var w = new ProtoWriter();
        w.WriteBytes(OuterRequestField, request);
        return w.ToArray();
    }

    /// <summary>Encodes an <c>AnselIPCRequest</c> whose oneof selects <paramref name="requestOneofField"/>.</summary>
    public static byte[] EncodeRequest(int requestOneofField, byte[]? payload = null)
    {
        var w = new ProtoWriter();
        w.WriteBytes(requestOneofField, payload ?? Array.Empty<byte>());
        return w.ToArray();
    }

    /// <summary><c>GetFilterListRequest</c> (oneof field 3, empty).</summary>
    public static byte[] GetFilterListRequest() => WrapRequest(EncodeRequest(RequestGetFilterList));

    /// <summary><c>GetStackInfoRequest</c> (oneof field 47, empty).</summary>
    public static byte[] GetStackInfoRequest() => WrapRequest(EncodeRequest(RequestGetStackInfo));

    /// <summary><c>IpcVersionRequest</c> (oneof field 26, empty).</summary>
    public static byte[] IpcVersionRequest() => WrapRequest(EncodeRequest(RequestIpcVersion));

    /// <summary>
    /// <c>SetAnselEnabledRequest</c> (oneof field 1): <c>major=1</c>, <c>minor=2</c>,
    /// <c>patch=3</c>, <c>enabled=4</c>, <c>leaveFiltersEnabled=5</c>,
    /// <c>pauseApplication=6</c>.
    /// </summary>
    public static byte[] SetAnselEnabledRequest(
        uint major,
        uint minor,
        uint patch,
        bool enabled,
        bool leaveFiltersEnabled = true,
        bool pauseApplication = false)
    {
        var w = new ProtoWriter();
        w.WriteUInt32(1, major);
        w.WriteUInt32(2, minor);
        w.WriteUInt32(3, patch);
        w.WriteBool(4, enabled);
        w.WriteBool(5, leaveFiltersEnabled);
        w.WriteBool(6, pauseApplication);
        return WrapRequest(EncodeRequest(RequestSetAnselEnabled, w.ToArray()));
    }

    /// <summary>
    /// Parses an <c>AnselIPCMessage</c> byte payload. Throws
    /// <see cref="InvalidDataException"/> when the bytes are not a well-formed
    /// request/response envelope.
    /// </summary>
    public static AnselIpcMessage Parse(ReadOnlySpan<byte> bytes)
    {
        var outer = new ProtoReader(bytes);
        int? directionField = null;
        byte[]? inner = null;
        while (!outer.End)
        {
            var tag = outer.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (field == OuterRequestField || field == OuterResponseField)
            {
                if (wire != 2)
                    throw new InvalidDataException($"AnselIPCMessage field {field}: expected length-delimited wire type, got {wire}.");
                directionField = field;
                inner = outer.ReadBytes().ToArray();
            }
            else
            {
                outer.Skip(wire);
            }
        }

        if (directionField is null || inner is null)
            throw new InvalidDataException("Not an AnselIPCMessage: neither request (1) nor response (2) is set.");

        var direction = directionField == OuterRequestField ? AnselIpcDirection.Request : AnselIpcDirection.Response;
        var names = direction == AnselIpcDirection.Request ? RequestNames : ResponseNames;

        var choice = new ProtoReader(inner);
        while (!choice.End)
        {
            var tag = choice.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (field <= 0)
                throw new InvalidDataException("AnselIPC request/response contains an invalid oneof field number 0.");
            if (wire == 2)
            {
                byte[] sub = choice.ReadBytes().ToArray();
                names.TryGetValue(field, out string? name);
                return new AnselIpcMessage(direction, field, name, sub);
            }

            // A non-length-delimited oneof would be a schema we do not model; skip and report as unmapped.
            choice.Skip(wire);
            names.TryGetValue(field, out string? fallback);
            return new AnselIpcMessage(direction, field, fallback, Array.Empty<byte>());
        }

        throw new InvalidDataException("AnselIPC request/response carries no oneof payload.");
    }

    /// <summary>Reads a repeated length-delimited string field from a submessage.</summary>
    public static List<string> ReadStrings(byte[] message, int field)
    {
        var result = new List<string>();
        var r = new ProtoReader(message);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var number = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (number == field && wire == 2)
                result.Add(Encoding.UTF8.GetString(r.ReadBytes()));
            else
                r.Skip(wire);
        }

        return result;
    }

    /// <summary>Reads an optional length-delimited string field from a submessage.</summary>
    public static string? ReadString(byte[] message, int field)
    {
        var r = new ProtoReader(message);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var number = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (number == field && wire == 2)
                return Encoding.UTF8.GetString(r.ReadBytes());
            r.Skip(wire);
        }

        return null;
    }

    /// <summary>Reads an optional varint field (e.g. status = 1) from a submessage.</summary>
    public static ulong? ReadVarint(byte[] message, int field)
    {
        var r = new ProtoReader(message);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var number = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (number == field && wire == 0)
                return r.ReadVarint();
            r.Skip(wire);
        }

        return null;
    }

    /// <summary><c>GetFilterInfoRequest</c> (oneof 22): <c>stackIdx = 1</c>.</summary>
    public static byte[] GetFilterInfoRequest(int stackIdx)
    {
        var w = new ProtoWriter();
        w.WriteUInt32(1, (uint)stackIdx);
        return WrapRequest(EncodeRequest(RequestGetFilterInfo, w.ToArray()));
    }

    /// <summary>
    /// <c>SetFilterAttributeRequest</c> (oneof 14) for a float control:
    /// <c>filterId = 1</c>, <c>stackIdx = 2</c>, <c>controlId = 3</c>,
    /// <c>floatValue = 4</c> (repeated, raw normalised values).
    /// </summary>
    public static byte[] SetFilterAttributeFloatRequest(string filterId, int stackIdx, int controlId, params float[] values)
    {
        ArgumentNullException.ThrowIfNull(filterId);
        var w = new ProtoWriter();
        w.WriteString(1, filterId);
        w.WriteUInt32(2, (uint)stackIdx);
        w.WriteUInt32(3, (uint)controlId);
        foreach (float value in values)
            w.WriteFloat(4, value);
        return WrapRequest(EncodeRequest(RequestSetFilterAttribute, w.ToArray()));
    }

    /// <summary><c>SetFilterAttributeRequest</c> (oneof 14) for a boolean control: <c>boolValue = 5</c>.</summary>
    public static byte[] SetFilterAttributeBoolRequest(string filterId, int stackIdx, int controlId, params bool[] values)
    {
        ArgumentNullException.ThrowIfNull(filterId);
        var w = new ProtoWriter();
        w.WriteString(1, filterId);
        w.WriteUInt32(2, (uint)stackIdx);
        w.WriteUInt32(3, (uint)controlId);
        foreach (bool value in values)
            w.WriteBool(5, value);
        return WrapRequest(EncodeRequest(RequestSetFilterAttribute, w.ToArray()));
    }

    /// <summary><c>InsertFilterRequest</c> (oneof 44): <c>filterId = 1</c>, <c>stackIdx = 2</c>.</summary>
    public static byte[] InsertFilterRequest(string filterId, int stackIdx)
    {
        ArgumentNullException.ThrowIfNull(filterId);
        var w = new ProtoWriter();
        w.WriteString(1, filterId);
        w.WriteUInt32(2, (uint)stackIdx);
        return WrapRequest(EncodeRequest(RequestInsertFilter, w.ToArray()));
    }

    /// <summary><c>RemoveFilterRequest</c> (oneof 45): <c>stackIdx = 1</c>.</summary>
    public static byte[] RemoveFilterRequest(int stackIdx)
    {
        var w = new ProtoWriter();
        w.WriteUInt32(1, (uint)stackIdx);
        return WrapRequest(EncodeRequest(RequestRemoveFilter, w.ToArray()));
    }

    /// <summary><c>MoveFilterRequest</c> (oneof 46): repeated <c>desiredStackIndices = 1</c>.</summary>
    public static byte[] MoveFilterRequest(params uint[] desiredStackIndices)
    {
        ArgumentNullException.ThrowIfNull(desiredStackIndices);
        var w = new ProtoWriter();
        foreach (uint index in desiredStackIndices)
            w.WriteUInt32(1, index);
        return WrapRequest(EncodeRequest(RequestMoveFilter, w.ToArray()));
    }

    /// <summary><c>ResetFilterValuesRequest</c> (oneof 23): <c>stackIdx = 1</c>.</summary>
    public static byte[] ResetFilterValuesRequest(int stackIdx)
    {
        var w = new ProtoWriter();
        w.WriteUInt32(1, (uint)stackIdx);
        return WrapRequest(EncodeRequest(RequestResetFilterValues, w.ToArray()));
    }

    /// <summary><c>ResetEntireStackRequest</c> (oneof 37, empty).</summary>
    public static byte[] ResetEntireStackRequest() => WrapRequest(EncodeRequest(RequestResetEntireStack));

    /// <summary>Decoded <c>AnselIpc.FilterProperties</c> (filter id, display names, controls).</summary>
    public sealed class AnselFilterProperties
    {
        public string FilterId { get; set; } = "";
        public string FilterDisplayName { get; set; } = "";
        public string? FilterDisplayNameEnglish { get; set; }
        public List<AnselControlInfo> Controls { get; } = new();
    }

    /// <summary>One <c>FilterProperties.ControlDescription</c> with decoded typed values.</summary>
    public sealed class AnselControlInfo
    {
        public int ControlId { get; set; }
        public string DisplayName { get; set; } = "";
        public string? DisplayNameEnglish { get; set; }
        public float MinValueUi { get; set; }
        public float MaxValueUi { get; set; }
        public int ControlType { get; set; }
        public int UiPrecision { get; set; }
        public string? MeasurementUnit { get; set; }
        public string? Tooltip { get; set; }
        public List<AnselFloatValue> FloatValues { get; } = new();
        public List<AnselBoolValue> BoolValues { get; } = new();
    }

    /// <summary><c>FilterProperties.ValuesFloat</c> (raw normalised float range).</summary>
    public sealed record AnselFloatValue(
        float Current,
        float Default,
        float Minimum,
        float Maximum,
        float StepSize,
        float? StepSizeUi,
        float? MinValueUi,
        float? MaxValueUi);

    /// <summary><c>FilterProperties.ValuesBool</c>.</summary>
    public sealed record AnselBoolValue(bool Current, bool Default, bool Minimum, bool Maximum);

    /// <summary>Extracts decoded <c>filterProperties</c> from a GetFilterInfo/SetFilter/InsertFilter response, if present.</summary>
    public static AnselFilterProperties? GetFilterProperties(AnselIpcMessage message)
    {
        if (message.Direction != AnselIpcDirection.Response)
            return null;
        byte[]? props = null;
        if (message.OneofField is ResponseGetFilterInfo or ResponseSetFilter or ResponseInsertFilter)
        {
            props = ReadBytes(message.Payload, 3);
        }
        else if (message.OneofField == ResponseSetFilterAndAttributes)
        {
            byte[]? setFilter = ReadBytes(message.Payload, 1);
            if (setFilter is not null)
                props = ReadBytes(setFilter, 3);
        }

        return props is null ? null : DecodeFilterProperties(props);
    }

    /// <summary>Decodes the nested <c>filterProperties = 3</c> submessage used by filter responses.</summary>
    public static AnselFilterProperties DecodeFilterProperties(byte[] payload)
    {
        var result = new AnselFilterProperties();
        var r = new ProtoReader(payload);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            switch (field)
            {
                case 1 when wire == 2:
                    result.FilterId = Encoding.UTF8.GetString(r.ReadBytes());
                    break;
                case 2 when wire == 2:
                    result.FilterDisplayName = Encoding.UTF8.GetString(r.ReadBytes());
                    break;
                case 3 when wire == 2:
                    result.Controls.Add(DecodeControl(r.ReadBytes().ToArray()));
                    break;
                case 4 when wire == 2:
                    result.FilterDisplayNameEnglish = Encoding.UTF8.GetString(r.ReadBytes());
                    break;
                default:
                    r.Skip(wire);
                    break;
            }
        }

        return result;
    }

    private static AnselControlInfo DecodeControl(byte[] payload)
    {
        var c = new AnselControlInfo();
        var r = new ProtoReader(payload);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            switch (field)
            {
                case 1 when wire == 0:
                    c.ControlId = (int)r.ReadVarint();
                    break;
                case 2 when wire == 2:
                    c.DisplayName = Encoding.UTF8.GetString(r.ReadBytes());
                    break;
                case 3 when wire == 5:
                    c.MinValueUi = BitConverter.UInt32BitsToSingle(r.ReadFixed32());
                    break;
                case 4 when wire == 5:
                    c.MaxValueUi = BitConverter.UInt32BitsToSingle(r.ReadFixed32());
                    break;
                case 5 when wire == 0:
                    c.ControlType = (int)r.ReadVarint();
                    break;
                case 6 when wire == 2:
                    c.FloatValues.Add(DecodeFloatValue(r.ReadBytes().ToArray()));
                    break;
                case 7 when wire == 2:
                    c.BoolValues.Add(DecodeBoolValue(r.ReadBytes().ToArray()));
                    break;
                case 10 when wire == 0:
                    c.UiPrecision = (int)r.ReadVarint();
                    break;
                case 11 when wire == 2:
                    c.MeasurementUnit = Encoding.UTF8.GetString(r.ReadBytes());
                    break;
                case 13 when wire == 2:
                    c.Tooltip = Encoding.UTF8.GetString(r.ReadBytes());
                    break;
                case 14 when wire == 2:
                    c.DisplayNameEnglish = Encoding.UTF8.GetString(r.ReadBytes());
                    break;
                default:
                    r.Skip(wire);
                    break;
            }
        }

        return c;
    }

    private static AnselFloatValue DecodeFloatValue(byte[] payload)
    {
        float current = 0, @default = 0, minimum = 0, maximum = 0, stepSize = 0;
        float? stepSizeUi = null, minValueUi = null, maxValueUi = null;
        var r = new ProtoReader(payload);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (wire == 5)
            {
                float f = BitConverter.UInt32BitsToSingle(r.ReadFixed32());
                switch (field)
                {
                    case 1: current = f; break;
                    case 2: @default = f; break;
                    case 3: minimum = f; break;
                    case 4: maximum = f; break;
                    case 5: stepSize = f; break;
                    case 6: stepSizeUi = f; break;
                    case 7: minValueUi = f; break;
                    case 8: maxValueUi = f; break;
                }
            }
            else
            {
                r.Skip(wire);
            }
        }

        return new AnselFloatValue(current, @default, minimum, maximum, stepSize, stepSizeUi, minValueUi, maxValueUi);
    }

    private static AnselBoolValue DecodeBoolValue(byte[] payload)
    {
        var values = new bool[4];
        var r = new ProtoReader(payload);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var field = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (wire == 0 && field is >= 1 and <= 4)
                values[field - 1] = r.ReadVarint() != 0;
            else
                r.Skip(wire);
        }

        return new AnselBoolValue(values[0], values[1], values[2], values[3]);
    }

    private static byte[]? ReadBytes(byte[] message, int field)
    {
        var r = new ProtoReader(message);
        while (!r.End)
        {
            var tag = r.ReadVarint();
            var number = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (number == field && wire == 2)
                return r.ReadBytes().ToArray();
            r.Skip(wire);
        }

        return null;
    }

    /// <summary>Human-readable one-line summary of an AnselIpc message for diagnostics.</summary>
    public static string Summarize(AnselIpcMessage message)
    {
        string name = message.OneofName ?? $"field {message.OneofField}";
        string detail = "";
        try
        {
            if (message.Direction == AnselIpcDirection.Response && message.OneofField == ResponseGetFilterList)
            {
                var ids = ReadStrings(message.Payload, 1);
                var names = ReadStrings(message.Payload, 2);
                detail = $" ids={ids.Count} names={names.Count} [" + string.Join("; ", ids.Zip(names, (id, n) => $"{n} => {Path.GetFileName(id)}").Take(8)) + (ids.Count > 8 ? "; ..." : "") + "]";
            }
            else if (message.Direction == AnselIpcDirection.Response && message.OneofField == ResponseGetStackInfo)
            {
                var ids = ReadStrings(message.Payload, 1);
                detail = $" filterIds={ids.Count} [" + string.Join(", ", ids.Take(8).Select(Path.GetFileName)) + (ids.Count > 8 ? ", ..." : "") + "]";
            }
            else if (message.Direction == AnselIpcDirection.Response && message.OneofField == ResponseIpcVersion)
            {
                detail = $" major={ReadVarint(message.Payload, 1)} minor={ReadVarint(message.Payload, 2)} patch={ReadVarint(message.Payload, 3)}";
            }
            else if (message.Direction == AnselIpcDirection.Response && message.OneofField == ResponseGetAnselEnabled)
            {
                detail = $" enabled={ReadVarint(message.Payload, 1)}";
            }
            else if (message.Direction == AnselIpcDirection.Response && message.OneofField == ResponseIsAnselAvailable)
            {
                detail = $" available={ReadVarint(message.Payload, 1)}";
            }
            else if (message.Direction == AnselIpcDirection.Response && message.OneofField == ResponseGetProcessInfo)
            {
                detail = $" processId={ReadVarint(message.Payload, 2)} processPath={ReadString(message.Payload, 3)}";
            }
            else if (message.Direction == AnselIpcDirection.Response && message.OneofField == ResponseGetFeatureSet)
            {
                detail = $" sdkDetected={ReadVarint(message.Payload, 1)} modsAvailable={ReadVarint(message.Payload, 2)} restyleAvailable={ReadVarint(message.Payload, 3)} allowOffline={ReadVarint(message.Payload, 4)}";
            }
            else if (message.Direction == AnselIpcDirection.Response
                && message.OneofField is ResponseGetFilterInfo or ResponseSetFilter or ResponseInsertFilter or ResponseSetFilterAndAttributes)
            {
                var props = GetFilterProperties(message);
                if (props is null)
                {
                    detail = $" status={ReadVarint(message.Payload, 1)} payload={message.Payload.Length}B";
                }
                else
                {
                    var controls = new List<string>();
                    foreach (var c in props.Controls)
                    {
                        string controlName = c.DisplayNameEnglish ?? c.DisplayName;
                        if (c.FloatValues.Count > 0)
                        {
                            var f = c.FloatValues[0];
                            double ui = f.Maximum > f.Minimum
                                ? c.MinValueUi + (f.Current - f.Minimum) / (f.Maximum - f.Minimum) * (c.MaxValueUi - c.MinValueUi)
                                : f.Current;
                            double defUi = f.Maximum > f.Minimum
                                ? c.MinValueUi + (f.Default - f.Minimum) / (f.Maximum - f.Minimum) * (c.MaxValueUi - c.MinValueUi)
                                : f.Default;
                            controls.Add($"#{c.ControlId} {controlName} raw={f.Current:0.###} ui={ui:0.##} [{c.MinValueUi:0.#}..{c.MaxValueUi:0.#}] def={defUi:0.##} step={f.StepSize:0.###}");
                        }
                        else if (c.BoolValues.Count > 0)
                        {
                            var b = c.BoolValues[0];
                            controls.Add($"#{c.ControlId} {controlName} bool={(b.Current ? 1 : 0)} def={(b.Default ? 1 : 0)}");
                        }
                        else
                        {
                            controls.Add($"#{c.ControlId} {controlName} type={c.ControlType}");
                        }
                    }

                    detail = $" filter={Path.GetFileName(props.FilterId)} ({props.FilterDisplayNameEnglish ?? props.FilterDisplayName}) controls=[{string.Join("; ", controls)}]";
                }
            }
            else if (message.Direction == AnselIpcDirection.Response)
            {
                var status = ReadVarint(message.Payload, 1);
                detail = status is null ? $" payload={message.Payload.Length}B" : $" status={status} payload={message.Payload.Length}B";
            }
        }
        catch (Exception ex)
        {
            detail = $" (summary failed: {ex.Message})";
        }

        return $"{(message.Direction == AnselIpcDirection.Request ? "request" : "response")} {name}{detail}";
    }
}
