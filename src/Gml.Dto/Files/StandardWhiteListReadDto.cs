using System.Collections.Generic;

namespace Gml.Dto.Files;

/// <summary>Entries of the standard whitelist that a profile does not have yet.</summary>
public class StandardWhiteListReadDto
{
    public List<string> Folders { get; set; } = [];
    public List<string> Files { get; set; } = [];
}
