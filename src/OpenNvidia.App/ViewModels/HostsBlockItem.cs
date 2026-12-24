namespace OpenNvidia.App.ViewModels;

/// <summary>One toggleable NVIDIA telemetry domain in the Options hosts blocker.</summary>
public sealed class HostsBlockItem : ObservableObject
{
    private readonly Func<string, bool, bool> _apply;
    private bool _isBlocked;
    private bool _canBlock;

    public HostsBlockItem(
        string domain,
        bool isBlocked,
        bool canBlock,
        string infoText,
        Func<string, bool, bool> apply)
    {
        Domain = domain;
        _isBlocked = isBlocked;
        _canBlock = canBlock;
        InfoText = infoText;
        _apply = apply;
    }

    public string Domain { get; }

    /// <summary>Role/impact description shown by the per-domain (i) info popup.</summary>
    public string InfoText { get; }

    /// <summary>False for driver-check domains while automatic driver checks are enabled.</summary>
    public bool CanBlock
    {
        get => _canBlock;
        private set => Set(ref _canBlock, value);
    }

    public bool IsBlocked
    {
        get => _isBlocked;
        set
        {
            if (_isBlocked == value)
                return;
            if (!_canBlock)
            {
                OnPropertyChanged();
                return;
            }

            bool previous = _isBlocked;
            _isBlocked = value;
            if (!_apply(Domain, value))
                _isBlocked = previous;
            OnPropertyChanged();
        }
    }

    /// <summary>Updates the checkbox state and availability together (used by batch/driver-check updates).</summary>
    public void SetState(bool isBlocked, bool canBlock)
    {
        _isBlocked = isBlocked;
        _canBlock = canBlock;
        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(CanBlock));
    }
}
