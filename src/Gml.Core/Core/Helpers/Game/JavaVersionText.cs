using System.Linq;

namespace Gml.Core.Helpers.Game;

public static class JavaVersionText
{
    /// <summary>"21.0.5" is 21, "1.8.0_432" and "8u202" are 8; 0 when the text is not a version.</summary>
    public static int GetMajor(string? version)
    {
        if (string.IsNullOrEmpty(version)) return 0;

        var text = version.StartsWith("1.") ? version[2..] : version;

        return int.TryParse(string.Concat(text.TakeWhile(char.IsAsciiDigit)), out var major) ? major : 0;
    }
}
