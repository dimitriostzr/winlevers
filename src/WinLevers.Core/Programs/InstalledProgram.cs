namespace WinLevers.Core.Programs;

/// <summary>Where an installed app comes from, and so how it is removed.</summary>
public enum ProgramSource
{
    /// <summary>A desktop program, registered in an Uninstall key by its installer.</summary>
    Desktop,

    /// <summary>A Microsoft Store or other MSIX package.</summary>
    Store,
}

/// <summary>One installed app, as Settings → Apps → Installed apps would list it.</summary>
/// <param name="Key">Where it is registered; see <see cref="ProgramKey"/>.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Source">Desktop program or package.</param>
public sealed record InstalledProgram(string Key, string Name, ProgramSource Source)
{
    /// <summary>Its publisher, when one was registered.</summary>
    public string? Publisher { get; init; }

    /// <summary>Its version, as registered.</summary>
    public string? Version { get; init; }

    /// <summary>When it was installed, when that was registered.</summary>
    public DateOnly? InstalledOn { get; init; }

    /// <summary>Its size on disk as the installer estimated it; null for packages and installers that did not say.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>Its folder, when known.</summary>
    public string? Location { get; init; }

    /// <summary>Whether it is installed for every user; removing it then needs administrator rights.</summary>
    public bool ForAllUsers { get; init; }

    /// <summary>The command its installer registered to remove it.</summary>
    public string? UninstallCommand { get; init; }

    /// <summary>The command that removes it without questions, when the installer registered one.</summary>
    public string? QuietUninstallCommand { get; init; }

    /// <summary>Windows Installer's product code, for programs installed from an MSI.</summary>
    public string? MsiProductCode { get; init; }

    /// <summary>Whether the installer asked for it not to be removable from Settings.</summary>
    public bool NoRemove { get; init; }

    /// <summary>Whether it is part of Windows and cannot be removed.</summary>
    public bool IsWindowsPart { get; init; }

    /// <summary>The package's full name, for Store packages.</summary>
    public string? PackageFullName { get; init; }

    /// <summary>Whether WinLevers can remove it.</summary>
    public bool CanRemove => !IsWindowsPart && !NoRemove && Source switch
    {
        ProgramSource.Store => PackageFullName is not null,
        _ => MsiProductCode is not null || !string.IsNullOrWhiteSpace(UninstallCommand) || !string.IsNullOrWhiteSpace(QuietUninstallCommand),
    };

    /// <summary>Whether removing it needs administrator rights.</summary>
    public bool NeedsAdministrator => Source == ProgramSource.Desktop && ForAllUsers;
}

/// <summary>The keys that name an installed app: "desktop:HKLM64:&lt;key&gt;", "desktop:HKLM32:&lt;key&gt;", "desktop:HKCU:&lt;key&gt;" or "store:&lt;package full name&gt;".</summary>
/// <remarks>
/// The administrator helper is handed keys, never commands: it reads the
/// uninstall command itself from the machine-wide Uninstall key, which only
/// administrators and installers can write.
/// </remarks>
public static class ProgramKey
{
    /// <summary>Where a desktop program's key lives.</summary>
    public enum Root
    {
        /// <summary>HKLM, 64-bit view.</summary>
        Machine64,

        /// <summary>HKLM, 32-bit view (WOW6432Node).</summary>
        Machine32,

        /// <summary>HKCU.</summary>
        User,
    }

    /// <summary>The key for a desktop program.</summary>
    public static string Desktop(Root root, string keyName) => $"desktop:{Tag(root)}:{keyName}";

    /// <summary>The key for a package.</summary>
    public static string Store(string packageFullName) => $"store:{packageFullName}";

    /// <summary>Reads a desktop key back, or null when it is not one, or names a sub-key path.</summary>
    public static (Root Root, string KeyName)? ParseDesktop(string key)
    {
        var parts = key.Split(':', 3);

        if (parts.Length != 3 || parts[0] != "desktop" || parts[2].Length is 0 or > 255 || parts[2].Contains('\\') || parts[2].Contains('/'))
        {
            return null;
        }

        Root? root = parts[1] switch
        {
            "HKLM64" => Root.Machine64,
            "HKLM32" => Root.Machine32,
            "HKCU" => Root.User,
            _ => null,
        };

        return root is { } r ? (r, parts[2]) : null;
    }

    /// <summary>Reads a package key back, or null when it is not one.</summary>
    public static string? ParseStore(string key) =>
        key.StartsWith("store:", StringComparison.Ordinal) && key.Length > 6 && key.Length < 300 ? key[6..] : null;

    private static string Tag(Root root) => root switch
    {
        Root.Machine64 => "HKLM64",
        Root.Machine32 => "HKLM32",
        _ => "HKCU",
    };
}

/// <summary>Lists what is installed.</summary>
public interface IProgramInventory
{
    /// <summary>Every desktop program and package. Never throws: what could not be read is in the problems.</summary>
    Task<(IReadOnlyList<InstalledProgram> Programs, IReadOnlyList<string> Problems)> ReadAsync(CancellationToken cancellationToken = default);
}
