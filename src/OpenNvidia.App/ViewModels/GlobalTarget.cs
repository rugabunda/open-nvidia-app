namespace OpenNvidia.App.ViewModels;

/// <summary>
/// The driver-wide profile behind the Global tab.
/// </summary>
public sealed class GlobalTarget : IProfileTarget
{
    public string Title => "Global Settings";
    public string Subtitle => "Driver-wide defaults for every program without its own profile.";
    public string ProfileName => "global";
}
