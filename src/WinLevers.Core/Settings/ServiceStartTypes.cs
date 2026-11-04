namespace WinLevers.Core.Settings;

/// <summary>The start types a service can have, as WinLevers stores them.</summary>
/// <remarks>
/// Strings rather than the Service Control Manager's numbers, because
/// "delayed automatic" is not a number of its own: it is Automatic plus a
/// separate flag, and a revert has to put both back.
/// </remarks>
public static class ServiceStartTypes
{
    /// <summary>Loaded by the boot loader. Drivers only.</summary>
    public const string Boot = "Boot";

    /// <summary>Started during kernel initialisation. Drivers only.</summary>
    public const string System = "System";

    /// <summary>Started at boot.</summary>
    public const string Automatic = "Automatic";

    /// <summary>Started shortly after boot.</summary>
    public const string AutomaticDelayed = "AutomaticDelayed";

    /// <summary>Started when something asks for it.</summary>
    public const string Manual = "Manual";

    /// <summary>Never started.</summary>
    public const string Disabled = "Disabled";

    /// <summary>Every start type, in the Service Control Manager's order.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Boot, System, Automatic, AutomaticDelayed, Manual, Disabled];

    /// <summary>Whether a string is one of these.</summary>
    public static bool IsKnown(string? value) => value is not null && All.Contains(value);
}
