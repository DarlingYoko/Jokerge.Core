using System;
using System.Collections.Generic;
using System.Linq;
using GmlCore.Interfaces.Launcher;

namespace Gml.Core.Helpers.Profiles;

/// <summary>
///     Files and folders that belong to the player in most modpacks: worlds, maps, screenshots and
///     client-side settings. The launcher compares folders by the beginning of the path, so
///     <c>config/sodium</c> also covers <c>config/sodium-options.json</c>.
/// </summary>
public static class StandardWhiteList
{
    // The game's skin cache is shared by all profiles.
    private const string SkinCache = "shared data/assets/skins";

    private static readonly string[] ProfileFolders =
    [
        // Game and mod loader
        "saves", "logs", "crash-reports", "screenshots", "resourcepacks", "shaderpacks", "schematics", "local", "data",
        "downloads", "server-resource-packs", "modernfix", "fancymenu_data", ".fabric", ".mixin.out", ".cache",

        // Maps, emotes and recordings
        "xaero", "journeymap", "Distant_Horizons_server_data", ".bobby", "emotes", "replay_recordings",
        ".replay_cache", "flashback",

        // Graphics settings
        "config/sodium", "config/embeddium", "config/rubidium", "config/iris", "config/oculus",
        "config/euphoria_patcher", "config/DistantHorizons", "config/entityculling", "config/immediatelyfast",
        "config/dynamic_fps", "config/lambdynlights",

        // Interface, sound and controls
        "config/xaero", "config/journeymap", "config/voicechat", "config/sound_physics_remastered",
        "config/presencefootsteps", "config/jei", "config/emi", "config/roughlyenoughitems", "config/jade",
        "config/inventoryprofilesnext", "config/MouseTweaks", "config/malilib", "config/litematica",
        "config/minihud", "config/tweakeroo", "config/skinlayers", "config/notenoughanimations",
        "config/emotecraft", "config/replaymod", "config/modmenu", "config/appleskin", "config/chat_heads",
        "config/watut"
    ];

    private static readonly string[] ProfileFiles =
    [
        "options.txt", "optionsof.txt", "optionsshaders.txt", "hotbar.nbt", "command_history.txt", "usercache.json",
        "usernamecache.json", "patchouli_data.json", "servers.dat_old", "authlib-injector.log",
        "rhino.local.properties"
    ];

    /// <summary>Entries of the set that the profile's whitelist does not have yet.</summary>
    public static StandardWhiteListEntries GetMissing(IGameProfile profile)
    {
        var root = profile.ReleativePath.Replace('\\', '/').Trim('/');

        return new StandardWhiteListEntries(
            Except(ProfileFolders.Select(folder => $"{root}/{folder}").Append(SkinCache),
                profile.FolderWhiteList?.Select(folder => folder.Path)),
            Except(ProfileFiles.Select(file => $"{root}/{file}"),
                profile.FileWhiteList?.Select(file => file.Directory)));
    }

    private static string[] Except(IEnumerable<string> entries, IEnumerable<string>? existing)
    {
        var known = (existing ?? []).Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return entries.Where(entry => !known.Contains(Normalize(entry))).ToArray();
    }

    private static string Normalize(string path)
    {
        return path.Trim().Replace('\\', '/').Trim('/');
    }
}

public sealed record StandardWhiteListEntries(IReadOnlyList<string> Folders, IReadOnlyList<string> Files);
