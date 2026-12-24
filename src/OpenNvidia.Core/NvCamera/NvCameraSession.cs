namespace OpenNvidia.Core.NvCamera;

/// <summary>Protocol-level failure raised by <see cref="NvCameraSession"/>.</summary>
public sealed class NvCameraException : Exception
{
    public NvCameraException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// High-level AnselIpc client for the in-game NvCamera peer (<c>Ansel:NvCamera</c>)
/// over NVIDIA MessageBus. The peer only answers peers registered as
/// <c>Ansel:NvCameraControl</c> (the identity the official overlay plugin uses
/// while it is running), so <see cref="Connect"/> defaults to that address.
/// </summary>
/// <remarks>
/// <para>
/// Live-tested protocol sequence (Cyberpunk 2077, driver 621.47): connect as
/// <c>Ansel:NvCameraControl</c>; <see cref="GetVersionAsync"/> →
/// <c>IpcVersionResponse 7.9.0</c>; <see cref="EnableModsSessionAsync"/> sends
/// <c>SetAnselEnabledRequest</c> and expects status <c>kOkModsOnly</c> (17) —
/// filter queries (<see cref="GetFilterListAsync"/>,
/// <see cref="GetStackInfoAsync"/>, <see cref="GetFilterInfoAsync"/>) are only
/// answered while the session is enabled; <see cref="SetFilterAttributeFloatAsync"/>
/// changes a slider live and returns <c>SetFilterAttributeResponse status=1</c>.
/// </para>
/// <para>
/// AnselIpc has no request id: responses are matched to pending calls by their
/// response oneof field (FIFO per field). Callers should therefore issue calls
/// sequentially (or at least not two calls expecting the same response field at
/// once). Observer callbacks arrive on the MessageBus worker thread; the async
/// API completes callers on the thread pool.
/// </para>
/// </remarks>
public sealed class NvCameraSession : IDisposable
{
    /// <summary><c>Status.kOk</c>.</summary>
    public const int StatusOk = 1;
    /// <summary><c>Status.kAlreadyEnabled</c>.</summary>
    public const int StatusAlreadyEnabled = 10;
    /// <summary><c>Status.kAlreadyDisabled</c>.</summary>
    public const int StatusAlreadyDisabled = 11;
    /// <summary><c>Status.kDisabled</c>.</summary>
    public const int StatusDisabled = 15;
    /// <summary><c>Status.kOkAnsel</c>.</summary>
    public const int StatusOkAnsel = 16;
    /// <summary><c>Status.kOkModsOnly</c> — the normal reply for a game-filter session.</summary>
    public const int StatusOkModsOnly = 17;

    private readonly MessageBusClient _client;
    private readonly object _gate = new();
    private readonly LinkedList<Pending> _pending = new();
    private bool _disposed;

    private sealed class Pending
    {
        public required int[] Expected { get; init; }

        public required TaskCompletionSource<AnselIpcMessage> Completion { get; init; }
    }

    /// <summary>Default per-request timeout.</summary>
    public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Registered bus system (default <c>Ansel</c>).</summary>
    public string System => _client.System;

    /// <summary>Registered bus module (default <c>NvCameraControl</c>).</summary>
    public string Module => _client.Module;

    /// <summary>Version reported by <see cref="GetVersionAsync"/> (zero until negotiated).</summary>
    public (uint Major, uint Minor, uint Patch) IpcVersion { get; private set; }

    /// <summary>True after a successful <see cref="EnableModsSessionAsync"/> and before disable/dispose.</summary>
    public bool SessionEnabled { get; private set; }

    /// <summary>True when this session currently owns the bus identity and can post.</summary>
    public bool IsConnected => !_disposed && _client.IsJoined();

    /// <summary>Raised for every decoded AnselIpc response received on this session (worker thread).</summary>
    public event Action<AnselIpcMessage>? ResponseReceived;

    private NvCameraSession(MessageBusClient client)
    {
        _client = client;
        _client.MessageReceived += OnBusMessage;
    }

