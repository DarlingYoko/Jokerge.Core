using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using Gml;
using Gml.Core.Launcher;
using Gml.Models.System;
using GmlCore.Interfaces.Enums;
using GmlCore.Interfaces.Launcher;
using GmlCore.Interfaces.Procedures;
using GmlCore.Interfaces.System;

namespace GmlCore.Tests;

/// <summary>Players download files by hash, so packing must keep every hash pointing at matching content.</summary>
public class ProfilePackingTests
{
    private const string OldPath = "shared data/runtime/windows-x64/java-runtime-gamma/release";
    private const string NewPath = "shared data/java/windows-x64/temurin-25/release";

    private string _baseDirectory = null!;
    private GmlManager _manager = null!;
    private IGameProfile _profile = null!;

    [SetUp]
    public async Task SetUp()
    {
        _baseDirectory = Path.Combine(Path.GetTempPath(), "gml-packing-tests-" + Guid.NewGuid().ToString("N"));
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
    public async Task PackProfile_FileMovedAndOldPathReplaced_ServesTheMovedFile()
    {
        await Pack((OldPath, "java 25"));

        await Pack((OldPath, "java 17"), (NewPath, "java 25"));

        Assert.Multiple(async () =>
        {
            Assert.That(await Download("java 25"), Is.EqualTo("java 25"));
            Assert.That(await Download("java 17"), Is.EqualTo("java 17"));
        });
    }

    [Test]
    public async Task PackProfile_OldPathDeleted_ServesTheMovedFile()
    {
        await Pack((OldPath, "java 25"));
        File.Delete(FullPath(OldPath));

        await Pack((NewPath, "java 25"));

        Assert.That(await Download("java 25"), Is.EqualTo("java 25"));
    }

    private async Task Pack(params (string Path, string Content)[] files)
    {
        foreach (var (path, content) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FullPath(path))!);
            await File.WriteAllTextAsync(FullPath(path), content);
        }

        _profile.GameLoader = FakeGameLoader.Create(files.Select(file => (IFileInfo)new LocalFileInfo("/" + file.Path)
        {
            Hash = Hash(file.Content),
            Size = file.Content.Length
        }).ToArray());

        await _manager.Profiles.PackProfile(_profile);
    }

    private async Task<string> Download(string content)
    {
        var (stream, _, _) = await _manager.Files.GetFileStream(Hash(content));
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private string FullPath(string path)
    {
        return Path.Combine(_manager.LauncherInfo.InstallationDirectory, path);
    }

    private static string Hash(string content)
    {
        return Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(content))).ToLowerInvariant();
    }

    private sealed class OfflineHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    public class FakeGameLoader : DispatchProxy
    {
        private IFileInfo[] _files = [];

        public static IGameDownloaderProcedures Create(IFileInfo[] files)
        {
            var proxy = Create<IGameDownloaderProcedures, FakeGameLoader>();
            ((FakeGameLoader)(object)proxy)._files = files;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod!.Name == nameof(IGameDownloaderProcedures.GetAllFiles)
                ? Task.FromResult(_files)
                : throw new NotSupportedException(targetMethod.Name);
        }
    }
}
