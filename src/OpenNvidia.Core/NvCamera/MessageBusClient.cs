using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenNvidia.Core.NvCamera;

/// <summary>
/// Minimal client for NVIDIA's local MessageBus (NvMessageBus.dll, "MessageBus
/// Client version 3.21") using interface version 1: raw serialized
/// <see cref="BusMessage"/> protobuf bytes are exchanged over the named pipe
/// <c>\\.\pipe\NvMessageBusBroadcast</c>.
/// </summary>
/// <remarks>
/// <para>
/// Reverse-engineered interface facts (see
/// <c>references/nvidia-reverse</c> NvMessageBus.dll sha
/// <c>348162a5…f85d</c>):
/// <c>getMessageBusInterfaceWithConfig(int version 1..3, const wchar_t* configFile)</c>
/// returns an interface pointer; <c>configFile</c> must be an existing regular
/// file in the <c>messagebus.conf</c> schema (or null for the registry config).
/// The v1 interface vtable has <c>+0x08 PostMessage(bytes, len)</c>,
/// <c>+0x18 AddObserver(handle, system, module)</c>,
/// <c>+0x20 RemoveObserver(handle)</c>, <c>+0x28 GetUniqueId</c>,
/// <c>+0x30 IsJoined</c>. The observer handle is opaque to the DLL except for
/// its first machine word, which is a pointer to a vtable whose slot 0 is
/// called as <c>void (*)(void* self, const void* data, size_t len)</c> with the
/// exact pipe payload (a serialized <c>BusMessage</c>).
/// </para>
/// <para>
/// Behaviour: joining is asynchronous (poll <see cref="Joined"/> /
/// <see cref="IsJoined"/>, or rely on <see cref="Connect"/> waiting); peer names
/// are not allow-listed for same-session peers, but registering an address
/// another process already uses triggers an AddressCollision and the join does
/// not complete. Messages from the registered address itself are not delivered
/// back. Payloads are limited to 1 MiB plus the 4-byte length prefix by the
/// transport. Observer callbacks run on the MessageBus client's own worker
/// thread; subscribers must not block or let exceptions escape.
/// </para>
/// </remarks>
public sealed class MessageBusClient : IDisposable
{
    /// <summary>Maximum message size accepted by the pipe transport (0x100000).</summary>
    public const int MaxPayloadBytes = 0x100000;

    // v1 vtable slots (byte offset / 8). Slot 0 is Version(), slot 2 is the
    // deprecated PostEncryptedMessage alias of PostMessage.
    private const int SlotPostMessage = 1;      // +0x08
    private const int SlotAddObserver = 3;      // +0x18
    private const int SlotRemoveObserver = 4;   // +0x20
    private const int SlotIsJoined = 6;         // +0x30

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GetInterfaceWithConfigFn(int version, IntPtr configPathUtf16);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ReleaseInterfaceFn(IntPtr iface);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte PostMessageFn(IntPtr iface, IntPtr data, nuint length);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AddObserverFn(IntPtr iface, IntPtr handle, IntPtr systemUtf8, IntPtr moduleUtf8);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RemoveObserverFn(IntPtr iface, IntPtr handle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte IsJoinedFn(IntPtr iface);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ObserverCallback(IntPtr self, IntPtr data, nuint length);

    // Rooted for the process lifetime so the reverse-P/Invoke thunk stays valid.
    private static readonly ObserverCallback CallbackThunk = OnNativeMessage;

    private static readonly ConcurrentDictionary<IntPtr, MessageBusClient> Registry = new();

    private IntPtr _library;
    private IntPtr _iface;
    private IntPtr _observerObject;
    private IntPtr _observerVtable;
    private IntPtr _systemUtf8;
    private IntPtr _moduleUtf8;
    private ReleaseInterfaceFn? _release;
    private PostMessageFn? _postMessage;
    private AddObserverFn? _addObserver;
    private RemoveObserverFn? _removeObserver;
    private IsJoinedFn? _isJoined;
    private bool _disposed;

    private MessageBusClient(string system, string module, string libraryPath, string? configPath)
    {
        System = system;
        Module = module;
        LibraryPath = libraryPath;
        ConfigPath = configPath;
    }

    /// <summary>Registered bus system name (e.g. <c>Ansel</c>).</summary>
    public string System { get; }

    /// <summary>Registered bus module name (e.g. <c>NvCameraControl</c>).</summary>
    public string Module { get; }

    /// <summary>The NvMessageBus.dll loaded for this client.</summary>
    public string LibraryPath { get; }

    /// <summary>The config file passed to the client, or null for the registry configuration.</summary>
    public string? ConfigPath { get; }

    /// <summary>True once the broadcaster accepted the observer's join (set by <see cref="Connect"/>).</summary>
    public bool Joined { get; private set; }

    /// <summary>Raised for each incoming message on the MessageBus worker thread.</summary>
    public event Action<BusMessage, byte[]>? MessageReceived;

    /// <summary>Raised when an incoming payload cannot be decoded (worker thread).</summary>
    public event Action<string>? ReceiveFailed;

    /// <summary>Default NvMessageBus.dll location for the installed NVIDIA App.</summary>
    public static string DefaultLibraryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "NVIDIA Corporation",
        "NVIDIA App",
        "MessageBus",
        "NvMessageBus.dll");

