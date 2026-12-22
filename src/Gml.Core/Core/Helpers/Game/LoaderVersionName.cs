using System;
using GmlCore.Interfaces.Enums;

namespace Gml.Core.Helpers.Game;

/// <summary>
///     Converts the version id a loader installs under ("1.20.1-forge-47.4.29") back to the loader
///     version it was requested by ("47.4.29"), which is what the loader version lists contain.
/// </summary>
public static class LoaderVersionName
{
    public static string? FromInstalled(GameLoader loader, string gameVersion, string? installedVersion)
    {
        if (string.IsNullOrEmpty(installedVersion)) return null;

        return loader switch
        {
            GameLoader.Vanilla or GameLoader.Undefined => null,
            GameLoader.Fabric => Strip(installedVersion, "fabric-loader-", gameVersion),
            GameLoader.Quilt => Strip(installedVersion, "quilt-loader-", gameVersion),
            GameLoader.NeoForge => Strip(installedVersion, "neoforge-", gameVersion),
            GameLoader.Forge => Strip(installedVersion, $"{gameVersion}-forge", gameVersion),
            _ => installedVersion
        };
    }

    private static string Strip(string installedVersion, string prefix, string gameVersion)
    {
        if (!installedVersion.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return installedVersion;

        var version = installedVersion[prefix.Length..].TrimStart('-');

        // Old Forge builds repeat the game version: "1.12.2-forge1.12.2-14.23.5.2847".
        if (version.StartsWith($"{gameVersion}-", StringComparison.Ordinal))
            version = version[(gameVersion.Length + 1)..];

        if (version.EndsWith($"-{gameVersion}", StringComparison.Ordinal))
            version = version[..^(gameVersion.Length + 1)];

        return version;
    }
}
