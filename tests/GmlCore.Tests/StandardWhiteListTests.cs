using System.Net;
using Gml;
using Gml.Core.Helpers.Profiles;
using Gml.Core.Launcher;
using Gml.Models.System;
using GmlCore.Interfaces.Enums;
using GmlCore.Interfaces.Launcher;

namespace GmlCore.Tests;

/// <summary>The launcher keeps players' own files only when the profile's whitelist covers them.</summary>
public class StandardWhiteListTests
{
    private string _baseDirectory = null!;
    private GmlManager _manager = null!;
    private IGameProfile _profile = null!;

    [SetUp]
    public async Task SetUp()
    {
        _baseDirectory = Path.Combine(Path.GetTempPath(), "gml-whitelist-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_baseDirectory);
        _manager = new GmlManager(new GmlSettings("GmlServer", "gfweagertghuysergfbsuyerbgiuyserg", _baseDirectory,
            new HttpClient(new OfflineHandler()))
        {
            TextureServiceEndpoint = "http://gml-web-skins:8085"
        });
        _profile = (await _manager.Profiles.AddProfile("vanilla", "Vanilla", "1.21.1", string.Empty,
            GameLoader.Vanilla, string.Empty, string.Empty))!;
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
    public void NewProfile_HasTheWholeSet()
    {
        var missing = StandardWhiteList.GetMissing(_profile);

        Assert.Multiple(() =>
        {
            Assert.That(missing.Folders, Is.Empty);
            Assert.That(missing.Files, Is.Empty);
            Assert.That(Folders(), Does.Contain("game data/vanilla/saves"));
            Assert.That(Folders(), Does.Contain("game data/vanilla/config/sodium"));
            Assert.That(Folders(), Does.Contain("shared data/assets/skins"));
            Assert.That(_profile.FileWhiteList!.Select(c => c.Directory), Does.Contain("game data/vanilla/options.txt"));
        });
    }

    [Test]
    public void NewProfile_DoesNotKeepTheWholeConfigFolder()
    {
        // With all of config whitelisted, the launcher never repairs a broken mod config.
        Assert.That(Folders(), Does.Not.Contain("game data/vanilla/config"));
    }

    [Test]
    public void GetMissing_ReturnsOnlyEntriesTheProfileLacks()
    {
        _profile.FolderWhiteList!.RemoveAll(c => c.Path.EndsWith("/schematics"));
        _profile.FileWhiteList!.RemoveAll(c => c.Directory.EndsWith("/hotbar.nbt"));

        var missing = StandardWhiteList.GetMissing(_profile);

        Assert.Multiple(() =>
        {
            Assert.That(missing.Folders, Is.EqualTo(new[] { "game data/vanilla/schematics" }));
            Assert.That(missing.Files, Is.EqualTo(new[] { "game data/vanilla/hotbar.nbt" }));
        });
    }

    [TestCase("/game data/vanilla/saves")]
    [TestCase("game data\\vanilla\\saves")]
    [TestCase("Game Data/Vanilla/Saves/")]
    public void GetMissing_SamePathWrittenDifferently_IsNotMissing(string path)
    {
        _profile.FolderWhiteList!.RemoveAll(c => c.Path.EndsWith("/saves"));
        _profile.FolderWhiteList.Add(new LocalFolderInfo(path));

        Assert.That(StandardWhiteList.GetMissing(_profile).Folders, Is.Empty);
    }

    [Test]
    public void GetMissing_ProfileWithoutLists_ReturnsTheWholeSet()
    {
        _profile.FolderWhiteList = null;
        _profile.FileWhiteList = null;

        var missing = StandardWhiteList.GetMissing(_profile);

        Assert.Multiple(() =>
        {
            Assert.That(missing.Folders, Does.Contain("game data/vanilla/saves"));
            Assert.That(missing.Files, Does.Contain("game data/vanilla/options.txt"));
        });
    }

    private IEnumerable<string> Folders()
    {
        return _profile.FolderWhiteList!.Select(c => c.Path);
    }

    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
