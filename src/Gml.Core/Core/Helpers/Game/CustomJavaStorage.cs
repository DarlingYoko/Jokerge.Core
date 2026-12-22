using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CmlLib.Core.Java;
using CmlLib.Core.Rules;
using Gml.Models.Bootstrap;
using GmlCore.Interfaces.Bootstrap;

namespace Gml.Core.Helpers.Game;

/// <summary>
///     Java builds the administrator puts into "shared data/java/{platform}/{name}", where platform is
///     Mojang's name for it ("windows-x64", "linux", "mac-os", "mac-os-arm64").
///     They live outside "shared data/runtime" because launchers delete everything there that the
///     current profile does not list, so a build used by one profile would be downloaded again after
///     every visit to another one.
/// </summary>
public class CustomJavaStorage(string installationDirectory)
{
    private static readonly string[] BinaryPaths =
    [
        "bin/javaw.exe",
        "bin/java.exe",
        "bin/java",
        "Contents/Home/bin/java",
        "jre.bundle/Contents/Home/bin/java"
    ];

    private readonly string _root = Path.Combine(installationDirectory, "shared data", "java");

    public IEnumerable<IJavaRuntime> GetAll()
    {
        return GetBuilds()
            .GroupBy(c => c.Name)
            .OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
            .Select(builds =>
            {
                var version = builds.Select(c => ReadVersion(c.Binary)).FirstOrDefault(c => c.Length > 0) ??
                              string.Empty;
                return new JavaRuntime(builds.Key, version, JavaVersionText.GetMajor(version), true,
                    builds.Select(c => c.Platform).ToArray());
            });
    }

    public string? FindBinary(string? name, LauncherOSRule os)
    {
        var platform = MinecraftJavaManifestResolver.GetOSNameForJava(os);

        return GetBuilds().FirstOrDefault(c => c.Name == name && c.Platform == platform)?.Binary;
    }

    /// <summary>Files of the named Java for one platform, or for every platform when it is omitted.</summary>
    public IEnumerable<string> GetFiles(string? name, LauncherOSRule? os = null)
    {
        var platform = os is null ? null : MinecraftJavaManifestResolver.GetOSNameForJava(os);

        return GetBuilds()
            .Where(c => c.Name == name && (platform is null || c.Platform == platform))
            .SelectMany(c => Directory.GetFiles(c.Directory, "*", SearchOption.AllDirectories));
    }

    // Names always come from the disk listing, so a name from a request can never leave the folder.
    private IEnumerable<Build> GetBuilds()
    {
        if (!Directory.Exists(_root)) yield break;

        foreach (var platformDirectory in Directory.GetDirectories(_root))
        foreach (var directory in Directory.GetDirectories(platformDirectory))
        {
            var name = Path.GetFileName(directory);
            var binary = BinaryPaths.Select(c => Path.Combine(directory, Path.Combine(c.Split('/'))))
                .FirstOrDefault(File.Exists);

            if (binary is not null && !MojangJava.IsMojangName(name))
                yield return new Build(name, Path.GetFileName(platformDirectory), directory, binary);
        }
    }

    /// <summary>Reads JAVA_VERSION from the "release" file every JDK and JRE has next to "bin".</summary>
    private static string ReadVersion(string binary)
    {
        const string key = "JAVA_VERSION=";
        var release = Path.Combine(Path.GetDirectoryName(binary)!, "..", "release");

        if (!File.Exists(release)) return string.Empty;

        return File.ReadLines(release).FirstOrDefault(c => c.StartsWith(key, StringComparison.Ordinal))
            ?[key.Length..].Trim('"', ' ') ?? string.Empty;
    }

    private sealed record Build(string Name, string Platform, string Directory, string Binary);
}
