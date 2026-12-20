using OpenNvidia.Core.Programs;

namespace OpenNvidia.App.ViewModels;

/// <summary>
/// One installed program that the driver has a profile for (Games tab).
/// </summary>
public sealed class GameListItem : ObservableObject, IProfileTarget
{
    private bool _isHidden;

    public GameListItem(InstalledProgram program)
    {
        Program = program;
    }

    public InstalledProgram Program { get; }

    public string Title => Program.Title;
    public string Subtitle => Program.Subtitle;
    public string ProfileName => Program.ProfileName;
    public string ExeName => Program.ExeName;
    public string? Path => Program.Path;
    public bool IsStrongMatch => Program.IsStrongMatch;

    public bool IsHidden
    {
        get => _isHidden;
        set => Set(ref _isHidden, value);
    }
}
