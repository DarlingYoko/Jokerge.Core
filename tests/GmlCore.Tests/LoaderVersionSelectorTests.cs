using Gml.Core.Helpers.Game;

namespace GmlCore.Tests;

public class LoaderVersionSelectorTests
{
    private static readonly Build[] Builds =
    [
        new("47.4.30", "1.20.1-forge-47.4.30", false),
        new("47.4.20", "1.20.1-forge-47.4.20", true),
        new("47.4.10", "1.20.1-forge-47.4.10", false)
    ];

    [TestCase("47.4.10", "47.4.10")]
    [TestCase("1.20.1-forge-47.4.10", "47.4.10")]
    [TestCase("", "47.4.20")]
    [TestCase(null, "47.4.20")]
    public void Select_ReturnsRequestedOrPreferred(string? requested, string expected)
    {
        Assert.That(Select(requested).Name, Is.EqualTo(expected));
    }

    [Test]
    public void Select_MissingVersion_ThrowsInsteadOfTakingAnother()
    {
        Assert.Throws<InvalidOperationException>(() => Select("47.4.99"));
    }

    private static Build Select(string? requested)
    {
        return LoaderVersionSelector.Select(Builds, requested, "1.20.1", c => c.Name, c => c.Recommended,
            c => c.InstalledName);
    }

    private sealed record Build(string Name, string InstalledName, bool Recommended);
}
