using CmlLib.Core.Files;
using CmlLib.Core.Rules;
using Gml.Core.Helpers.Game;

namespace GmlCore.Tests;

public class JavaRuntimeCatalogTests
{
    private static readonly LauncherOSRule Windows = new("windows", "64", string.Empty);
    private static readonly LauncherOSRule Linux = new("linux", "64", string.Empty);
    private string _directory = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "gml-java-tests-" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }

    [Test]
    public void GetCustom_GroupsBuildsByNameAndReadsVersion()
    {
        AddBuild("windows-x64", "graalvm-21", "bin/javaw.exe", "21.0.5");
        AddBuild("linux", "graalvm-21", "bin/java", "21.0.5");
        AddBuild("mac-os-arm64", "zulu-8", "Contents/Home/bin/java", "1.8.0_432", "Contents/Home/release");

        var runtimes = new CustomJavaStorage(_directory).GetAll().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(runtimes.Select(c => c.Name), Is.EqualTo(new[] { "graalvm-21", "zulu-8" }));
            Assert.That(runtimes.Select(c => c.MajorVersion), Is.EqualTo(new[] { 21, 8 }));
            Assert.That(runtimes[0].Version, Is.EqualTo("21.0.5"));
            Assert.That(runtimes[0].Platforms, Is.EquivalentTo(new[] { "windows-x64", "linux" }));
            Assert.That(runtimes.Select(c => c.IsCustom), Is.All.True);
        });
    }

    [Test]
    public void GetCustom_IgnoresFoldersWithoutJavaAndMojangNames()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "shared data", "java", "windows-x64", "empty"));
        AddBuild("windows-x64", "java-runtime-gamma", "bin/javaw.exe", "17.0.1");

        Assert.That(new CustomJavaStorage(_directory).GetAll(), Is.Empty);
    }

    [Test]
    public void GetCustom_NoFolder_ReturnsNothing()
    {
        Assert.That(new CustomJavaStorage(_directory).GetAll(), Is.Empty);
    }

    [Test]
    public void FindBinary_OnlyForPlatformsThatHaveTheBuild()
    {
        AddBuild("windows-x64", "graalvm-21", "bin/javaw.exe", "21.0.5");
        var storage = new CustomJavaStorage(_directory);

        Assert.Multiple(() =>
        {
            Assert.That(storage.FindBinary("graalvm-21", Windows),
                Does.EndWith(Path.Combine("java", "windows-x64", "graalvm-21", "bin", "javaw.exe")));
            Assert.That(storage.FindBinary("graalvm-21", Linux), Is.Null);
        });
    }

    [Test]
    public void GetFiles_ReturnsBuildsOfTheChosenJavaOnly()
    {
        AddBuild("windows-x64", "graalvm-21", "bin/javaw.exe", "21.0.5");
        AddBuild("linux", "graalvm-21", "bin/java", "21.0.5");
        AddBuild("windows-x64", "other", "bin/javaw.exe", "17.0.1");
        var storage = new CustomJavaStorage(_directory);

        Assert.Multiple(() =>
        {
            Assert.That(storage.GetFiles("graalvm-21", Windows).Select(Path.GetFileName),
                Is.EquivalentTo(new[] { "javaw.exe", "release" }));
            Assert.That(storage.GetFiles("graalvm-21").ToArray(), Has.Length.EqualTo(4));
            Assert.That(storage.GetFiles(null), Is.Empty);
            Assert.That(storage.GetFiles("../windows-x64/other"), Is.Empty);
        });
    }

    [Test]
    public void FromManifests_OffersOneJavaPerMajorVersion()
    {
        var runtimes = MojangJava.FromManifests([
            Manifest("windows-x64", "jre-legacy", "8u51-cacert462b08"),
            Manifest("linux", "jre-legacy", "8u202"),
            Manifest("windows-x64", "java-runtime-beta", "17.0.21.1-1"),
            Manifest("windows-x64", "java-runtime-gamma", "17.0.21.1-1"),
            Manifest("windows-x64", "java-runtime-gamma-snapshot", "17.0.21.1-1"),
            Manifest("windows-x64", "java-runtime-delta", "21.0.13.1-1"),
            Manifest("linux", "java-runtime-delta", "21.0.13.1-1"),
            Manifest("windows-x64", "minecraft-java-exe", "14")
        ]).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(runtimes.Select(c => c.Name),
                Is.EqualTo(new[] { "java-runtime-delta", "java-runtime-gamma", "jre-legacy" }));
            Assert.That(runtimes.Select(c => c.MajorVersion), Is.EqualTo(new[] { 21, 17, 8 }));
            Assert.That(runtimes[0].Platforms, Is.EquivalentTo(new[] { "windows-x64", "linux" }));
            Assert.That(runtimes.Select(c => c.IsCustom), Is.All.False);
        });
    }

    private static MinecraftJavaManifestMetadata Manifest(string os, string component, string version)
    {
        return new MinecraftJavaManifestMetadata(os, component) { VersionName = version };
    }

    private void AddBuild(string platform, string name, string binary, string version, string release = "release")
    {
        var root = Path.Combine(_directory, "shared data", "java", platform, name);
        var binaryPath = Path.Combine(root, binary);
        Directory.CreateDirectory(Path.GetDirectoryName(binaryPath)!);
        File.WriteAllText(binaryPath, string.Empty);
        File.WriteAllText(Path.Combine(root, release), $"IMPLEMENTOR=\"Test\"\nJAVA_VERSION=\"{version}\"\n");
    }
}
