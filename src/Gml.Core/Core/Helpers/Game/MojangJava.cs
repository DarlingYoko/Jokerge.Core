using System;
using System.Collections.Generic;
using System.Linq;
using CmlLib.Core.Files;
using Gml.Models.Bootstrap;
using GmlCore.Interfaces.Bootstrap;

namespace Gml.Core.Helpers.Game;

/// <summary>Java builds distributed by Mojang.</summary>
public static class MojangJava
{
    private const string LegacyName = "jre-legacy";
    private const string NamePrefix = "java-runtime-";
    private const string SnapshotSuffix = "-snapshot";

    public static bool IsMojangName(string name)
    {
        return name == LegacyName || name.StartsWith(NamePrefix, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Mojang publishes several builds of one Java version (beta, gamma, gamma-snapshot are all 17);
    ///     only the newest release build of each is worth offering.
    /// </summary>
    public static IEnumerable<IJavaRuntime> FromManifests(IEnumerable<MinecraftJavaManifestMetadata> manifests)
    {
        return manifests
            .Where(c => c.Component is not null && IsMojangName(c.Component) &&
                        !c.Component.EndsWith(SnapshotSuffix, StringComparison.Ordinal))
            .GroupBy(c => c.Component!)
            .Select(builds =>
            {
                var version = builds.Select(c => c.VersionName ?? string.Empty).Max(StringComparer.Ordinal)!;
                var platforms = builds.Select(c => c.OS!).Distinct().ToArray();
                return new JavaRuntime(builds.Key, version, JavaVersionText.GetMajor(version), false, platforms);
            })
            .GroupBy(c => c.MajorVersion)
            .Select(sameMajor => sameMajor.MaxBy(c => c.Name, StringComparer.Ordinal)!)
            .OrderByDescending(c => c.MajorVersion);
    }
}
