using System.Collections.Generic;
using GmlCore.Interfaces.Bootstrap;

namespace Gml.Models.Bootstrap;

public class JavaRuntime(
    string name,
    string version,
    int majorVersion,
    bool isCustom,
    IReadOnlyCollection<string> platforms) : JavaBootstrapProgram(name, version, majorVersion), IJavaRuntime
{
    public bool IsCustom { get; } = isCustom;
    public IReadOnlyCollection<string> Platforms { get; } = platforms;
}
