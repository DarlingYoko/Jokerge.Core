using System;
using System.Threading;
using System.Threading.Tasks;
using CmlLib.Core;
using CmlLib.Core.FileExtractors;
using CmlLib.Core.Installers;
using CmlLib.Core.Java;
using CmlLib.Core.Version;

namespace Gml.Core.Helpers.Game;

/// <summary>Installs a Mojang Java the game version does not use by default.</summary>
public static class JavaRuntimeInstaller
{
    /// <returns>False when Mojang has no such build for the launcher's platform.</returns>
    public static async Task<bool> InstallAsync(
        MinecraftLauncher launcher,
        global::System.Net.Http.HttpClient httpClient,
        string javaName,
        IProgress<InstallerProgressChangedEventArgs> fileProgress,
        IProgress<ByteProgress> byteProgress,
        CancellationToken cancellationToken)
    {
        // The extractor only looks at the version's Java, so the version itself does not need to exist.
        var version = new MinecraftVersion(javaName) { JavaVersion = new JavaVersion(javaName) };
        var files = await new JavaFileExtractor(httpClient, launcher.JavaPathResolver)
            .Extract(launcher.MinecraftPath, version, launcher.RulesContext, cancellationToken);

        await launcher.GameInstaller.Install(files, fileProgress, byteProgress, cancellationToken);

        return FindBinary(launcher, javaName) is not null;
    }

    public static string? FindBinary(MinecraftLauncher launcher, string javaName)
    {
        var path = launcher.JavaPathResolver.GetJavaBinaryPath(new JavaVersion(javaName), launcher.RulesContext);

        return global::System.IO.File.Exists(path) ? path : null;
    }
}
