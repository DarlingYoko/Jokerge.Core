using Gml.Core.Helpers.Game;
using GmlCore.Interfaces.Enums;

namespace GmlCore.Tests;

/// <summary>
///     After the first download a profile keeps only the installed version id. Looking that id up in
///     the loader's version list never matched, so downloading again moved Forge profiles to the
///     recommended build and could leave Fabric profiles without a version.
/// </summary>
public class LoaderVersionNameTests
{
    [TestCase(GameLoader.Fabric, "1.21.1", "fabric-loader-0.16.5-1.21.1", "0.16.5")]
    [TestCase(GameLoader.Quilt, "1.21.1", "quilt-loader-0.20.0-beta.9-1.21.1", "0.20.0-beta.9")]
    [TestCase(GameLoader.Forge, "1.20.1", "1.20.1-forge-47.4.29", "47.4.29")]
    [TestCase(GameLoader.Forge, "1.7.10", "1.7.10-Forge10.13.4.1614-1.7.10", "10.13.4.1614")]
    [TestCase(GameLoader.Forge, "1.12.2", "1.12.2-forge1.12.2-14.23.5.2847", "14.23.5.2847")]
    [TestCase(GameLoader.NeoForge, "1.21.1", "neoforge-21.1.268", "21.1.268")]
    public void FromInstalled_ReturnsLoaderVersion(GameLoader loader, string game, string installed, string expected)
    {
        Assert.That(LoaderVersionName.FromInstalled(loader, game, installed), Is.EqualTo(expected));
    }

    [TestCase(GameLoader.Fabric, "0.16.5")]
    [TestCase(GameLoader.Forge, "47.4.29")]
    [TestCase(GameLoader.NeoForge, "21.1.268")]
    public void FromInstalled_NotInstalledYet_KeepsChosenVersion(GameLoader loader, string version)
    {
        Assert.That(LoaderVersionName.FromInstalled(loader, "1.20.1", version), Is.EqualTo(version));
    }

    [TestCase(GameLoader.Vanilla, "1.21.1")]
    [TestCase(GameLoader.Fabric, "")]
    [TestCase(GameLoader.Fabric, null)]
    public void FromInstalled_NoLoaderVersion_ReturnsNull(GameLoader loader, string? installed)
    {
        Assert.That(LoaderVersionName.FromInstalled(loader, "1.21.1", installed), Is.Null);
    }
}
