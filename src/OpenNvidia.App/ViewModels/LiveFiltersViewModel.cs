using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using OpenNvidia.App.Theming;
using OpenNvidia.Core.NvCamera;

namespace OpenNvidia.App.ViewModels;

/// <summary>
/// Drives the running game's live NvCamera filter stack over MessageBus /
/// AnselIpc: connect as <c>Ansel:NvCameraControl</c>, open the Mods-only
/// session, read the catalogue and stack, push slider and boolean changes, and
/// insert/remove/reset filters. Nothing here writes DRS profiles.
/// </summary>
/// <remarks>
/// AnselIpc has no request ids (responses are matched FIFO by response field),
/// so every single request on the session goes through <see cref="_sessionGate"/>.
/// High-level mutations (connect, disconnect, add, remove, reset) additionally
/// serialize through <see cref="_opsGate"/>. All public members are meant to be
/// called from the UI thread; failures are reported through <see cref="StatusText"/>.
/// </remarks>
public sealed class LiveFiltersViewModel : ObservableObject
{
    private const string DefaultStatus =
        "Not connected. Start a game with its NVIDIA NvCamera/overlay IPC active, then connect.";

    private readonly SemaphoreSlim _opsGate = new(1, 1);
    private readonly SemaphoreSlim _sessionGate = new(1, 1);

    private NvCameraSession? _session;
    private bool _isConnected;
    private bool _isBusy;
    private string _statusText = DefaultStatus;
    private LiveFilterChoice? _selectedAddFilter;
    private int _stackGeneration;
    private bool _previewSelected = ThemeManager.PreviewSelectedFilter;
    private bool _claimNvCamera = ThemeManager.ClaimNvCamera;
    private bool _suppressPreview;
    private bool _previewWorkerRunning;
    private bool _previewPending;
    private int? _previewStackIndex;

    private readonly Dictionary<string, Dictionary<int, CachedControlValue>> _savedControlValues =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly record struct CachedControlValue(bool IsBoolean, float FloatValue, bool BoolValue);

    /// <summary>Filter catalogue reported by the game (GetFilterList).</summary>
    public ObservableCollection<LiveFilterChoice> AvailableFilters { get; } = new();

