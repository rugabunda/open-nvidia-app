using OpenNvidia.Core.Settings;

namespace OpenNvidia.App.ViewModels;

/// <summary>One selectable raw value (or the synthetic "Use global" entry) in a setting's editor.</summary>
public sealed record SettingValueOption(uint? Raw, string Label, bool IsUseGlobal = false)
{
    public override string ToString() => Label;
}

/// <summary>
/// One editable row of the driver-settings table (NVIDIA Profile Inspector
/// style): the stored value is the baseline, the editor holds the pending value,
/// and <see cref="IsDirty"/> drives the apply button. A pending value of
/// <c>null</c> means "use the global profile's value" — applying deletes the
/// explicit entry, exactly like the NVIDIA App's "Use global" option.
/// </summary>
public sealed class SettingRow : ObservableObject
{
    private uint? _editRaw;
    private string _editText;
    private bool _invalid;

    public SettingRow(DriverSettingRow row, bool isGlobalTarget)
    {
        Row = row;
        IsGlobalTarget = isGlobalTarget;
        HexId = row.HexId;
        Name = row.Name;
        Detail = row.Detail;
        BaseState = row.State;
        IsEditable = row.IsEditable;
        IsLegacy = CuratedSettings.IsLegacy(row);

        var merged = row.IsEditable && !SettingLabels.IsNumeric(row)
            ? SettingLabels.OptionRaws(row)
            : Array.Empty<uint>();
        UseOptions = merged.Count is > 0 and <= 40;

        var options = new List<SettingValueOption>();
        if (row.IsEditable && !isGlobalTarget)
            options.Add(new SettingValueOption(null, $"Use global - {SettingLabels.Format(row, GlobalRaw)}", IsUseGlobal: true));

        if (UseOptions)
        {
            foreach (var raw in merged)
                options.Add(new SettingValueOption(raw, SettingLabels.Format(row, raw)));
        }

        Options = options;

        _editRaw = row.IsExplicit || isGlobalTarget ? row.EffectiveRaw : null;
        _editText = SettingValueText.Format(row.EffectiveRaw);
    }

    public DriverSettingRow Row { get; }
    public uint Id => Row.Id;

    public bool IsGlobalTarget { get; }

    public string HexId { get; }
    public string Name { get; }
    public string Detail { get; }
    public string BaseState { get; }

    /// <summary>True for DWORD settings the driver allows writing.</summary>
    public bool IsEditable { get; }

    /// <summary>True for curated rows the NVIDIA App groups under "Legacy".</summary>
    public bool IsLegacy { get; }

    /// <summary>The value a non-explicit row inherits (global/base profile).</summary>
    public uint GlobalRaw => Row.PredefinedRaw ?? OriginalRaw;

    /// <summary>True when the pending edit is "use global" (delete the explicit value).</summary>
    public bool IsUseGlobalSelected => _editRaw is null && !IsGlobalTarget;

    /// <summary>True when this row may fall back to the global profile's value.</summary>
    public bool CanUseGlobal => IsEditable && !IsGlobalTarget;

    /// <summary>True when the option list fits a combo box (known or short driver list).</summary>
    public bool UseOptions { get; }

    public IReadOnlyList<SettingValueOption> Options { get; }

    public uint OriginalRaw => Row.EffectiveRaw;

    /// <summary>How the row's current value renders (labels + "Global -" prefix).</summary>
    public string Value => SettingLabels.DisplayValue(Row, IsGlobalTarget);

    /// <summary>Pending value as edited through a combo box; null means "use global".</summary>
    public uint? EditRaw
    {
        get => _editRaw;
        set
        {
            if (!Set(ref _editRaw, value))
                return;

            if (value is { } raw)
            {
                _editText = SettingValueText.Format(raw);
                OnPropertyChanged(nameof(EditText));
            }

            OnPropertyChanged(nameof(SelectedOption));
            OnPropertyChanged(nameof(IsUseGlobalSelected));
            RaiseEdit();
        }
    }

    /// <summary>
    /// The selected combo item. Bound by object (not value) because a null
    /// SelectedValue is indistinguishable from "no selection" in WPF, which
    /// blanked every combo after the first re-evaluation.
    /// </summary>
    public SettingValueOption? SelectedOption
    {
        get => Options.FirstOrDefault(option => Equals(option.Raw, _editRaw));
        set
        {
            if (value is not null)
                EditRaw = value.Raw;
        }
    }

    /// <summary>Pending value as edited through a text box (hex or decimal).</summary>
    public string EditText
    {
        get => _editText;
        set
        {
            if (!Set(ref _editText, value))
                return;

            if (SettingValueText.TryParse(value, out var raw))
            {
                _editRaw = raw;
                Invalid = false;
                OnPropertyChanged(nameof(EditRaw));
                OnPropertyChanged(nameof(IsUseGlobalSelected));
            }
            else
            {
                Invalid = true;
            }

            RaiseEdit();
        }
    }

    public bool Invalid
    {
        get => _invalid;
        private set => Set(ref _invalid, value);
    }

    public bool IsDirty => IsEditable && !Invalid && (
        _editRaw is null
            ? Row.IsExplicit && !IsGlobalTarget
            : _editRaw.Value != OriginalRaw);

    public bool IsChangedFromDefault
    {
        get
        {
            var pending = _editRaw ?? GlobalRaw;
            return Row.DefaultRaw is { } driverDefault ? pending != driverDefault : Row.DiffersFromDefault;
        }
    }

    public string DisplayState => IsDirty ? "changed" : BaseState;

    /// <summary>Stored value is explicit and differs from the driver default.</summary>
    public bool IsModifiedApplied => Row.IsExplicit && Row.DiffersFromDefault;

    /// <summary>Modified either pending (unapplied) or already applied.</summary>
    public bool IsModifiedOrPending => IsDirty || IsModifiedApplied;

    /// <summary>Green undo arrow shows while a change is pending.</summary>
    public bool ShowUndoButton => IsDirty;

    /// <summary>Logo button shows for an applied modification; clicking reverts it.</summary>
    public bool ShowResetButton => !IsDirty && IsModifiedApplied && IsEditable;

    public void ResetToDefault() => EditRaw = Row.DefaultRaw ?? OriginalRaw;

    public void UseGlobal() => EditRaw = null;

    public void UndoChange() => EditRaw = Row.IsExplicit || IsGlobalTarget ? OriginalRaw : null;

    private void RaiseEdit()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(IsChangedFromDefault));
        OnPropertyChanged(nameof(DisplayState));
        OnPropertyChanged(nameof(IsModifiedApplied));
        OnPropertyChanged(nameof(IsModifiedOrPending));
        OnPropertyChanged(nameof(ShowUndoButton));
        OnPropertyChanged(nameof(ShowResetButton));
    }
}