    /// <summary>
    /// Connects to MessageBus as <paramref name="system"/>:<paramref name="module"/>
    /// (defaults <c>Ansel:NvCameraControl</c>) and waits for the broadcaster join.
    /// If the official NVIDIA Overlay plugin is running it holds
    /// <c>Ansel:NvCameraControl</c> and a join with the same name is rejected, so
    /// close the overlay host before connecting.
    /// </summary>
    public static NvCameraSession Connect(
        string system = "Ansel",
        string module = "NvCameraControl",
        string? libraryPath = null,
        string? configPath = null,
        TimeSpan? joinTimeout = null)
        => new(MessageBusClient.Connect(system, module, libraryPath, configPath, joinTimeout));

    private void OnBusMessage(BusMessage message, byte[] raw)
    {
        byte[]? payload = message.Generic?.Data;
        if (payload is null || payload.Length == 0)
            return;

        AnselIpcMessage ipc;
        try
        {
            ipc = AnselIpc.Parse(payload);
        }
        catch (Exception)
        {
            return;
        }

        if (ipc.Direction != AnselIpcDirection.Response)
            return;

        Pending? match = null;
        lock (_gate)
        {
            for (var node = _pending.First; node is not null; node = node.Next)
            {
                if (node.Value.Expected.Contains(ipc.OneofField))
                {
                    match = node.Value;
                    _pending.Remove(node);
                    break;
                }
            }
        }

        match?.Completion.TrySetResult(ipc);
        try
        {
            ResponseReceived?.Invoke(ipc);
        }
        catch
        {
            // Subscriber faults must not unwind into the MessageBus worker thread.
        }
    }

    private bool Post(byte[] payload)
        => _client.PostMessage(new BusMessage
        {
            UniqueId = MessageBusClient.NewUniqueId(),
            SourceSystem = _client.System,
            SourceModule = _client.Module,
            TargetSystem = "Ansel",
            TargetModule = "NvCamera",
            Generic = new BusGeneric { Type = 0, Data = payload },
        });

    /// <summary>
    /// Sends a serialized AnselIpc request and waits for the first response whose
    /// oneof field is in <paramref name="expectedResponses"/>.
    /// </summary>
    /// <exception cref="TimeoutException">No matching response arrived in time.</exception>
    /// <exception cref="NvCameraException">MessageBus refused to post the request.</exception>
    public async Task<AnselIpcMessage> SendAsync(byte[] request, TimeSpan? timeout, params int[] expectedResponses)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (expectedResponses.Length == 0)
            throw new ArgumentException("At least one expected response field is required.", nameof(expectedResponses));

        var pending = new Pending
        {
            Expected = expectedResponses,
            Completion = new TaskCompletionSource<AnselIpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        lock (_gate)
            _pending.AddLast(pending);

        TimeSpan wait = timeout ?? DefaultTimeout;
        try
        {
            if (!Post(request))
                throw new NvCameraException("MessageBus PostMessage returned false for an AnselIpc request.");

            Task completed = await Task.WhenAny(pending.Completion.Task, Task.Delay(wait)).ConfigureAwait(false);
            if (completed != pending.Completion.Task)
            {
                throw new TimeoutException(
                    $"Timed out after {wait.TotalMilliseconds:0} ms waiting for AnselIpc response field(s) " +
                    $"{string.Join(", ", expectedResponses)} from Ansel:NvCamera.");
            }

            return await pending.Completion.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
                _pending.Remove(pending);
        }
    }

    /// <summary>Negotiates the AnselIpc version with the game peer (<see cref="AnselIpc.IpcVersionRequest"/>).</summary>
    public async Task<(uint Major, uint Minor, uint Patch)> GetVersionAsync(TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.IpcVersionRequest(), timeout, AnselIpc.ResponseIpcVersion).ConfigureAwait(false);
        uint major = (uint)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
        uint minor = (uint)(AnselIpc.ReadVarint(response.Payload, 2) ?? 0);
        uint patch = (uint)(AnselIpc.ReadVarint(response.Payload, 3) ?? 0);
        IpcVersion = (major, minor, patch);
        return IpcVersion;
    }

