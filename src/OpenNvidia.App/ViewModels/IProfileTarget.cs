namespace OpenNvidia.App.ViewModels;

/// <summary>
/// Anything the detail pane can edit: a game, a driver profile or the global profile.
/// </summary>
public interface IProfileTarget
{
    string Title { get; }
    string Subtitle { get; }
    string ProfileName { get; }
}
