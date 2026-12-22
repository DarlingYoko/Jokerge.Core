namespace Gml.Dto.Profile;

/// <summary>What a profile runs on. Applies when the client is downloaded again.</summary>
public class ProfileRuntimeUpdateDto
{
    /// <summary>Loader version; null keeps the current one.</summary>
    public string? LoaderVersion { get; set; }

    /// <summary>Java name; empty selects the game's default, null keeps the current one.</summary>
    public string? JavaName { get; set; }
}
