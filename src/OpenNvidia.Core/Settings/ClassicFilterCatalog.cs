namespace OpenNvidia.Core.Settings;

/// <summary>How a filter control is presented and stored.</summary>
public enum FilterControlType
{
    /// <summary>A numeric slider with bounds, a step and a raw &lt;-&gt; UI mapping.</summary>
    Slider,

    /// <summary>An on/off toggle stored as a JSON boolean with no numeric fields.</summary>
    Boolean,
}

/// <summary>Value type a classic filter control stores.</summary>
public enum FilterDataType
{
    /// <summary>Floating-point slider.</summary>
    Float,

    /// <summary>Integer slider; raw and UI scales are identical.</summary>
    Int,

    /// <summary>Boolean toggle.</summary>
    Bool,
}

/// <summary>Store spellings for the catalog enums.</summary>
public static class FilterStoreText
{
    /// <summary>The <c>controlType</c> string the store uses.</summary>
    public static string ToStoreString(this FilterControlType type) => type switch
    {
        FilterControlType.Slider => "slider",
        FilterControlType.Boolean => "boolean",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    /// <summary>The <c>dataType</c> string the store uses.</summary>
    public static string ToStoreString(this FilterDataType type) => type switch
    {
        FilterDataType.Float => "float",
        FilterDataType.Int => "int",
        FilterDataType.Bool => "bool",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}

/// <summary>
/// Metadata for one control of a classic Freestyle filter.
/// </summary>
/// <remarks>
/// Boolean controls have no bounds, step or default in the overlay's store
/// (<c>FORMAT.md</c>: "carries none of the numeric fields", "no recorded
/// default"). Those fields are therefore modelled as <see langword="null"/>
/// rather than filled with guessed numbers. <see cref="InitialBoolValue"/> is
/// the starting state observed in the reference harvest; it is only used when
/// authoring a new entry and is never a reset target.
/// </remarks>
public sealed record ClassicFilterControl
{
    /// <summary>Control id, unique within its filter; stable identity is (shader, id).</summary>
    public required int Id { get; init; }

    /// <summary>English label written into the entry's <c>displayName</c>.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Store <c>dataType</c> (float, int or bool).</summary>
    public required FilterDataType DataType { get; init; }

    /// <summary>Store <c>controlType</c> (slider or boolean).</summary>
    public required FilterControlType ControlType { get; init; }

    /// <summary>Lowest raw value (<c>minValue</c>); null on booleans.</summary>
    public double? MinValue { get; init; }

    /// <summary>Highest raw value (<c>maxValue</c>); null on booleans.</summary>
    public double? MaxValue { get; init; }

    /// <summary>Raw step (<c>stepSize</c>); null on booleans.</summary>
    public double? StepSize { get; init; }

    /// <summary>Lowest UI value (<c>uiMinValue</c>); null on booleans.</summary>
    public double? UiMinValue { get; init; }

    /// <summary>Highest UI value (<c>uiMaxValue</c>); null on booleans.</summary>
    public double? UiMaxValue { get; init; }

    /// <summary>UI slider step (<c>uiStepSize</c>); null on booleans.</summary>
    public double? UiStepSize { get; init; }

    /// <summary>Recorded default in UI units (<c>defaultValue</c>); null on booleans.</summary>
    public double? DefaultValue { get; init; }

    /// <summary>
    /// Initial on/off state used when authoring a new boolean control; null on
    /// sliders. Not a recorded default — the store records none for booleans.
    /// </summary>
    public bool? InitialBoolValue { get; init; }

    /// <summary>Display unit observed in the store (<c>measureUnit</c>), cosmetic.</summary>
    public string MeasureUnit { get; init; } = string.Empty;

    /// <summary>Index into <c>currentValueArray</c>; 0 for every observed control.</summary>
    public int Dimension { get; init; }

    /// <summary>True for an on/off toggle.</summary>
    public bool IsBoolean => ControlType == FilterControlType.Boolean;
}

/// <summary>One of the 18 classic Freestyle filters and its controls.</summary>
public sealed record ClassicFilterDefinition
{
    /// <summary>Shader basename, e.g. <c>Details.fx</c>; the stable filter identity.</summary>
    public required string Shader { get; init; }

    /// <summary>English UI display name written into a new filter entry's <c>name</c>.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Controls in declaration order (ids are contiguous from 0).</summary>
    public required IReadOnlyList<ClassicFilterControl> Controls { get; init; }

    /// <summary>Gets a control by id, or null when the id is not part of this filter.</summary>
    public ClassicFilterControl? FindControl(int id) => Controls.FirstOrDefault(control => control.Id == id);

    /// <summary>Friendly name, so UI controls never print the whole record.</summary>
    public override string ToString() => DisplayName;
}

/// <summary>
/// The catalog of all 18 classic (shader) filters the NVIDIA Overlay offers,
/// with the per-control metadata needed to author a complete store entry.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sources and attribution.</b> Shaders, control ids, display names and
/// types come from the control map in
/// <c>references/NvFilterStudio/docs/FORMAT.md</c> (lines 128–154). Bounds,
/// steps, defaults, units and the observed initial boolean states come from
/// NvFilterStudio's harvested seed catalogue
/// (<c>references/NvFilterStudio/src/NvFilterStudio.Core/Catalogue/filter-catalogue.seed.json</c>,
/// loaded by <c>Catalogue/FilterCatalogue.cs</c> and interpreted by
/// <c>Model/ControlEntry.cs</c>). NvFilterStudio is MIT-licensed
/// (https://github.com/6uhrmittag/NvFilterStudio); its licence text stays at
/// <c>references/NvFilterStudio/LICENSE</c>. Only metadata facts are restated
/// here — no NVIDIA assets, shaders or store data are vendored.
/// </para>
/// <para>
/// <b>FORMAT.md reconciliation.</b> Lines 156–158 of FORMAT.md say the control
/// ids of Letterbox, NightMode, SpecialFX, Watercolor, Painterly and
/// Splitscreen "have not been mapped". That sentence is stale: it contradicts
/// the same document's control map (lines 128–147), its own tally at line 151
/// ("Eighteen filters, 73 controls, harvested by adding every filter the
/// overlay offers into one slot and reading the store back") and the seed
/// catalogue, which carries all 18 filters and 73 controls with real bounds.
/// This catalog follows the control map + seed. Nothing in the 18 filters is
/// left unknown; the only deliberately absent values are the numeric fields of
/// boolean controls, which the store does not record.
/// </para>
/// <para>
/// <b>Caveats.</b> The display names in FORMAT.md/NvFilterStudio are English
/// translations of the German labels seen on the harvest machine, not strings
/// taken from an English NVIDIA App; the overlay renders whatever
/// <c>displayName</c>/<c>name</c> an entry carries, so they are safe to write.
/// When editing an existing store entry the control's stored metadata is
/// authoritative (the overlay does not re-derive it), so the editor reads
/// bounds from the entry, not from this catalog.
/// </para>
/// </remarks>
public static class ClassicFilterCatalog
{
    /// <summary>Number of classic filters (the 18 non-RTX Overlay filters).</summary>
    public const int FilterCount = 18;

    /// <summary>Total controls across all 18 filters, per FORMAT.md.</summary>
    public const int ControlCount = 73;

    /// <summary>
    /// Maximum filters in one slot's stack. The overlay's add-filter list is
    /// disabled once the stack holds every filter type it offers, and duplicate
    /// types are never allowed, so the cap equals the catalog size (18).
    /// </summary>
    public const int MaxFiltersPerStack = FilterCount;

    /// <summary>All 18 filters, in the order used by <see cref="ClassicFilters.All"/>.</summary>
    public static IReadOnlyList<ClassicFilterDefinition> All { get; } = Build();

    /// <summary>
    /// Looks up a filter by shader basename or full <c>.fx</c> path
    /// (case-insensitive), or returns null when it is not one of the 18.
    /// </summary>
    public static ClassicFilterDefinition? Find(string shaderOrPath)
    {
        if (string.IsNullOrWhiteSpace(shaderOrPath))
            return null;

        var name = Path.GetFileName(shaderOrPath.Trim());
        return All.FirstOrDefault(filter => string.Equals(filter.Shader, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Gets a filter by shader basename or full <c>.fx</c> path.
    /// </summary>
    /// <exception cref="ClassicFilterException">Not one of the 18 classic filters.</exception>
    public static ClassicFilterDefinition Get(string shaderOrPath) =>
        Find(shaderOrPath) ?? throw new ClassicFilterException($"Unknown classic filter '{shaderOrPath}'.");

    // --- authoring helpers -------------------------------------------------

    private static ClassicFilterControl Slider(
        int id,
        string displayName,
        double minValue,
        double maxValue,
        double stepSize,
        double uiMinValue,
        double uiMaxValue,
        double uiStepSize,
        double defaultValue,
        string measureUnit = "%") => new()
        {
            Id = id,
            DisplayName = displayName,
            DataType = FilterDataType.Float,
            ControlType = FilterControlType.Slider,
            MinValue = minValue,
            MaxValue = maxValue,
            StepSize = stepSize,
            UiMinValue = uiMinValue,
            UiMaxValue = uiMaxValue,
            UiStepSize = uiStepSize,
            DefaultValue = defaultValue,
            MeasureUnit = measureUnit,
        };

    private static ClassicFilterControl IntSlider(int id, string displayName, int min, int max, int defaultValue) => new()
    {
        Id = id,
        DisplayName = displayName,
        DataType = FilterDataType.Int,
        ControlType = FilterControlType.Slider,
        MinValue = min,
        MaxValue = max,
        StepSize = 1,
        UiMinValue = min,
        UiMaxValue = max,
        UiStepSize = 1,
        DefaultValue = defaultValue,
        MeasureUnit = string.Empty,
    };

    private static ClassicFilterControl Toggle(int id, string displayName, bool initialValue) => new()
    {
        Id = id,
        DisplayName = displayName,
        DataType = FilterDataType.Bool,
        ControlType = FilterControlType.Boolean,
        InitialBoolValue = initialValue,
    };

    private static IReadOnlyList<ClassicFilterDefinition> Build() =>
    [
        new ClassicFilterDefinition
        {
            Shader = "Adjustments.fx",
            DisplayName = "Brightness/Contrast",
            Controls =
            [
                Slider(0, "Exposure", -1, 1, 0.02, -100, 100, 2, 10),
                Slider(1, "Contrast", -1, 1, 0.02, -100, 100, 2, 15),
                Slider(2, "Highlights", -1, 1, 0.02, -100, 100, 2, 30),
                Slider(3, "Shadows", -1, 1, 0.02, -100, 100, 2, -10),
                Slider(4, "Gamma", -1, 1, 0.02, -100, 100, 2, 0),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "BeautifyDOF.fx",
            DisplayName = "Auto Depth of Field",
            Controls =
            [
                Slider(0, "Speed", 0.05, 1, 0.01, 5, 100, 1, 50),
                Slider(1, "Intensity", 0, 1, 0.01, 0, 100, 1, 50),
                Toggle(2, "InvertZAxis", true),
                Toggle(3, "InvertYAxis", false),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "BlacknWhite.fx",
            DisplayName = "Black and White",
            Controls =
            [
                Slider(0, "Intensity", 0, 1, 0.01, 0, 100, 1, 100),
                Toggle(1, "EnableDepth", false),
                Slider(2, "EdgeDistance", 0, 1, 0.01, 0, 100, 1, 50),
                Toggle(3, "InvertZAxis", true),
                Toggle(4, "InvertYAxis", false),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Color.fx",
            DisplayName = "Color",
            Controls =
            [
                Slider(0, "TintColor", 0, 1, 0.01, 0, 100, 1, 20),
                Slider(1, "TintIntensity", 0, 1, 0.01, 0, 100, 1, 30),
                Slider(2, "Temperature", -1, 1, 0.02, -100, 100, 2, 0, "#"),
                Slider(3, "Vibrance", -1, 1, 0.02, -100, 100, 2, 0, "#"),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Colorblind.fx",
            DisplayName = "Color Blind Mode",
            Controls =
            [
                Slider(0, "Protanopia", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(1, "Deuteranopia", 0, 1, 0.01, 0, 100, 1, 100),
                Slider(2, "Tritanopia", 0, 1, 0.01, 0, 100, 1, 0),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "DOF.fx",
            DisplayName = "Depth of Field",
            Controls =
            [
                Slider(0, "FocusDepth", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(1, "FarBlurCurve", 0, 1, 0.01, 0, 100, 1, 15),
                Slider(2, "NearBlurCurve", 0, 1, 0.01, 0, 100, 1, 85),
                Slider(3, "BlurRadius", 0, 1, 0.01, 0, 100, 1, 50),
                Toggle(4, "InvertZAxis", true),
                Toggle(5, "InvertYAxis", false),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Details.fx",
            DisplayName = "Details",
            Controls =
            [
                Slider(0, "Sharpen", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(1, "Clarity", -1, 1, 0.02, -100, 100, 2, 70),
                Slider(2, "HDRToning", -1, 1, 0.02, -100, 100, 2, 60),
                Slider(3, "Bloom", 0, 1, 0.01, 0, 100, 1, 15),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Letterbox.fx",
            DisplayName = "Letterbox",
            Controls =
            [
                IntSlider(0, "HorizontalScale", 1, 30, 21),
                IntSlider(1, "VerticalScale", 1, 30, 9),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "NightMode.fx",
            DisplayName = "Night Mode",
            Controls =
            [
                Slider(0, "Intensity", 0, 1, 0.01, 0, 100, 1, 30),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "NvNewSharpen.fx",
            DisplayName = "Sharpen+",
            Controls =
            [
                Slider(0, "Intensity", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(1, "TextureDetail", -1, 1, 0.02, -100, 100, 2, 0),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "NvTiltShift.fx",
            DisplayName = "Tilt-Shift",
            Controls =
            [
                Slider(0, "Axis", 0, 180, 1, 0, 180, 1, 0, ""),
                Slider(1, "BlurSize", 0, 30, 0.3, 0, 100, 1, 50),
                Slider(2, "BlurCurve", 0, 10, 0.1, 0, 100, 1, 20),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "NvVignette.fx",
            DisplayName = "Vignette",
            Controls =
            [
                Slider(0, "Intensity", 0, 1, 0.01, 0, 100, 1, 50),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "OldFilm.fx",
            DisplayName = "Old Film",
            Controls =
            [
                Slider(0, "Gamma", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(1, "Exposure", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(2, "Contrast", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(3, "VignetteStrength", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(4, "FilterStrength", 0, 1, 0.01, 0, 100, 1, 100),
                Slider(5, "GrimeStrength", 0, 1, 0.01, 0, 100, 1, 100),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Painterly.fx",
            DisplayName = "Painterly",
            Controls =
            [
                IntSlider(0, "Iterations", 1, 8, 3),
                IntSlider(1, "SampleDirections", 4, 8, 6),
                IntSlider(2, "Radius", 1, 10, 5),
                Slider(3, "EdgeSharpness", 0, 1, 0.01, 0, 100, 1, 50),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Sharpen.fx",
            DisplayName = "Sharpen",
            Controls =
            [
                Slider(0, "Intensity", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(1, "IgnoreFilmGrain", 0, 1, 0.01, 0, 100, 1, 15),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "SpecialFX.fx",
            DisplayName = "Special FX",
            Controls =
            [
                Slider(0, "Retro", 0, 1, 0.01, 0, 100, 1, 50),
                Slider(1, "Sketch", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(2, "Halftone", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(3, "Sepia", 0, 1, 0.01, 0, 100, 1, 0),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Splitscreen.fx",
            DisplayName = "Splitscreen",
            Controls =
            [
                Toggle(0, "SplitAndCompare", false),
                Slider(1, "Position", -0.22, 1.22, 0.01, 0, 100, 1, 50),
                Slider(2, "Rotation", -180, 180, 1.01, -180, 180, 1, 0, "°"),
                Slider(3, "DividerWidth", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(4, "DividerColor", 0, 1, 0.01, 0, 100, 1, 0),
                Toggle(5, "GradientFade", false),
                Slider(6, "Zoom", 0.5, 1, 0.01, 50, 100, 1, 100),
            ],
        },
        new ClassicFilterDefinition
        {
            Shader = "Watercolor.fx",
            DisplayName = "Watercolor",
            Controls =
            [
                Slider(0, "Gamma", -1, 1, 0.02, -100, 100, 2, 0),
                Slider(1, "Exposure", -1, 1, 0.02, -100, 100, 2, 0),
                Slider(2, "Contrast", -1, 1, 0.02, -100, 100, 2, 0),
                Slider(3, "Saturation", -1, 1, 0.02, -100, 100, 2, 0),
                Slider(4, "TintIntensity", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(5, "PencilIntensity", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(6, "PencilBlur", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(7, "PencilSoftness", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(8, "ColorDetail", 0, 1, 0.01, 0, 100, 1, 0),
                Slider(9, "ColorBlur", 0, 1, 0.01, 0, 100, 1, 0),
            ],
        },
    ];
}
