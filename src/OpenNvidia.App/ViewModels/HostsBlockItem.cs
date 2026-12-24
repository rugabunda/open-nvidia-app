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
        Func<string, bool, bool> apply)
    {
        Domain = domain;
        _isBlocked = isBlocked;
        _canBlock = canBlock;
        _apply = apply;
    }

    public string Domain { get; }

    /// <summary>False for driver-lookup domains while automatic driver checks are enabled.</summary>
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
            if (_apply(Domain, value))
                _isBlocked = value;
            // Always notify so a rejected/failed toggle snaps the checkbox back.
            OnPropertyChanged();
        }
    }

    /// <summary>Updates the checkbox state and availability together (used when driver checks toggle).</summary>
    public void SetState(bool isBlocked, bool canBlock)
    {
        _isBlocked = isBlocked;
        _canBlock = canBlock;
        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(CanBlock));
    }
}
