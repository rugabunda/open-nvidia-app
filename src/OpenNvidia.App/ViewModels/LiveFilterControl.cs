using System.Globalization;
using System.Windows;
using OpenNvidia.Core.NvCamera;

namespace OpenNvidia.App.ViewModels;

/// <summary>Which editor a live NvCamera filter control uses.</summary>
public enum LiveControlKind
{
    Slider,
    Boolean,
}

/// <summary>
/// One control of a filter in the game's live NvCamera stack. Sliders hold
/// UI-range values and convert them to the raw normalised float AnselIpc
/// expects; booleans hold the <c>Current</c> flag. Initial values are written
/// to the backing fields, so building the model never sends SetFilterAttribute.
/// Slider edits are debounced and pushed one at a time per control, latest value
/// wins.
/// </summary>
public sealed class LiveFilterControl : ObservableObject
{
    /// <summary>Quiet period that coalesces rapid slider drags per control.</summary>
    public const int SliderDebounceMilliseconds = 80;

    private readonly LiveFiltersViewModel _owner;
    private readonly SemaphoreSlim _pushGate = new(1, 1);
    private CancellationTokenSource? _sliderDebounce;
    private CancellationTokenSource? _boolDebounce;
    private bool _sliderPending;
    private double _pendingSliderUi;
    private bool _boolPending;
    private bool _pendingBool;
    private bool _armed;
    private double _uiValue;
    private bool _isChecked;

    private LiveFilterControl(
        LiveFiltersViewModel owner,
        string filterDisplayName,
        string filterId,
        int stackIndex,
        int generation,
        AnselIpc.AnselControlInfo info,
        LiveControlKind kind)
    {
        _owner = owner;
        FilterDisplayName = filterDisplayName;
        FilterId = filterId;
        StackIndex = stackIndex;
        Generation = generation;
        Kind = kind;
        ControlId = info.ControlId;
        DisplayName = FirstNonEmpty(info.DisplayNameEnglish, info.DisplayName, $"Control {info.ControlId}");
        ToolTip = string.IsNullOrWhiteSpace(info.Tooltip) ? null : info.Tooltip.Trim();
        Unit = string.IsNullOrWhiteSpace(info.MeasurementUnit) ? null : info.MeasurementUnit.Trim();
    }

    /// <summary>Display name of the owning stacked filter (for status lines).</summary>
    public string FilterDisplayName { get; }

    /// <summary>Full filter id sent with SetFilterAttribute requests.</summary>
    public string FilterId { get; }

    /// <summary>Stack slot the owning filter occupies.</summary>
    public int StackIndex { get; }

    /// <summary>Stack generation this control was built against; stale controls never push.</summary>
    internal int Generation { get; }

    public int ControlId { get; }
    public string DisplayName { get; }
    public string? ToolTip { get; }
    public string? Unit { get; }
    public LiveControlKind Kind { get; }

    public bool IsSlider => Kind == LiveControlKind.Slider;
    public bool IsBoolean => Kind == LiveControlKind.Boolean;
    public Visibility SliderVisibility => IsSlider ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BooleanVisibility => IsBoolean ? Visibility.Visible : Visibility.Collapsed;

    // Slider metadata: UI slider range plus the raw normalised protocol range.
    public double MinimumUi { get; private set; }
    public double MaximumUi { get; private set; }
    public double SmallChange { get; private set; }
    public double LargeChange { get; private set; }
    public double DefaultUiValue { get; private set; }
    public int Decimals { get; private set; }
    public double RawMinimum { get; private set; }
    public double RawMaximum { get; private set; }
    public double RawDefault { get; private set; }
    public double RawStepSize { get; private set; }

    /// <summary>
    /// Slider value in UI units. Edits are ignored until <see cref="Arm"/> runs
    /// (slider Loaded), so WPF's default-range coercion during binding setup can
    /// never push a value to the game.
    /// </summary>
    public double UiValue
    {
        get => _uiValue;
        set
        {
            if (!IsSlider || !_armed)
                return;
            if (!Set(ref _uiValue, value))
                return;
            OnPropertyChanged(nameof(FormattedValue));
            QueueSliderPush(value);
        }
    }

    /// <summary>Current slider value formatted with the driver's precision and unit.</summary>
    public string FormattedValue => FormatValue(_uiValue);

