using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Startup;

/// <summary>Where Windows starts something from.</summary>
public enum StartupKind
{
    /// <summary>A Run or RunOnce registry value, started at sign-in.</summary>
    RunKey,

    /// <summary>A file in a Startup folder, started at sign-in.</summary>
    StartupFolder,

    /// <summary>A Task Scheduler task.</summary>
    ScheduledTask,

    /// <summary>A Windows service.</summary>
    Service,

    /// <summary>A COM extension Explorer loads into itself: a context menu handler, an icon overlay and the like.</summary>
    ShellExtension,
}

/// <summary>Whether an item is set to run.</summary>
public enum StartupState
{
    /// <summary>It runs.</summary>
    Enabled,

    /// <summary>It is switched off and can be switched back on.</summary>
    Disabled,
}

/// <summary>How far a file's digital signature can be trusted.</summary>
public enum SignatureState
{
    /// <summary>Not looked at, or the file could not be read.</summary>
    Unknown,

    /// <summary>Signed, and the signature checks out.</summary>
    Verified,

    /// <summary>Not signed at all.</summary>
    Unsigned,

    /// <summary>Signed, but the signature does not check out: the file was changed, or the certificate is not trusted.</summary>
    Invalid,

    /// <summary>The file is not there.</summary>
    Missing,
}

/// <summary>What WinLevers could learn about the file an item runs.</summary>
/// <param name="Path">The file, as resolved from the command.</param>
/// <param name="Signature">Whether its signature checks out.</param>
/// <param name="Signer">Who signed it, from the certificate, or null.</param>
/// <param name="Company">The company in its version information, or null. Anyone can write anything here.</param>
/// <param name="Description">The file description in its version information, or null.</param>
/// <param name="CreatedUtc">When the file was created on this disk, usually when it was installed.</param>
public sealed record FileFacts(
    string Path,
    SignatureState Signature,
    string? Signer,
    string? Company,
    string? Description,
    DateTimeOffset? CreatedUtc)
{
    /// <summary>Facts for a file that could not be found.</summary>
    public static FileFacts MissingFile(string path) => new(path, SignatureState.Missing, null, null, null, null);
}

/// <summary>The setting that switches an item on and off, and what each state is.</summary>
/// <param name="Address">The setting.</param>
/// <param name="Scope">Whether changing it needs administrator approval.</param>
/// <param name="Disabled">What switches it off.</param>
/// <param name="Enabled">What switches it on; null deletes the setting.</param>
/// <param name="Current">What the setting holds now, null if absent.</param>
public sealed record StartupSwitch(SettingAddress Address, LeverScope Scope, RegistryValue Disabled, RegistryValue? Enabled, RegistryValue? Current);

/// <summary>One thing Windows starts, wherever it comes from.</summary>
/// <param name="Id">Stable across scans: kind, location and name.</param>
/// <param name="Kind">Where Windows starts it from.</param>
/// <param name="Name">What to call it.</param>
/// <param name="Location">Where it is registered, as a person would say it.</param>
/// <param name="Command">What it runs, as registered.</param>
/// <param name="ImagePath">The file that runs, resolved from the command, or null when it cannot be told.</param>
/// <param name="State">Whether it is set to run.</param>
/// <param name="Switch">How to switch it off and on, or null when WinLevers cannot.</param>
public sealed record StartupItem(
    string Id,
    StartupKind Kind,
    string Name,
    string Location,
    string Command,
    string? ImagePath,
    StartupState State,
    StartupSwitch? Switch)
{
    /// <summary>The task's author, or the service's account, where Windows records one.</summary>
    public string? Author { get; init; }

    /// <summary>What the item says about itself: a task's or service's description.</summary>
    public string? Description { get; init; }

    /// <summary>When Windows recorded it: a task's registration date, a key's last write.</summary>
    public DateTimeOffset? RegisteredUtc { get; init; }

    /// <summary>When it runs, such as "At sign-in" or "Automatic".</summary>
    public string? Trigger { get; init; }

    /// <summary>Why it cannot be switched, when <see cref="Switch"/> is null.</summary>
    public string? NoSwitchReason { get; init; }

    /// <summary>What WinLevers learned about the file it runs; filled in after the scan.</summary>
    public FileFacts? File { get; init; }

    /// <summary>Whether it is Microsoft's own, judged from a verified signature only.</summary>
    /// <remarks>
    /// The company field is not enough: anything can claim to be Microsoft
    /// there, and hiding a program that does would be exactly wrong.
    /// </remarks>
    public bool IsMicrosoft => File is { Signature: SignatureState.Verified, Signer: { } signer }
        && signer.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase);

    /// <summary>The earliest date known for it: registration, or else the file's creation.</summary>
    public DateTimeOffset? AddedUtc => RegisteredUtc ?? File?.CreatedUtc;
}
