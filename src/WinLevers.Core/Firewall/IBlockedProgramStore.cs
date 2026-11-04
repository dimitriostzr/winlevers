namespace WinLevers.Core.Firewall;

/// <summary>A program the user made a "keep it offline" package for.</summary>
/// <param name="Path">The program's full path.</param>
/// <param name="Inbound">Whether connections to it are blocked as well as from it.</param>
public sealed record BlockedProgram(string Path, bool Inbound)
{
    /// <summary>Its package.</summary>
    public FirewallPackage ToPackage() => FirewallPackages.BlockProgram(Path, Inbound);
}

/// <summary>The packages the user made, kept as the programs they are for.</summary>
/// <remarks>
/// Kept as the inputs, not the rules, so a package is always rebuilt the same
/// way WinLevers builds it today. The rules themselves live in the firewall;
/// losing this list loses only the page's entries, never a rule.
/// </remarks>
public interface IBlockedProgramStore
{
    /// <summary>The programs, in the order they were added.</summary>
    IReadOnlyList<BlockedProgram> Load();

    /// <summary>Replaces the list. A failure is swallowed.</summary>
    void Save(IReadOnlyList<BlockedProgram> programs);
}

/// <summary>An in-memory <see cref="IBlockedProgramStore"/> for tests.</summary>
public sealed class InMemoryBlockedPrograms : IBlockedProgramStore
{
    private List<BlockedProgram> _programs = [];

    /// <inheritdoc/>
    public IReadOnlyList<BlockedProgram> Load() => _programs;

    /// <inheritdoc/>
    public void Save(IReadOnlyList<BlockedProgram> programs) => _programs = [.. programs];
}