    /// <summary>Boolean control state; edits push SetFilterAttribute (bool) immediately.</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (!Set(ref _isChecked, value))
                return;
            if (IsBoolean)
                QueueBoolPush(value);
        }
    }

    /// <summary>Builds the right control for <paramref name="info"/>, or null when its values are unusable.</summary>
    internal static LiveFilterControl? Create(
        LiveFiltersViewModel owner,
        string filterDisplayName,
        string filterId,
        int stackIndex,
        int generation,
        AnselIpc.AnselControlInfo info)
    {
        if (info.ControlType == AnselIpc.ControlTypeSlider)
            return info.FloatValues.Count > 0
                ? ForSlider(owner, filterDisplayName, filterId, stackIndex, generation, info, info.FloatValues[0])
                : null;

        if (info.ControlType == AnselIpc.ControlTypeBoolean)
            return info.BoolValues.Count > 0
                ? ForBoolean(owner, filterDisplayName, filterId, stackIndex, generation, info, info.BoolValues[0])
                : null;

        // Unknown/absent ControlType: infer from the value lists only when unambiguous.
        if (info.FloatValues.Count > 0 && info.BoolValues.Count == 0)
            return ForSlider(owner, filterDisplayName, filterId, stackIndex, generation, info, info.FloatValues[0]);
        if (info.BoolValues.Count > 0 && info.FloatValues.Count == 0)
            return ForBoolean(owner, filterDisplayName, filterId, stackIndex, generation, info, info.BoolValues[0]);
        return null;
    }

    private static LiveFilterControl ForSlider(
        LiveFiltersViewModel owner,
        string filterDisplayName,
        string filterId,
        int stackIndex,
        int generation,
        AnselIpc.AnselControlInfo info,
        AnselIpc.AnselFloatValue value)
    {
        double rawMin = double.IsFinite(value.Minimum) ? value.Minimum : 0;
        double rawMax = double.IsFinite(value.Maximum) ? value.Maximum : rawMin;
        double rawDefault = double.IsFinite(value.Default) ? value.Default : rawMin;
        double rawStep = double.IsFinite(value.StepSize) ? value.StepSize : 0;

        double minUi = double.IsFinite(info.MinValueUi) ? info.MinValueUi : 0;
        double maxUi = double.IsFinite(info.MaxValueUi) ? info.MaxValueUi : minUi + 1;
        if (!(maxUi > minUi))
            maxUi = minUi + 1;

        var control = new LiveFilterControl(
            owner, filterDisplayName, filterId, stackIndex, generation, info, LiveControlKind.Slider)
        {
            RawMinimum = rawMin,
            RawMaximum = rawMax,
            RawDefault = rawDefault,
            RawStepSize = rawStep,
            MinimumUi = minUi,
            MaximumUi = maxUi,
        };

        double uiRange = maxUi - minUi;
        double rawRange = rawMax - rawMin;

        // Map the raw normalised StepSize into UI units when it is sensible; then
        // the driver's optional StepSizeUi; finally fall back to (max - min) / 100.
        double uiStep = 0;
        if (rawStep > 0 && rawRange > 0 && rawStep <= rawRange)
            uiStep = rawStep / rawRange * uiRange;
        if (!(uiStep > 0) && value.StepSizeUi is { } stepUi && double.IsFinite(stepUi) && stepUi > 0)
            uiStep = stepUi;
        if (!(uiStep > 0) || !double.IsFinite(uiStep))
            uiStep = uiRange / 100.0;
        if (!(uiStep > 0) || !double.IsFinite(uiStep))
            uiStep = 1.0;

        control.SmallChange = uiStep;
        control.LargeChange = Math.Max(uiStep, Math.Min(uiRange, uiStep * 10));
        control.Decimals = Math.Max(Math.Clamp(info.UiPrecision, 0, 4), DecimalsForStep(uiStep));

        double current = double.IsFinite(value.Current) ? value.Current : rawDefault;
        control.DefaultUiValue = control.ToUiValue(rawDefault);
        control._uiValue = control.ToUiValue(current);
        return control;
    }

    private static LiveFilterControl ForBoolean(
        LiveFiltersViewModel owner,
        string filterDisplayName,
        string filterId,
        int stackIndex,
        int generation,
        AnselIpc.AnselControlInfo info,
        AnselIpc.AnselBoolValue value)
    {
        var control = new LiveFilterControl(
            owner, filterDisplayName, filterId, stackIndex, generation, info, LiveControlKind.Boolean)
        {
            MinimumUi = 0,
            MaximumUi = 1,
            SmallChange = 1,
            LargeChange = 1,
        };
        control._isChecked = value.Current;
        return control;
    }

    /// <summary>
    /// Called from the slider's Loaded handler: enables pushing and re-emits the
    /// initial UI value so the control settles on the driver's Current value.
    /// </summary>
    public void Arm()
    {
        if (_armed || !IsSlider)
            return;
        _armed = true;
        OnPropertyChanged(nameof(UiValue));
        OnPropertyChanged(nameof(FormattedValue));
    }

    /// <summary>Formats a UI value with this control's precision and unit.</summary>
    public string FormatValue(double uiValue)
    {
        double value = double.IsFinite(uiValue) ? uiValue : 0;
        string text = value.ToString("F" + Decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture);
        if (string.IsNullOrEmpty(Unit))
            return text;
        return Unit.StartsWith("%", StringComparison.Ordinal) ? text + Unit : text + " " + Unit;
    }

    /// <summary>Maps a raw normalised float to the UI slider range (clamped).</summary>
    public double ToUiValue(double raw)
    {
        double rawRange = RawMaximum - RawMinimum;
        double uiRange = MaximumUi - MinimumUi;
        if (!(rawRange > 0) || !(uiRange > 0))
            return MinimumUi;
        double t = Math.Clamp((raw - RawMinimum) / rawRange, 0.0, 1.0);
        return MinimumUi + t * uiRange;
    }

    /// <summary>
    /// Maps a UI slider value to the raw normalised float:
    /// <c>raw = Minimum + (ui - MinValueUi) / (MaxValueUi - MinValueUi) * (Maximum - Minimum)</c>,
    /// snapped to <see cref="RawStepSize"/> when that step is positive and fits in
    /// the raw range, then clamped. Zero ranges are guarded.
    /// </summary>
    public float ToRawValue(double uiValue)
    {
        double rawRange = RawMaximum - RawMinimum;
        double uiRange = MaximumUi - MinimumUi;
        if (!(rawRange > 0))
            return (float)RawMinimum;
        if (!(uiRange > 0))
            return (float)(uiValue >= MaximumUi ? RawMaximum : RawMinimum);

        double clamped = Math.Clamp(double.IsFinite(uiValue) ? uiValue : MinimumUi, MinimumUi, MaximumUi);
        double raw = RawMinimum + (clamped - MinimumUi) / uiRange * rawRange;

        double step = RawStepSize;
        if (double.IsFinite(step) && step > 0 && step <= rawRange)
        {
            double snapped = RawMinimum + Math.Round((raw - RawMinimum) / step, MidpointRounding.AwayFromZero) * step;
            raw = snapped;
        }

        double lo = Math.Min(RawMinimum, RawMaximum);
        double hi = Math.Max(RawMinimum, RawMaximum);
        return (float)Math.Clamp(raw, lo, hi);
    }

    private void QueueSliderPush(double uiValue)
    {
        _pendingSliderUi = uiValue;
        _sliderPending = true;
        _sliderDebounce?.Cancel();
        var cts = new CancellationTokenSource();
        _sliderDebounce = cts;
        _ = RunSliderPushAsync(cts.Token);
    }

    private async Task RunSliderPushAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(SliderDebounceMilliseconds, token);
            if (token.IsCancellationRequested)
                return;

            await _pushGate.WaitAsync();
            try
            {
                if (token.IsCancellationRequested || !_sliderPending)
                    return;
                _sliderPending = false;
                await _owner.PushSliderAsync(this, _pendingSliderUi);
            }
            finally
            {
                _pushGate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // A newer drag superseded this debounce; the newer push carries the latest value.
        }
        catch (Exception)
        {
            // PushSliderAsync reports its own failures; a debounced push must never crash the UI.
        }
    }

    private void QueueBoolPush(bool value)
    {
        _pendingBool = value;
        _boolPending = true;
        _boolDebounce?.Cancel();
        var cts = new CancellationTokenSource();
        _boolDebounce = cts;
        _ = RunBoolPushAsync(cts.Token);
    }

    private async Task RunBoolPushAsync(CancellationToken token)
    {
        try
        {
            await _pushGate.WaitAsync();
            try
            {
                if (token.IsCancellationRequested || !_boolPending)
                    return;
                _boolPending = false;
                await _owner.PushBoolAsync(this, _pendingBool);
            }
            finally
            {
                _pushGate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer toggle.
        }
        catch (Exception)
        {
            // PushBoolAsync reports its own failures; a toggle must never crash the UI.
        }
    }

    private static int DecimalsForStep(double step)
    {
        if (!(step > 0) || step >= 1)
            return 0;
        for (int d = 1; d <= 4; d++)
        {
            double scaled = step * Math.Pow(10, d);
            if (Math.Abs(scaled - Math.Round(scaled)) < 1e-6)
                return d;
        }

        return 4;
    }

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
