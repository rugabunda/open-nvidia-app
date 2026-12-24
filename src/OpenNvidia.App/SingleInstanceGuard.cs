using System.IO;

namespace OpenNvidia.App;

/// <summary>
/// Per-session single-instance guard backed by a named mutex plus an activation
/// event. A second launch signals the running instance to restore its window and
/// exits; elevated restarts pass --replace so the new process waits for the old
/// instance to release the mutex during shutdown.
/// </summary>
internal sealed class SingleInstanceGuard : IDisposable
{
    private const string MutexName = @"Local\OpenNvidiaApp.SingleInstance";
    private const string ActivateEventName = @"Local\OpenNvidiaApp.SingleInstance.Activate";

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private Thread? _watcher;
    private volatile bool _disposed;
    private bool _ownsMutex;

    /// <summary>Raised on the watcher thread when another launch asks to show the window.</summary>
    public event Action? ActivationRequested;

    /// <summary>
    /// Acquires the single-instance mutex, waiting up to <paramref name="wait"/>
    /// before giving up. On failure, signals the running instance's activation
    /// event so it restores its hidden window.
    /// </summary>
    public bool TryAcquire(TimeSpan wait)
    {
        try
        {
            _mutex = new Mutex(false, MutexName, out _);
            bool acquired;
            try
            {
                acquired = _mutex.WaitOne(wait);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                SignalExistingInstance();
                Dispose();
                return false;
            }

            _ownsMutex = true;
            _activateEvent = new EventWaitHandle(
                false, EventResetMode.AutoReset, ActivateEventName, out _);
            _watcher = new Thread(WatchActivation)
            {
                IsBackground = true,
                Name = "OpenNvidiaApp single-instance activation",
            };
            _watcher.Start();
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            // Could not establish the guard; avoid silently launching a second
            // process that would compete for the NvCamera channel.
            SignalExistingInstance();
            Dispose();
            return false;
        }
    }

    private void WatchActivation()
    {
        while (!_disposed)
        {
            try
            {
                if (!_activateEvent!.WaitOne(250))
                    continue;
                if (_disposed)
                    return;
                ActivationRequested?.Invoke();
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch
            {
                // Watcher failures must never terminate the app.
            }
        }
    }

    private static void SignalExistingInstance()
    {
        try
        {
            using EventWaitHandle existing = EventWaitHandle.OpenExisting(ActivateEventName);
            existing.Set();
        }
        catch
        {
            // The existing instance may be shutting down or inaccessible.
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            _activateEvent?.Set();
            _watcher?.Join(500);
        }
        catch
        {
            // Best-effort shutdown.
        }

        _activateEvent?.Dispose();
        _activateEvent = null;
        _watcher = null;
        if (_mutex is not null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch
                {
                    // Mutex already released or not owned.
                }
            }

            _mutex.Dispose();
            _mutex = null;
            _ownsMutex = false;
        }
    }
}
