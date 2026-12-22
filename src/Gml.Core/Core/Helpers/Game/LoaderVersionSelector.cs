using System;
using System.Collections.Generic;
using System.Linq;

namespace Gml.Core.Helpers.Game;

public static class LoaderVersionSelector
{
    /// <summary>
    ///     Finds the requested loader version. A missing version is an error rather than a reason to
    ///     take another one: a silently changed loader breaks the profile's mods. The preferred
    ///     version is taken only when the profile never asked for a specific one.
    /// </summary>
    /// <param name="getInstalledName">
    ///     Version id after installation; profiles saved before loader versions were stored separately
    ///     may still ask by it.
    /// </param>
    public static T Select<T>(
        IReadOnlyCollection<T> versions,
        string? requestedVersion,
        string gameVersion,
        Func<T, string?> getName,
        Func<T, bool> isPreferred,
        Func<T, string?>? getInstalledName = null) where T : class
    {
        var version = string.IsNullOrEmpty(requestedVersion)
            ? versions.FirstOrDefault(isPreferred) ?? versions.FirstOrDefault()
            : versions.FirstOrDefault(c => getName(c) == requestedVersion) ??
              (getInstalledName is null
                  ? null
                  : versions.FirstOrDefault(c => getInstalledName(c) == requestedVersion));

        return version ?? throw new InvalidOperationException(string.IsNullOrEmpty(requestedVersion)
            ? $"Нет версий загрузчика для Minecraft {gameVersion}"
            : $"Версия загрузчика {requestedVersion} не найдена для Minecraft {gameVersion}");
    }
}