    /// <summary>
    /// Sends <c>SetAnselEnabledRequest</c> using the negotiated IPC version (fetches
    /// it first when necessary) and returns the <c>SetAnselEnabledResponse</c> status.
    /// </summary>
    public async Task<int> SetAnselEnabledAsync(bool enabled, bool leaveFiltersEnabled = true, bool pauseApplication = false, TimeSpan? timeout = null)
    {
        if (IpcVersion.Major == 0)
            await GetVersionAsync(timeout).ConfigureAwait(false);

        byte[] request = AnselIpc.SetAnselEnabledRequest(
            IpcVersion.Major, IpcVersion.Minor, IpcVersion.Patch, enabled, leaveFiltersEnabled, pauseApplication);
        AnselIpcMessage response = await SendAsync(request, timeout, AnselIpc.ResponseSetAnselEnabled).ConfigureAwait(false);
        int status = (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
        SessionEnabled = enabled
            ? status is StatusOk or StatusOkAnsel or StatusOkModsOnly or StatusAlreadyEnabled
            : false;
        return status;
    }

    /// <summary>
    /// Opens the Mods-only Ansel session the game needs before answering filter
    /// requests. Live-tested: replies <c>kOkModsOnly</c> (17).
    /// </summary>
    public async Task<int> EnableModsSessionAsync(TimeSpan? timeout = null)
    {
        await GetVersionAsync(timeout).ConfigureAwait(false);
        int status = await SetAnselEnabledAsync(enabled: true, leaveFiltersEnabled: true, pauseApplication: false, timeout).ConfigureAwait(false);
        if (status is not (StatusOk or StatusOkAnsel or StatusOkModsOnly or StatusAlreadyEnabled))
            throw new NvCameraException($"SetAnselEnabled failed: status {status}.");
        return status;
    }

    /// <summary>Closes the session and returns the response status.</summary>
    public Task<int> DisableSessionAsync(TimeSpan? timeout = null)
        => DisableSessionAsync(leaveFiltersEnabled: true, timeout);

    /// <summary>
    /// Closes the session and returns the response status. With
    /// <paramref name="leaveFiltersEnabled"/> false the game turns off the
    /// active filter stack as part of closing the Ansel session.
    /// </summary>
    public async Task<int> DisableSessionAsync(bool leaveFiltersEnabled, TimeSpan? timeout = null)
    {
        int status = await SetAnselEnabledAsync(
            enabled: false,
            leaveFiltersEnabled: leaveFiltersEnabled,
            pauseApplication: false,
            timeout).ConfigureAwait(false);
        SessionEnabled = false;
        return status;
    }

    /// <summary>Every filter the game offers, as (full DriverStore .fx path, display name) pairs.</summary>
    public async Task<IReadOnlyList<(string Id, string Name)>> GetFilterListAsync(TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.GetFilterListRequest(), timeout, AnselIpc.ResponseGetFilterList).ConfigureAwait(false);
        List<string> ids = AnselIpc.ReadStrings(response.Payload, 1);
        List<string> names = AnselIpc.ReadStrings(response.Payload, 2);
        int count = Math.Min(ids.Count, names.Count);
        var result = new List<(string Id, string Name)>(count);
        for (var i = 0; i < count; i++)
            result.Add((ids[i], names[i]));
        return result;
    }