    /// <summary>Default messagebus.conf next to the library, when present.</summary>
    public static string? DefaultConfigPath()
    {
        string path = Path.Combine(Path.GetDirectoryName(DefaultLibraryPath) ?? "", "messagebus.conf");
        return File.Exists(path) ? path : null;
    }

    /// <summary>Fresh request id (<c>uniqueid</c>) in the same GUID-string shape the DLL generates.</summary>
    public static string NewUniqueId() => Guid.NewGuid().ToString();

    /// <summary>
    /// Loads NvMessageBus.dll, requests the v1 interface, registers the observer
    /// as <paramref name="system"/>:<paramref name="module"/> and waits until the
    /// broadcaster confirms the join or <paramref name="joinTimeout"/> elapses.
    /// </summary>
    /// <exception cref="FileNotFoundException">NvMessageBus.dll is not installed at the given path.</exception>
    /// <exception cref="InvalidOperationException">The DLL refused to create a v1 interface.</exception>
    /// <exception cref="TimeoutException">The join was not acknowledged in time (broadcaster down, or address collision).</exception>
    public static MessageBusClient Connect(
        string system,
        string module,
        string? libraryPath = null,
        string? configPath = null,
        TimeSpan? joinTimeout = null)
    {
        if (string.IsNullOrWhiteSpace(system))
            throw new ArgumentException("A non-empty MessageBus system name is required.", nameof(system));
        if (string.IsNullOrWhiteSpace(module))
            throw new ArgumentException("A non-empty MessageBus module name is required.", nameof(module));
        if (system.Contains('\0') || module.Contains('\0'))
            throw new ArgumentException("MessageBus names must not contain NUL characters.");

        string dll = libraryPath ?? DefaultLibraryPath;
        if (!File.Exists(dll))
            throw new FileNotFoundException("NvMessageBus.dll was not found.", dll);

        configPath ??= DefaultConfigPath();
        var client = new MessageBusClient(system, module, dll, configPath);
        try
        {
            client.Initialize();
            TimeSpan timeout = joinTimeout ?? TimeSpan.FromSeconds(5);
            var sw = Stopwatch.StartNew();
            while (!client.IsJoined() && sw.Elapsed < timeout)
                Thread.Sleep(25);

            if (!client.IsJoined())
            {
                throw new TimeoutException(
                    $"Timed out after {timeout.TotalSeconds:0.#}s joining MessageBus as {system}:{module}. " +
                    "The broadcaster may not be running, the address may already be in use (AddressCollision), " +
                    "or the join was rejected. See %ProgramData%\\NVIDIA Corporation\\NVIDIA App\\MessageBus.");
            }

            client.Joined = true;
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>Polls the v1 interface's IsJoined flag (safe to call from any thread).</summary>
    public bool IsJoined()
    {
        if (_disposed || _iface == IntPtr.Zero || _isJoined is null)
            return false;
        return _isJoined(_iface) != 0;
    }

    /// <summary>Encodes and posts <paramref name="message"/>; returns the DLL's PostMessage result.</summary>
    public bool PostMessage(BusMessage message) => PostRaw(message.Encode());

    /// <summary>Posts already-serialized BusMessage protobuf bytes; returns the DLL's PostMessage result.</summary>
    public bool PostRaw(byte[] bytes)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_iface == IntPtr.Zero || _postMessage is null)
            throw new InvalidOperationException("MessageBus client is not connected.");
        if (bytes.Length == 0)
            throw new ArgumentException("MessageBus payload must not be empty.", nameof(bytes));
        if (bytes.Length > MaxPayloadBytes)
            throw new ArgumentException($"MessageBus payload exceeds the {MaxPayloadBytes}-byte transport limit.", nameof(bytes));

        IntPtr buffer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            return _postMessage(_iface, buffer, (nuint)bytes.Length) != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private void Initialize()
    {
        _library = NativeLibrary.Load(LibraryPath);
        GetInterfaceWithConfigFn getInterface = Marshal.GetDelegateForFunctionPointer<GetInterfaceWithConfigFn>(
            NativeLibrary.GetExport(_library, "getMessageBusInterfaceWithConfig"));
        _release = Marshal.GetDelegateForFunctionPointer<ReleaseInterfaceFn>(
            NativeLibrary.GetExport(_library, "releaseMessageBusInterface"));

        IntPtr configPointer = IntPtr.Zero;
        try
        {
            if (ConfigPath is not null)
                configPointer = Marshal.StringToHGlobalUni(ConfigPath);
            _iface = getInterface(1, configPointer);
        }
        finally
        {
            if (configPointer != IntPtr.Zero)
                Marshal.FreeHGlobal(configPointer);
        }

        if (_iface == IntPtr.Zero)
            throw new InvalidOperationException(
                "getMessageBusInterfaceWithConfig(1, " + (ConfigPath is null ? "null" : $"\"{ConfigPath}\"") +
                ") returned null; the MessageBus client could not be created.");

        IntPtr vtable = Marshal.ReadIntPtr(_iface);
        if (vtable == IntPtr.Zero)
            throw new InvalidOperationException("NvMessageBus returned an interface without a vtable.");

        _postMessage = Marshal.GetDelegateForFunctionPointer<PostMessageFn>(Slot(vtable, SlotPostMessage));
        _addObserver = Marshal.GetDelegateForFunctionPointer<AddObserverFn>(Slot(vtable, SlotAddObserver));
        _removeObserver = Marshal.GetDelegateForFunctionPointer<RemoveObserverFn>(Slot(vtable, SlotRemoveObserver));
        _isJoined = Marshal.GetDelegateForFunctionPointer<IsJoinedFn>(Slot(vtable, SlotIsJoined));

        // Observer object: [0] = vtable pointer. Vtable: slot 0 = callback (only
        // slot the DLL calls for v1); remaining entries repeat it as a safeguard.
        IntPtr callback = Marshal.GetFunctionPointerForDelegate(CallbackThunk);
        _observerVtable = Marshal.AllocHGlobal(IntPtr.Size * 4);
        for (var i = 0; i < 4; i++)
            Marshal.WriteIntPtr(_observerVtable, i * IntPtr.Size, callback);
        _observerObject = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(_observerObject, 0, _observerVtable);

        _systemUtf8 = ToUtf8Pointer(System);
        _moduleUtf8 = ToUtf8Pointer(Module);

        Registry[_observerObject] = this;
        _addObserver(_iface, _observerObject, _systemUtf8, _moduleUtf8);
    }

    private static IntPtr Slot(IntPtr vtable, int slot)
        => Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);

