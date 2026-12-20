using System.IO;

namespace OpenNvidia.App.ViewModels;

/// <summary>
/// One entry of the game's filter catalogue as returned by
/// <c>GetFilterList</c>: the full DriverStore <c>.fx</c> path and its display name.
/// </summary>
public sealed class LiveFilterChoice
{
    public LiveFilterChoice(string id, string name)
    {
        Id = id;
        ShaderFileName = Path.GetFileName(id);
        Name = string.IsNullOrWhiteSpace(name)
            ? Path.GetFileNameWithoutExtension(id)
            : name.Trim();
    }

    /// <summary>Full DriverStore filter id sent over AnselIpc.</summary>
    public string Id { get; }

    /// <summary>Display name reported by the game.</summary>
    public string Name { get; }

    /// <summary>Shader file name (basename of <see cref="Id"/>).</summary>
    public string ShaderFileName { get; }

    /// <summary>Combo-box label, e.g. <c>Vignette (NvVignette.fx)</c>.</summary>
    public string DisplayName => string.IsNullOrEmpty(ShaderFileName) ? Name : $"{Name} ({ShaderFileName})";

    public override string ToString() => DisplayName;
}
