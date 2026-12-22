using System.Net;
using System.Reflection;
using Gml;
using Gml.Core.Launcher;
using Gml.Models;
using GmlCore.Interfaces.Bootstrap;
using GmlCore.Interfaces.Enums;
using GmlCore.Interfaces.Launcher;
using GmlCore.Interfaces.Procedures;

namespace GmlCore.Tests;

/// <summary>Changing the loader build and the Java of an existing profile.</summary>
public class ProfileRuntimeTests
{
    private string _baseDirectory = null!;
    private GmlManager _manager = null!;

    [SetUp]
    public void SetUp()
    {
        _baseDirectory = Path.Combine(Path.GetTempPath(), "gml-runtime-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_baseDirectory);
        _manager = CreateManager();
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            Directory.Delete(_baseDirectory, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // SQLite may still hold the file on Windows; a leftover temp folder is harmless.
        }
    }

    [Test]
    public async Task Download_InstalledProfile_RequestsItsOwnLoaderVersionAgain()
    {
        var profile = await AddFabricProfile("0.16.5");
        var loader = FakeGameLoader.Attach(profile, "fabric-loader-0.16.5-1.21.1");

        await _manager.Profiles.DownloadProfileAsync(profile);
        await _manager.Profiles.DownloadProfileAsync(profile);

        Assert.Multiple(() =>
        {
            Assert.That(loader.RequestedVersions, Is.EqualTo(new[] { "0.16.5", "0.16.5" }));
            Assert.That(profile.LaunchVersion, Is.EqualTo("fabric-loader-0.16.5-1.21.1"));
            Assert.That(profile.LoaderVersion, Is.EqualTo("0.16.5"));
        });
    }

    [Test]
    public async Task Download_NothingInstalled_FailsAndKeepsInstalledVersion()
    {
        var profile = await AddFabricProfile("0.16.5");
        profile.LaunchVersion = "fabric-loader-0.16.5-1.21.1";
        FakeGameLoader.Attach(profile, string.Empty);

        Assert.ThrowsAsync<InvalidOperationException>(() => _manager.Profiles.DownloadProfileAsync(profile));
        Assert.That(profile.LaunchVersion, Is.EqualTo("fabric-loader-0.16.5-1.21.1"));
    }

    [Test]
    public async Task ChangeRuntime_NewLoaderVersion_AppliesOnNextDownloadAndSurvivesRestart()
    {
        var profile = await AddFabricProfile("0.16.5");
        profile.LaunchVersion = "fabric-loader-0.16.5-1.21.1";

        await _manager.Profiles.ChangeRuntime(profile, "0.16.9", null);

        Assert.Multiple(() =>
        {
            Assert.That(profile.LoaderVersion, Is.EqualTo("0.16.9"));
            Assert.That(profile.LaunchVersion, Is.EqualTo("fabric-loader-0.16.5-1.21.1"),
                "Players keep the installed version until the client is downloaded again");
        });

        var restored = await CreateManager().Profiles.GetProfile(profile.Name);
        Assert.That(restored!.LoaderVersion, Is.EqualTo("0.16.9"));
    }

    [Test]
    public async Task ChangeRuntime_UnknownLoaderVersion_IsRejected()
    {
        var profile = await AddFabricProfile("0.16.5");

        Assert.ThrowsAsync<ArgumentException>(() => _manager.Profiles.ChangeRuntime(profile, "9.9.9", null));
        Assert.That(profile.LoaderVersion, Is.EqualTo("0.16.5"));
    }

    [Test]
    public async Task ChangeRuntime_WhileProfileIsBusy_IsRejected()
    {
        var profile = await AddFabricProfile("0.16.5");
        profile.State = ProfileState.Packing;

        Assert.ThrowsAsync<InvalidOperationException>(() => _manager.Profiles.ChangeRuntime(profile, "0.16.9", null));
    }

    [Test]
    public async Task ChangeRuntime_VanillaProfile_HasNoLoaderVersion()
    {
        var profile = (await _manager.Profiles.AddProfile("vanilla", "Vanilla", "1.21.1", string.Empty,
            GameLoader.Vanilla, string.Empty, string.Empty))!;

        Assert.ThrowsAsync<InvalidOperationException>(() => _manager.Profiles.ChangeRuntime(profile, "0.16.9", null));
    }

    [Test]
    public async Task ChangeRuntime_CustomJava_AppliesOnNextDownloadAndSurvivesRestart()
    {
        AddCustomJava("graalvm-21");
        var profile = await AddFabricProfile("0.16.5");
        var loader = FakeGameLoader.Attach(profile, "fabric-loader-0.16.5-1.21.1");

        await _manager.Profiles.ChangeRuntime(profile, null, "graalvm-21");
        Assert.That((profile.JavaName, profile.LaunchJavaName), Is.EqualTo(("graalvm-21", (string?)null)),
            "Players must not get a Java whose files are not packed yet");

        await _manager.Profiles.DownloadProfileAsync(profile);
        await _manager.Profiles.SaveProfiles();
        var restored = await CreateManager().Profiles.GetProfile(profile.Name);

        Assert.Multiple(() =>
        {
            Assert.That(loader.RequestedJava, Is.EqualTo(new[] { "graalvm-21" }));
            Assert.That(profile.LaunchJavaName, Is.EqualTo("graalvm-21"));
            Assert.That((restored!.JavaName, restored.LaunchJavaName), Is.EqualTo(("graalvm-21", "graalvm-21")));
        });
    }

    [Test]
    public async Task ChangeRuntime_EmptyJava_ReturnsToDefault()
    {
        AddCustomJava("graalvm-21");
        var profile = await AddFabricProfile("0.16.5");
        var loader = FakeGameLoader.Attach(profile, "fabric-loader-0.16.5-1.21.1");
        await _manager.Profiles.ChangeRuntime(profile, null, "graalvm-21");
        await _manager.Profiles.DownloadProfileAsync(profile);

        await _manager.Profiles.ChangeRuntime(profile, null, string.Empty);
        await _manager.Profiles.DownloadProfileAsync(profile);

        Assert.Multiple(() =>
        {
            Assert.That(profile.JavaName, Is.Null);
            Assert.That(profile.LaunchJavaName, Is.Null);
            Assert.That(loader.RequestedJava, Is.EqualTo(new[] { "graalvm-21", null }));
        });
    }

    [Test]
    public async Task ChangeRuntime_UnknownJava_ChangesNothing()
    {
        var profile = await AddFabricProfile("0.16.5");

        Assert.ThrowsAsync<ArgumentException>(() => _manager.Profiles.ChangeRuntime(profile, "0.16.9", "missing"));
        Assert.That((profile.LoaderVersion, profile.JavaName), Is.EqualTo(("0.16.5", (string?)null)));
    }

    [Test]
    public async Task GetJavaRuntimes_MojangUnavailable_StillListsCustomBuilds()
    {
        AddCustomJava("graalvm-21");

        var runtimes = await _manager.Profiles.GetJavaRuntimes();

        Assert.That(runtimes.Select(c => c.Name), Is.EqualTo(new[] { "graalvm-21" }));
    }

    [Test]
    public async Task GetAllowVersions_Fabric_PutsStableFirst()
    {
        var versions = await _manager.Profiles.GetAllowVersions(GameLoader.Fabric, "1.21.1");

        Assert.That(versions, Is.EqualTo(new[] { "0.16.9", "0.16.10-beta", "0.16.5" }));
    }

    private GmlManager CreateManager()
    {
        return new GmlManager(new GmlSettings("GmlServer", "gfweagertghuysergfbsuyerbgiuyserg", _baseDirectory,
            new HttpClient(new FakeMetaHandler()))
        {
            TextureServiceEndpoint = "http://gml-web-skins:8085"
        });
    }

    private void AddCustomJava(string name)
    {
        var binary = Path.Combine(_manager.LauncherInfo.InstallationDirectory, "shared data", "java", "windows-x64",
            name, "bin", "javaw.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(binary)!);
        File.WriteAllText(binary, string.Empty);
    }

    private async Task<IGameProfile> AddFabricProfile(string loaderVersion)
    {
        return (await _manager.Profiles.AddProfile("fabric", "Fabric", "1.21.1", loaderVersion, GameLoader.Fabric,
            string.Empty, string.Empty))!;
    }

    /// <summary>Answers the loader and Java version lists; everything else is 404, so no real network.</summary>
    private sealed class FakeMetaHandler : HttpMessageHandler
    {
        private const string FabricLoaders = """
            [
              { "loader": { "version": "0.16.10-beta", "stable": false } },
              { "loader": { "version": "0.16.9", "stable": true } },
              { "loader": { "version": "0.16.5", "stable": false } }
            ]
            """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var response = request.RequestUri!.Host == "meta.fabricmc.net"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(FabricLoaders) }
                : new HttpResponseMessage(HttpStatusCode.NotFound);

            return Task.FromResult(response);
        }
    }

    public class FakeGameLoader : DispatchProxy
    {
        private string _installedVersion = string.Empty;

        public List<string?> RequestedVersions { get; } = [];
        public List<string?> RequestedJava { get; } = [];

        public static FakeGameLoader Attach(IGameProfile profile, string installedVersion)
        {
            var proxy = Create<IGameDownloaderProcedures, FakeGameLoader>();
            profile.GameLoader = proxy;
            var self = (FakeGameLoader)(object)proxy;
            self._installedVersion = installedVersion;
            return self;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name != nameof(IGameDownloaderProcedures.DownloadGame))
                throw new NotSupportedException(targetMethod.Name);

            RequestedVersions.Add((string?)args![1]);
            RequestedJava.Add((args[3] as IBootstrapProgram)?.Name);
            return Task.FromResult(_installedVersion);
        }
    }
}
