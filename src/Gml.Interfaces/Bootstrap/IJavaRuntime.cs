using System.Collections.Generic;

namespace GmlCore.Interfaces.Bootstrap;

/// <summary>A Java build a profile can run on.</summary>
public interface IJavaRuntime : IBootstrapProgram
{
    /// <summary>True for builds the administrator added, false for the ones Mojang distributes.</summary>
    bool IsCustom { get; }

    /// <summary>
    ///     Platforms that have this build, for example "windows-x64" or "linux". Players on other
    ///     platforms get the game's default Java.
    /// </summary>
    IReadOnlyCollection<string> Platforms { get; }
}