    /// <summary>The current filter stack: index 0 is "None", the rest are full filter ids.</summary>
    public async Task<IReadOnlyList<string>> GetStackInfoAsync(TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.GetStackInfoRequest(), timeout, AnselIpc.ResponseGetStackInfo).ConfigureAwait(false);
        return AnselIpc.ReadStrings(response.Payload, 1);
    }

    /// <summary>Full control metadata for the filter at <paramref name="stackIdx"/> (throws when empty/not ok).</summary>
    public async Task<AnselIpc.AnselFilterProperties> GetFilterInfoAsync(int stackIdx, TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.GetFilterInfoRequest(stackIdx), timeout, AnselIpc.ResponseGetFilterInfo).ConfigureAwait(false);
        int status = (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
        AnselIpc.AnselFilterProperties? properties = AnselIpc.GetFilterProperties(response);
        if (properties is null || properties.Controls.Count == 0)
            throw new NvCameraException($"GetFilterInfo({stackIdx}) returned no filter properties (status {status}).");
        return properties;
    }

    /// <summary>Sets one float/vector control of a stacked filter to raw normalised values.</summary>
    public async Task<int> SetFilterAttributeFloatAsync(string filterId, int stackIdx, int controlId, float[] values, TimeSpan? timeout = null)
    {
        byte[] request = AnselIpc.SetFilterAttributeFloatRequest(filterId, stackIdx, controlId, values);
        AnselIpcMessage response = await SendAsync(request, timeout, AnselIpc.ResponseSetFilterAttribute).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
    }

    /// <summary>Sets one boolean control of a stacked filter.</summary>
    public async Task<int> SetFilterAttributeBoolAsync(string filterId, int stackIdx, int controlId, bool[] values, TimeSpan? timeout = null)
    {
        byte[] request = AnselIpc.SetFilterAttributeBoolRequest(filterId, stackIdx, controlId, values);
        AnselIpcMessage response = await SendAsync(request, timeout, AnselIpc.ResponseSetFilterAttribute).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
    }

    /// <summary>Enables the filter <paramref name="filterId"/> at <paramref name="stackIdx"/> (SetFilter).</summary>
    public async Task<int> SetFilterAsync(string filterId, int stackIdx, TimeSpan? timeout = null)
    {
        var w = new ProtoWriter();
        w.WriteString(1, filterId);
        w.WriteUInt32(2, (uint)stackIdx);
        byte[] request = AnselIpc.WrapRequest(AnselIpc.EncodeRequest(AnselIpc.RequestSetFilter, w.ToArray()));
        AnselIpcMessage response = await SendAsync(request, timeout, AnselIpc.ResponseSetFilter).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
    }

    /// <summary>Inserts filter <paramref name="filterId"/> at <paramref name="stackIdx"/>.</summary>
    public async Task<int> InsertFilterAsync(string filterId, int stackIdx, TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.InsertFilterRequest(filterId, stackIdx), timeout, AnselIpc.ResponseInsertFilter).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
    }

    /// <summary>Removes the filter at <paramref name="stackIdx"/>.</summary>
    public async Task<int> RemoveFilterAsync(int stackIdx, TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.RemoveFilterRequest(stackIdx), timeout, AnselIpc.ResponseRemoveFilter).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
    }

    /// <summary>Reorders the stack to <paramref name="desiredStackIndices"/> (MoveFilter).</summary>
    public async Task<int> MoveFilterAsync(uint[] desiredStackIndices, TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.MoveFilterRequest(desiredStackIndices), timeout, AnselIpc.ResponseMoveFilter).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
    }

    /// <summary>Resets the filter at <paramref name="stackIdx"/> to its defaults.</summary>
    public async Task<int> ResetFilterValuesAsync(int stackIdx, TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.ResetFilterValuesRequest(stackIdx), timeout, AnselIpc.ResponseResetFilterValues).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 2) ?? 0);
    }

    /// <summary>Resets the whole filter stack (ResetEntireStack).</summary>
    public async Task<int> ResetEntireStackAsync(TimeSpan? timeout = null)
    {
        AnselIpcMessage response = await SendAsync(AnselIpc.ResetEntireStackRequest(), timeout, AnselIpc.ResponseResetEntireStack).ConfigureAwait(false);
        return (int)(AnselIpc.ReadVarint(response.Payload, 1) ?? 0);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _client.MessageReceived -= OnBusMessage;
        lock (_gate)
        {
            foreach (Pending pending in _pending)
                pending.Completion.TrySetException(new NvCameraException("The NvCamera session was disposed."));
            _pending.Clear();
        }

        _client.Dispose();
    }
}
