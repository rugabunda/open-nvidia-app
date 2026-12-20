namespace OpenNvidia.App.ViewModels;

public sealed class ProfileListItem : IProfileTarget
{
    public ProfileListItem(string name, bool isPredefined, uint applicationCount, uint settingCount)
    {
        Name = name;
        IsPredefined = isPredefined;
        ApplicationCount = applicationCount;
        SettingCount = settingCount;
    }

    public string Name { get; }
    public bool IsPredefined { get; }
    public uint ApplicationCount { get; }
    public uint SettingCount { get; }

    public string Title => Name;
    public string ProfileName => Name;

    public string Subtitle =>
        $"{(IsPredefined ? "predefined" : "custom")} · {ApplicationCount} app(s) · {SettingCount} setting(s)";
}