    /// <summary>Filters currently stacked in the game, rebuilt whenever the stack changes.</summary>
    public ObservableCollection<LiveStackFilter> Stack { get; } = new();

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (!Set(ref _isConnected, value))
                return;
            RaiseConnectionState();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value))
                return;
            OnPropertyChanged(nameof(IsNotBusy));
            RaiseCommandStates();
        }
    }

    public bool IsNotBusy => !_isBusy;

    /// <summary>Friendly connection / operation message, including failures.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public LiveFilterChoice? SelectedAddFilter
    {
        get => _selectedAddFilter;
        set
        {
            if (!Set(ref _selectedAddFilter, value))
                return;
            OnPropertyChanged(nameof(CanAddFilter));
            if (_previewSelected && IsConnected && !_suppressPreview)
                QueuePreview();
        }
    }

    /// <summary>
    /// When checked, connecting automatically stops the official NVIDIA Overlay
    /// hosts and claims <c>Ansel:NvCameraControl</c> inside the respawn window
    /// instead of failing with the close-the-overlay hint. Persisted in
    /// gui-settings.json.
    /// </summary>
    public bool ClaimNvCamera
    {
        get => _claimNvCamera;
        set
        {
            if (!Set(ref _claimNvCamera, value))
                return;
            ThemeManager.SetClaimNvCamera(value);
        }
    }

    /// <summary>Tooltip text for the Claim NvCamera checkbox and its info button.</summary>
    public const string ClaimTooltipText =
        "Claim NvCamera automatically closes NVIDIA Overlay and claims live filter control. " +
        "No more prompts while this is on; the overlay returns on disconnect.";

    /// <summary>
    /// When checked, picking a filter from the catalogue immediately enables it
    /// in the game as a live preview (the previous preview item is replaced) at
    /// the settings last used for that filter, without pressing Add filter.
    /// Persisted in gui-settings.json.
    /// </summary>
    public bool PreviewSelected
    {
        get => _previewSelected;
        set
        {
            if (!Set(ref _previewSelected, value))
                return;
            ThemeManager.SetPreviewSelectedFilter(value);
            if (value)
            {
                if (IsConnected && !IsBusy)
                    QueuePreview();
            }
            else
            {
                _previewStackIndex = null;
            }
        }
    }

    /// <summary>True while a session or an in-flight connect exists (used when the window closes).</summary>
    public bool HasActiveSession => _session is not null || IsConnected || IsBusy;

    public bool CanConnect => !IsBusy && !IsConnected;
    public bool CanDisconnect => !IsBusy && IsConnected;

    /// <summary>Single toggle label: Enable while disconnected, Disable while connected.</summary>
    public string LiveToggleText => IsConnected ? "Disable" : "Enable";

    /// <summary>The toggle is usable whenever the VM is not busy (connect when off, disconnect when on).</summary>
    public bool CanToggleLiveFilters => !IsBusy;
    public bool CanChooseFilter => IsConnected && !IsBusy && AvailableFilters.Count > 0;
    public bool CanAddFilter => CanChooseFilter && SelectedAddFilter is not null;
    public bool CanEditStack => IsConnected && !IsBusy;

    public Visibility EmptyStackVisibility => Stack.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public string EmptyStackText => !IsConnected
        ? "Connect while the game is running to read and edit its live filter stack."
        : Stack.Count == 0
            ? "No filters are stacked in the game. Pick a filter above and add it."
            : string.Empty;

    /// <summary>
    /// Connects to the game's NvCamera peer, opens the Mods-only session, reads
    /// the filter catalogue and the current stack, and builds editable controls.
    /// Never throws: failures reset the state and land in <see cref="StatusText"/>.
    /// </summary>
    public async Task ConnectAsync()
    {
        if (!await _opsGate.WaitAsync(0))
            return;

        try
        {
            if (IsConnected)
                return;

            IsBusy = true;
            StatusText = "Connecting to the in-game NvCamera peer...";
            NvCameraSession? session = null;
            bool claimAttempted = false;

            try
            {
                await _sessionGate.WaitAsync();
                try
                {
                    try
                    {
                        // The MessageBus join blocks while it waits for the broadcaster; keep the UI thread free.
                        session = await Task.Run(() => NvCameraSession.Connect());
                    }
                    catch (TimeoutException) when (ClaimNvCamera && NvCameraOverlayClaim.HasRunningOverlay())
                    {
                        claimAttempted = true;
                        StatusText = "NVIDIA Overlay is using NvCamera - closing it and claiming live filter control...";
                        session = await NvCameraOverlayClaim.StopOverlayAndConnectAsync();
                    }

                    await session.EnableModsSessionAsync();
                    IReadOnlyList<(string Id, string Name)> filterList = await session.GetFilterListAsync();
                    IReadOnlyList<string> stackIds = await session.GetStackInfoAsync();

                    var choices = new List<LiveFilterChoice>(filterList.Count);
                    foreach (var (id, name) in filterList)
                    {
                        if (string.IsNullOrWhiteSpace(id))
                            continue;
                        choices.Add(new LiveFilterChoice(id, name));
                    }

                    int generation = _stackGeneration + 1;
                    var items = new List<LiveStackFilter>();
                    for (int i = 0; i < stackIds.Count; i++)
                    {
                        string id = stackIds[i];
                        if (IsNoneFilter(id))
                            continue;
                        items.Add(await ReadStackFilterAsync(session, choices, id, i, generation));
                    }

                    _session = session;
                    session = null;

                    AvailableFilters.Clear();
                    foreach (LiveFilterChoice choice in choices)
                        AvailableFilters.Add(choice);
                    _suppressPreview = true;
                    try
                    {
                        SelectedAddFilter = AvailableFilters.FirstOrDefault();
                    }
                    finally
                    {
                        _suppressPreview = false;
                    }

                    _previewStackIndex = null;

                    IsConnected = true;
                    ReplaceStack(items, generation);

                    var version = _session.IpcVersion;
                    string text = $"Connected · IPC {version.Major}.{version.Minor}.{version.Patch} · {AvailableFilters.Count} filters available";
                    if (Stack.Count > 0)
                        text += $" · {Stack.Count} in stack";
                    StatusText = text;
                }
                finally
                {
                    _sessionGate.Release();
                }
            }
            catch (Exception ex)
            {
                try
                {
                    session?.Dispose();
                }
                catch
                {
                    // Best-effort cleanup of a half-open session.
                }

                ClearState();
                StatusText = claimAttempted && ex is TimeoutException
                    ? "Connect failed: NVIDIA Overlay was closed to claim NvCamera, but the game's NvCamera peer did not answer. Make sure the game is running, then try again."
                    : DescribeConnectFailure(ex);
            }
            finally
            {
                IsBusy = false;
            }
        }
        finally
        {
            _opsGate.Release();
        }
    }

    /// <summary>
    /// Best-effort DisableSessionAsync, then disposes the session and clears
    /// state so a later <see cref="ConnectAsync"/> starts fresh. Never throws.
    /// </summary>
    public async Task DisconnectAsync()
    {
        await _opsGate.WaitAsync();
        try
        {
            if (_session is null && !IsConnected)
                return;

            IsBusy = true;
            StatusText = "Disconnecting...";
            string? disableError = null;

            await _sessionGate.WaitAsync();
            try
            {
                NvCameraSession? session = _session;
                _session = null;
                if (session is not null)
                {
                    try
                    {
                        if (session.IsConnected)
                            await session.DisableSessionAsync();
                    }
                    catch (Exception ex)
                    {
                        disableError = DescribeFailure(ex);
                    }
                    finally
                    {
                        try
                        {
                            session.Dispose();
                        }
                        catch
                        {
                            // Disposing a dead bus client is best-effort.
                        }
                    }
                }
            }
            finally
            {
                _sessionGate.Release();
            }

            ClearState();
            StatusText = disableError is null
                ? "Disconnected."
                : $"Disconnected (the game did not acknowledge the disable request: {disableError}).";
        }
        finally
        {
            IsBusy = false;
            _opsGate.Release();
        }
    }

    /// <summary>
    /// Adds <see cref="SelectedAddFilter"/> at the current active filter count
    /// (the 0-based stack index the official overlay passes to SetFilter), then
    /// re-reads the stack and rebuilds the controls.
    /// </summary>
    public async Task AddSelectedFilterAsync()
    {
        if (!await _opsGate.WaitAsync(0))
            return;

        try
        {
            if (!IsConnected || IsBusy || _session is null)
                return;

            LiveFilterChoice? choice = SelectedAddFilter;
            if (choice is null)
            {
                StatusText = "Pick a filter to add first.";
                return;
            }

            IsBusy = true;
            await _sessionGate.WaitAsync();
            try
            {
                NvCameraSession? session = _session;
                if (session is null || !IsConnected)
                    return;

                int nextIndex = Stack.Count;
                StatusText = $"Adding {choice.Name} at stack index {nextIndex}...";

                int status;
                try
                {
                    // Verified live against Cyberpunk 2077: SetFilterRequest with stackIdx = active filter count
                    // (0 for an empty stack) returns status 1 and makes GetStackInfo report the new filter at that index.
                    // InsertFilterRequest / a 1-based index returns status 7 (kInvalidRequest).
                    status = await session.SetFilterAsync(choice.Id, nextIndex);
                }
                catch (Exception ex)
                {
                    StatusText = $"Add filter failed: {DescribeFailure(ex)}.";
                    return;
                }

                if (status != NvCameraSession.StatusOk)
                {
                    StatusText = $"Add filter failed: the game returned status {status}.";
                    return;
                }

                try
                {
                    await RefreshStackCoreAsync(session, AvailableFilters.ToList());
                }
                catch (Exception ex)
                {
                    StatusText = $"Added {choice.DisplayName} at stack index {nextIndex}, but refreshing the stack failed: {DescribeFailure(ex)}.";
                    return;
                }

                _previewStackIndex = null;
                StatusText = $"Added {choice.DisplayName} at stack index {nextIndex}.";
            }
            finally
            {
                _sessionGate.Release();
                IsBusy = false;
            }
        }
        finally
        {
            _opsGate.Release();
        }
    }

    /// <summary>Removes a stacked filter and rebuilds the remaining stack.</summary>
    public async Task RemoveFilterAsync(LiveStackFilter? filter)
    {
        if (filter is null || !await _opsGate.WaitAsync(0))
            return;

        try
        {
            if (!IsConnected || IsBusy || _session is null)
                return;

            IsBusy = true;
            await _sessionGate.WaitAsync();
            try
            {
                NvCameraSession? session = _session;
                if (session is null || !IsConnected)
                    return;

                StatusText = $"Removing {filter.DisplayName}...";
                int status;
                try
                {
                    status = await session.RemoveFilterAsync(filter.StackIndex);
                }
                catch (Exception ex)
                {
                    StatusText = $"Remove {filter.DisplayName} failed: {DescribeFailure(ex)}.";
                    return;
                }

                if (status != NvCameraSession.StatusOk)
                {
                    StatusText = $"Remove {filter.DisplayName} failed: the game returned status {status}.";
                    return;
                }

                try
                {
                    await RefreshStackCoreAsync(session, AvailableFilters.ToList());
                }
                catch (Exception ex)
                {
                    StatusText = $"Removed {filter.DisplayName}, but refreshing the stack failed: {DescribeFailure(ex)}.";
                    return;
                }

                if (_previewStackIndex == filter.StackIndex)
                    _previewStackIndex = null;
                StatusText = $"Removed {filter.DisplayName} from the stack.";
            }
            finally
            {
                _sessionGate.Release();
                IsBusy = false;
            }
        }
        finally
        {
            _opsGate.Release();
        }
    }

    /// <summary>Resets one stacked filter to driver defaults and re-reads its values.</summary>
    public async Task ResetFilterAsync(LiveStackFilter? filter)
    {
        if (filter is null || !await _opsGate.WaitAsync(0))
            return;

        try
        {
            if (!IsConnected || IsBusy || _session is null)
                return;

            IsBusy = true;
            await _sessionGate.WaitAsync();
            try
            {
                NvCameraSession? session = _session;
                if (session is null || !IsConnected)
                    return;

                StatusText = $"Resetting {filter.DisplayName}...";
                int status;
                try
                {
                    status = await session.ResetFilterValuesAsync(filter.StackIndex);
                }
                catch (Exception ex)
                {
                    StatusText = $"Reset {filter.DisplayName} failed: {DescribeFailure(ex)}.";
                    return;
                }

                if (status != NvCameraSession.StatusOk)
                {
                    StatusText = $"Reset {filter.DisplayName} failed: the game returned status {status}.";
                    return;
                }

                try
                {
                    await RefreshStackCoreAsync(session, AvailableFilters.ToList());
                }
                catch (Exception ex)
                {
                    StatusText = $"Reset {filter.DisplayName}, but refreshing the stack failed: {DescribeFailure(ex)}.";
                    return;
                }

                StatusText = $"Reset {filter.DisplayName} to its default values.";
            }
            finally
            {
                _sessionGate.Release();
                IsBusy = false;
            }
        }
        finally
        {
            _opsGate.Release();
        }
    }

    /// <summary>Pushes one debounced slider value as raw normalised float(s).</summary>
    internal async Task PushSliderAsync(LiveFilterControl control, double uiValue)
    {
        try
        {
            if (!IsConnected || control.Generation != _stackGeneration)
                return;

            float raw = control.ToRawValue(uiValue);
            string formatted = control.FormatValue(uiValue);

            await _sessionGate.WaitAsync();
            try
            {
                NvCameraSession? session = _session;
                if (session is null || !IsConnected || control.Generation != _stackGeneration)
                    return;

                int status = await session.SetFilterAttributeFloatAsync(
                    control.FilterId, control.StackIndex, control.ControlId, new[] { raw });
                if (status != NvCameraSession.StatusOk)
                {
                    StatusText = $"Could not set {control.DisplayName} on {control.FilterDisplayName}: the game returned status {status}.";
                    return;
                }

                CacheValue(control.FilterId, control.ControlId, new CachedControlValue(false, raw, false));
                StatusText = $"{control.FilterDisplayName} · {control.DisplayName}: {formatted}";
            }
            finally
            {
                _sessionGate.Release();
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Could not set {control.DisplayName} on {control.FilterDisplayName}: {DescribeFailure(ex)}.";
        }
    }

    /// <summary>Pushes one boolean toggle (serialized per control, so the latest toggle wins).</summary>
    internal async Task PushBoolAsync(LiveFilterControl control, bool value)
    {
        try
        {
            if (!IsConnected || control.Generation != _stackGeneration)
                return;

            await _sessionGate.WaitAsync();
            try
            {
                NvCameraSession? session = _session;
                if (session is null || !IsConnected || control.Generation != _stackGeneration)
                    return;

                int status = await session.SetFilterAttributeBoolAsync(
                    control.FilterId, control.StackIndex, control.ControlId, new[] { value });
                if (status != NvCameraSession.StatusOk)
                {
                    StatusText = $"Could not set {control.DisplayName} on {control.FilterDisplayName}: the game returned status {status}.";
                    return;
                }

                CacheValue(control.FilterId, control.ControlId, new CachedControlValue(true, 0f, value));
                StatusText = $"{control.FilterDisplayName} · {control.DisplayName}: {(value ? "On" : "Off")}";
            }
            finally
            {
                _sessionGate.Release();
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Could not set {control.DisplayName} on {control.FilterDisplayName}: {DescribeFailure(ex)}.";
        }
    }

    /// <summary>
    /// Last-resort synchronous dispose for process exit: releases the MessageBus
    /// identity without waiting for a DisableSession reply.
    /// </summary>
    public void DisposeSession()
    {
        NvCameraSession? session = _session;
        _session = null;
        _isConnected = false;
        _stackGeneration++;
        try
        {
            session?.Dispose();
        }
        catch
        {
            // Process exit path; never throw.
        }
    }

    /// <summary>Records an unexpected handler failure in the section status instead of crashing the UI.</summary>
    public void ReportFailure(string action, Exception ex)
        => StatusText = $"{action} failed: {DescribeFailure(ex)}.";

    private async Task RefreshStackCoreAsync(NvCameraSession session, IReadOnlyList<LiveFilterChoice> catalogue)
    {
        IReadOnlyList<string> stackIds = await session.GetStackInfoAsync();
        int generation = _stackGeneration + 1;
        var items = new List<LiveStackFilter>();
        for (int i = 0; i < stackIds.Count; i++)
        {
            string id = stackIds[i];
            if (IsNoneFilter(id))
                continue;
            items.Add(await ReadStackFilterAsync(session, catalogue, id, i, generation));
        }

        ReplaceStack(items, generation);
    }

    private async Task<LiveStackFilter> ReadStackFilterAsync(
        NvCameraSession session,
        IReadOnlyList<LiveFilterChoice> catalogue,
        string stackEntryId,
        int stackIndex,
        int generation)
    {
        AnselIpc.AnselFilterProperties info = await session.GetFilterInfoAsync(stackIndex);
        string filterId = string.IsNullOrWhiteSpace(info.FilterId) ? stackEntryId : info.FilterId;
        string shaderFileName = Path.GetFileName(filterId);

        string? catalogueName = null;
        foreach (LiveFilterChoice entry in catalogue)
        {
            if (string.Equals(entry.Id, filterId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(entry.ShaderFileName, shaderFileName, StringComparison.OrdinalIgnoreCase))
            {
                catalogueName = entry.Name;
                break;
            }
        }

        string displayName = FirstNonEmpty(
            info.FilterDisplayNameEnglish,
            info.FilterDisplayName,
            catalogueName,
            Path.GetFileNameWithoutExtension(filterId),
            filterId);

        var controls = new List<LiveFilterControl>(info.Controls.Count);
        foreach (AnselIpc.AnselControlInfo controlInfo in info.Controls)
        {
            LiveFilterControl? control = LiveFilterControl.Create(
                this, displayName, filterId, stackIndex, generation, controlInfo);
            if (control is not null)
                controls.Add(control);
        }

        CacheControlValues(filterId, info);
        return new LiveStackFilter(stackIndex, filterId, displayName, controls);
    }

    private void ReplaceStack(IReadOnlyList<LiveStackFilter> items, int generation)
    {
        _stackGeneration = generation;
        Stack.Clear();
        foreach (LiveStackFilter item in items)
            Stack.Add(item);
        OnPropertyChanged(nameof(EmptyStackVisibility));
        OnPropertyChanged(nameof(EmptyStackText));
    }

    private void ClearState()
    {
        _session = null;
        _stackGeneration++;
        _previewStackIndex = null;
        Stack.Clear();
        AvailableFilters.Clear();
        SelectedAddFilter = null;
        IsConnected = false;
        OnPropertyChanged(nameof(EmptyStackVisibility));
        OnPropertyChanged(nameof(EmptyStackText));
        RaiseCommandStates();
    }

    private void RaiseConnectionState()
    {
        OnPropertyChanged(nameof(HasActiveSession));
        RaiseCommandStates();
        OnPropertyChanged(nameof(EmptyStackVisibility));
        OnPropertyChanged(nameof(EmptyStackText));
    }

    private void RaiseCommandStates()
    {
        OnPropertyChanged(nameof(CanConnect));
        OnPropertyChanged(nameof(CanDisconnect));
        OnPropertyChanged(nameof(CanToggleLiveFilters));
        OnPropertyChanged(nameof(LiveToggleText));
        OnPropertyChanged(nameof(CanChooseFilter));
        OnPropertyChanged(nameof(CanAddFilter));
        OnPropertyChanged(nameof(CanEditStack));
    }

    /// <summary>
    /// Raised after a manual Enable/Disable toggle with the resulting connected
    /// state. Window-close disconnects do not raise it, so the remembered
    /// per-game state survives app restarts while a game keeps running.
    /// </summary>
    public event Action<bool>? ConnectionToggled;

    /// <summary>Enable (connect) when disconnected, Disable (disconnect) when connected.</summary>
    public async Task ToggleConnectionAsync()
    {
        if (IsConnected)
            await DisconnectAsync();
        else
            await ConnectAsync();

        try
        {
            ConnectionToggled?.Invoke(IsConnected);
        }
        catch
        {
            // Subscriber faults must not surface as toggle failures.
        }
    }

    private void CacheControlValues(string filterId, AnselIpc.AnselFilterProperties info)
    {
        if (string.IsNullOrWhiteSpace(filterId))
            return;
        foreach (AnselIpc.AnselControlInfo controlInfo in info.Controls)
        {
            if (controlInfo.FloatValues.Count > 0)
                CacheValue(filterId, controlInfo.ControlId, new CachedControlValue(false, controlInfo.FloatValues[0].Current, false));
            else if (controlInfo.BoolValues.Count > 0)
                CacheValue(filterId, controlInfo.ControlId, new CachedControlValue(true, 0f, controlInfo.BoolValues[0].Current));
        }
    }

    private void CacheValue(string filterId, int controlId, CachedControlValue value)
    {
        if (string.IsNullOrWhiteSpace(filterId))
            return;
        if (!_savedControlValues.TryGetValue(filterId, out Dictionary<int, CachedControlValue>? map))
        {
            map = new Dictionary<int, CachedControlValue>();
            _savedControlValues[filterId] = map;
        }

        map[controlId] = value;
    }

    private void QueuePreview()
    {
        _previewPending = true;
        if (_previewWorkerRunning)
            return;
        _previewWorkerRunning = true;
        _ = PreviewWorkerAsync();
    }

    private async Task PreviewWorkerAsync()
    {
        try
        {
            while (_previewPending)
            {
                _previewPending = false;
                await _opsGate.WaitAsync();
                try
                {
                    await PreviewSelectedCoreAsync();
                }
                finally
                {
                    _opsGate.Release();
                }
            }
        }
        finally
        {
            _previewWorkerRunning = false;
            if (_previewPending)
                QueuePreview();
        }
    }

    /// <summary>
    /// Enables the catalogue's selected filter in the game as a live preview
    /// (append at the active count like Add filter), replacing a previously
    /// preview-added filter, then re-applies the filter's last used control
    /// values when they are known.
    /// </summary>
    private async Task PreviewSelectedCoreAsync()
    {
        if (!IsConnected || IsBusy || _session is null || !PreviewSelected)
            return;
        LiveFilterChoice? choice = SelectedAddFilter;
        if (choice is null)
            return;

        // Deliberately not toggling IsBusy here: that flips CanChooseFilter false and
        // disables the catalogue ComboBox mid-preview, which closes its dropdown and
        // drops keyboard focus so arrow keys cannot continue through the list. The
        // ops/session gates already serialize preview work against other mutations.
        await _sessionGate.WaitAsync();
        try
        {
            NvCameraSession? session = _session;
            if (session is null || !IsConnected)
                return;

            LiveStackFilter? existing = Stack.FirstOrDefault(item =>
                string.Equals(item.FilterId, choice.Id, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.IsPreview = true;
                _previewStackIndex = existing.StackIndex;
                StatusText = $"{choice.DisplayName} is already in the stack.";
                return;
            }

            if (_previewStackIndex is int previousIndex)
            {
                LiveStackFilter? previous = Stack.FirstOrDefault(item => item.StackIndex == previousIndex && item.IsPreview);
                _previewStackIndex = null;
                if (previous is not null)
                {
                    StatusText = $"Replacing preview {previous.DisplayName}...";
                    int removeStatus = await session.RemoveFilterAsync(previous.StackIndex);
                    if (removeStatus != NvCameraSession.StatusOk)
                    {
                        StatusText = $"Preview failed: could not remove the previous preview (status {removeStatus}).";
                        return;
                    }

                    await RefreshStackCoreAsync(session, AvailableFilters.ToList());
                }
            }

            int nextIndex = Stack.Count;
            StatusText = $"Previewing {choice.Name}...";
            int status = await session.SetFilterAsync(choice.Id, nextIndex);
            if (status != NvCameraSession.StatusOk)
            {
                StatusText = $"Preview failed: the game returned status {status}.";
                return;
            }

            await RefreshStackCoreAsync(session, AvailableFilters.ToList());

            bool appliedSaved = false;
            if (_savedControlValues.TryGetValue(choice.Id, out Dictionary<int, CachedControlValue>? saved) && saved.Count > 0)
            {
                LiveStackFilter? added = Stack.FirstOrDefault(item => item.StackIndex == nextIndex);
                if (added is not null)
                {
                    foreach (LiveFilterControl control in added.Controls)
                    {
                        if (!saved.TryGetValue(control.ControlId, out CachedControlValue value))
                            continue;
                        int setStatus = value.IsBoolean
                            ? await session.SetFilterAttributeBoolAsync(added.FilterId, nextIndex, control.ControlId, new[] { value.BoolValue })
                            : await session.SetFilterAttributeFloatAsync(added.FilterId, nextIndex, control.ControlId, new[] { value.FloatValue });
                        if (setStatus == NvCameraSession.StatusOk)
                            appliedSaved = true;
                    }

                    if (appliedSaved)
                        await RefreshStackCoreAsync(session, AvailableFilters.ToList());
                }
            }

            LiveStackFilter? previewItem = Stack.FirstOrDefault(item => item.StackIndex == nextIndex);
            if (previewItem is not null)
                previewItem.IsPreview = true;
            _previewStackIndex = previewItem is not null ? nextIndex : null;
            StatusText = appliedSaved
                ? $"Previewing {choice.DisplayName} with saved settings."
                : $"Previewing {choice.DisplayName}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Preview failed: {DescribeFailure(ex)}.";
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    private static bool IsNoneFilter(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return true;
        string trimmed = id.Trim();
        return string.Equals(trimmed, "None", StringComparison.OrdinalIgnoreCase)
               || string.Equals(Path.GetFileNameWithoutExtension(trimmed), "None", StringComparison.OrdinalIgnoreCase);
    }

    private static string DescribeConnectFailure(Exception ex) => ex switch
    {
        TimeoutException =>
            "Connect failed: the game's NvCamera peer did not answer. If the official NVIDIA overlay is running, " +
            "it holds the Ansel:NvCameraControl address — close the overlay or check Claim NvCamera.",
        FileNotFoundException =>
            "Connect failed: NvMessageBus.dll was not found. Install the NVIDIA App/driver components that provide " +
            "the MessageBus library, then try again.",
        DllNotFoundException or BadImageFormatException =>
            "Connect failed: the NVIDIA MessageBus library could not be loaded. Check the NVIDIA App/driver installation.",
        NvCameraException => $"Connect failed: {ex.Message.TrimEnd('.')}.",
        _ => $"Connect failed: {ex.Message.TrimEnd('.')}.",
    };

    private static string DescribeFailure(Exception ex) => ex switch
    {
        TimeoutException => "the game's NvCamera peer did not answer (it may have exited or left the session)",
        ObjectDisposedException => "the live session was closed; reconnect",
        FileNotFoundException => "NvMessageBus.dll was not found",
        _ => ex.Message.TrimEnd('.'),
    };

    private static string FirstNonEmpty(params string?[] candidates)
    {
        foreach (string? candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
                return candidate.Trim();
        }

        return string.Empty;
    }
}
