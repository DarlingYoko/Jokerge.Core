using System.Collections.Generic;

namespace Gml.Dto.Profile;

public class JavaRuntimeReadDto
{
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public int MajorVersion { get; set; }
    public bool IsCustom { get; set; }
    public List<string> Platforms { get; set; } = [];
}
