using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using CmlLib.Core.Java;
using Gml.Core.Helpers.Game;
using GmlCore.Interfaces.Bootstrap;
using GmlCore.Interfaces.Enums;
using GmlCore.Interfaces.Launcher;

namespace Gml.Core.Helpers.Profiles;

/// <summary>What a profile runs on: the loader build and Java.</summary>
public partial class ProfileProcedures
{
    private CustomJavaStorage CustomJava => new(_launcherInfo.InstallationDirectory);

    public async Task ChangeRuntime(IGameProfile profile, string? loaderVersion, string? javaName)
    {
        if (!profile.CanEdit)
            throw new InvalidOperationException("В текущем состоянии профиля редактирование невозможно");

        // Check everything first so a rejected request changes nothing.
        if (loaderVersion is not null && loaderVersion != profile.LoaderVersion)
            await EnsureLoaderVersionExists(profile, loaderVersion);

        if (!string.IsNullOrEmpty(javaName) && javaName != profile.JavaName)
            await FindJavaRuntime(javaName);

        if (loaderVersion is not null) profile.LoaderVersion = loaderVersion;
        if (javaName is not null) profile.JavaName = javaName.Length == 0 ? null : javaName;

        await SaveProfiles();
    }

    public async Task<IReadOnlyCollection<IJavaRuntime>> GetJavaRuntimes()
    {
        var custom = CustomJava.GetAll().ToArray();

        try
        {
            var manifests = await new MinecraftJavaManifestResolver(_launcherInfo.Settings.HttpClient)
                .GetAllManifests();

            return [..MojangJava.FromManifests(manifests), ..custom];
        }
        catch (HttpRequestException exception)
        {
            // Builds added on the server do not depend on Mojang being reachable.
            _bugTracker.CaptureException(exception);
            return custom;
        }
    }

    private async Task<IJavaRuntime?> FindJavaRuntime(string? javaName)
    {
        if (string.IsNullOrEmpty(javaName)) return null;

        var runtimes = await GetJavaRuntimes();

        return runtimes.FirstOrDefault(c => c.Name == javaName) ??
               throw new ArgumentException($"Java {javaName} не найдена");
    }

    private async Task EnsureLoaderVersionExists(IGameProfile profile, string loaderVersion)
    {
        if (profile.Loader is GameLoader.Vanilla or GameLoader.Undefined)
            throw new InvalidOperationException("У профиля без загрузчика нельзя выбрать его версию");

        var versions = await GetAllowVersions(profile.Loader, profile.GameVersion);

        if (!versions.Contains(loaderVersion))
            throw new ArgumentException(
                $"Версия загрузчика {loaderVersion} не найдена для Minecraft {profile.GameVersion}");
    }
}