    private static IntPtr ToUtf8Pointer(string value)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        IntPtr pointer = Marshal.AllocHGlobal(utf8.Length + 1);
        Marshal.Copy(utf8, 0, pointer, utf8.Length);
        Marshal.WriteByte(pointer, utf8.Length, 0);
        return pointer;
    }

    private static void OnNativeMessage(IntPtr self, IntPtr data, nuint length)
    {
        // Never let an exception cross the native callback boundary.
        try
        {
            if (!Registry.TryGetValue(self, out MessageBusClient? client))
                return;
            if (data == IntPtr.Zero || length == 0 || length > MaxPayloadBytes)
            {
                client.RaiseReceiveFailed($"ignored payload with invalid length {length}");
                return;
            }

            var raw = new byte[(int)length];
            Marshal.Copy(data, raw, 0, raw.Length);

            BusMessage message;
            try
            {
                message = BusMessage.Decode(raw);
            }
            catch (Exception ex)
            {
                client.RaiseReceiveFailed("decode failed: " + ex.Message);
                return;
            }

            try
            {
                client.MessageReceived?.Invoke(message, raw);
            }
            catch
            {
                // Subscriber faults must not unwind into the MessageBus worker thread.
            }
        }
        catch
        {
            // Swallow everything: the DLL calls this slot from its own worker thread.
        }
    }

    private void RaiseReceiveFailed(string reason)
    {
        try
        {
            ReceiveFailed?.Invoke(reason);
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_iface != IntPtr.Zero)
        {
            try
            {
                _removeObserver?.Invoke(_iface, _observerObject);
            }
            catch
            {
            }

            try
            {
                _release?.Invoke(_iface);
            }
            catch
            {
            }
        }

        if (_observerObject != IntPtr.Zero)
            Registry.TryRemove(_observerObject, out _);

        Free(ref _observerObject);
        Free(ref _observerVtable);
        Free(ref _systemUtf8);
        Free(ref _moduleUtf8);
        _iface = IntPtr.Zero;
        _postMessage = null;
        _addObserver = null;
        _removeObserver = null;
        _isJoined = null;
        _release = null;

        if (_library != IntPtr.Zero)
        {
            try
            {
                NativeLibrary.Free(_library);
            }
            catch
            {
            }

            _library = IntPtr.Zero;
        }
    }

    private static void Free(ref IntPtr pointer)
    {
        if (pointer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(pointer);
            pointer = IntPtr.Zero;
        }
    }
}
