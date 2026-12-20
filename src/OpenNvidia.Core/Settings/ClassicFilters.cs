namespace OpenNvidia.Core.Settings;

/// <summary>
/// The 18 classic (shader) filters, as offered by the NVIDIA Overlay.
/// Identity is the shader basename; display names are the English UI names
/// (the store keeps localized names, the overlay renders from its own
/// strings). Authored from the harvested control map in
/// references/NvFilterStudio/docs/FORMAT.md.
/// </summary>
public static class ClassicFilters
{
    public sealed record Info(string Shader, string DisplayName);

    public static IReadOnlyList<Info> All { get; } = new[]
    {
        new Info("Adjustments.fx", "Brightness/Contrast"),
        new Info("BeautifyDOF.fx", "Auto Depth of Field"),
        new Info("BlacknWhite.fx", "Black and White"),
        new Info("Color.fx", "Color"),
        new Info("Colorblind.fx", "Color Blind Mode"),
        new Info("DOF.fx", "Depth of Field"),
        new Info("Details.fx", "Details"),
        new Info("Letterbox.fx", "Letterbox"),
        new Info("NightMode.fx", "Night Mode"),
        new Info("NvNewSharpen.fx", "Sharpen+"),
        new Info("NvTiltShift.fx", "Tilt-Shift"),
        new Info("NvVignette.fx", "Vignette"),
        new Info("OldFilm.fx", "Old Film"),
        new Info("Painterly.fx", "Painterly"),
        new Info("Sharpen.fx", "Sharpen"),
        new Info("SpecialFX.fx", "Special FX"),
        new Info("Splitscreen.fx", "Splitscreen"),
        new Info("Watercolor.fx", "Watercolor"),
    };
}
