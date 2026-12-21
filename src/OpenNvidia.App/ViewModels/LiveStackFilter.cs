using System.IO;
using System.Windows;

namespace OpenNvidia.App.ViewModels;

/// <summary>One active filter in the game's live NvCamera stack, with its editable controls.</summary>
public sealed class LiveStackFilter
{
    public LiveStackFilter(int stackIndex, string filterId, string displayName, IReadOnlyList<LiveFilterControl> controls)
    {
        StackIndex = stackIndex;
        FilterId = filterId;
        ShaderFileName = Path.GetFileName(filterId);
        DisplayName = displayName;
        Controls = controls;
    }

    /// <summary>Slot index in the game's filter stack (index 0 is "None").</summary>
    public int StackIndex { get; }

    /// <summary>Full DriverStore filter id sent with attribute requests.</summary>
    public string FilterId { get; }

    /// <summary>Shader file name (basename of <see cref="FilterId"/>).</summary>
    public string ShaderFileName { get; }

    public string DisplayName { get; }

    /// <summary>True while this item is the live Preview filter auto-added from the catalogue.</summary>
    public bool IsPreview { get; set; }

    public IReadOnlyList<LiveFilterControl> Controls { get; }

    /// <summary>Secondary header line, e.g. <c>Stack #1 · NvVignette.fx</c>.</summary>
    public string Subtitle => string.IsNullOrEmpty(ShaderFileName)
        ? $"Stack #{StackIndex}"
        : $"Stack #{StackIndex} · {ShaderFileName}";

    public Visibility NoControlsVisibility => Controls.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
}
