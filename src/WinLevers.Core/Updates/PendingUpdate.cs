namespace WinLevers.Core.Updates;

/// <summary>Where an update comes from, which is also how it is installed.</summary>
public enum UpdateKind
{
    /// <summary>A desktop app winget knows, updated with winget.</summary>
    App,

    /// <summary>A Microsoft Store app winget knows through its msstore source, updated with winget.</summary>
    Store,

    /// <summary>An update Windows Update offers: Windows itself, drivers, Defender, Office and the like.</summary>
    Windows,
}

/// <summary>One update waiting to be installed.</summary>
/// <param name="Kind">Where it comes from.</param>
/// <param name="Id">winget's package id, or Windows Update's update id.</param>
/// <param name="Name">What it is called.</param>
/// <param name="InstalledVersion">The version on this PC, or null when there is no such thing (a Windows update).</param>
/// <param name="AvailableVersion">The version on offer, or the KB number of a Windows update.</param>
/// <param name="Source">The catalogue it comes from: winget, msstore or Windows Update.</param>
public sealed record PendingUpdate(UpdateKind Kind, string Id, string Name, string? InstalledVersion, string AvailableVersion, string Source)
{
    /// <summary>Size, category and anything else worth a line, or null.</summary>
    public string? Detail { get; init; }

    /// <summary>Whether installing it is likely to ask for a restart.</summary>
    public bool MayRestart { get; init; }

    /// <summary>Whether Windows lists it as optional: not installed unless someone asks.</summary>
    public bool IsOptional { get; init; }

    /// <summary>What it is remembered by, for holds: the kind and the id.</summary>
    public string Key => $"{Kind}:{Id}";

    /// <summary>The job that installs it.</summary>
    public UpdateJob ToJob() => Kind == UpdateKind.Windows
        ? new UpdateJob(UpdateJobKind.WindowsUpdate, Id, null, Name)
        : new UpdateJob(UpdateJobKind.Winget, Id, Source, Name);
}

/// <summary>What a scan found, and what got in its way.</summary>
/// <param name="Updates">The updates found.</param>
/// <param name="Problem">Why the scan could not run or finish, or null.</param>
/// <param name="Note">Something worth knowing that is not a failure, or null.</param>
public sealed record UpdateScan(IReadOnlyList<PendingUpdate> Updates, string? Problem = null, string? Note = null)
{
    /// <summary>A scan that could not run.</summary>
    public static UpdateScan Failed(string problem) => new([], problem);
}

/// <summary>How a job is carried out.</summary>
public enum UpdateJobKind
{
    /// <summary><c>winget upgrade</c> for one package.</summary>
    Winget,

    /// <summary>Download and install one Windows Update update.</summary>
    WindowsUpdate,

    /// <summary>Ask the Microsoft Store to update every app it installed, as Intune does.</summary>
    StoreScan,

    /// <summary>Remove one installed app; the id is a <see cref="Programs.ProgramKey"/>.</summary>
    Uninstall,

    /// <summary>Empty a cleanup category; the id is its key in <see cref="Tools.CleanupCatalog"/>.</summary>
    Cleanup,

    /// <summary>Set an adapter's DNS servers; the id is its interface index, the payload the servers.</summary>
    Dns,

    /// <summary>Write the hosts file; the payload is its text.</summary>
    Hosts,

    /// <summary>Make ("create") or list ("list") restore points.</summary>
    RestorePoint,

    /// <summary>Read a saved Wi-Fi network's key ("key") or forget it ("forget"); the payload is the profile name.</summary>
    Wifi,

    /// <summary>Enable, disable, restart or remove a device, or scan for hardware changes; the id is the instance id, the payload the verb.</summary>
    Device,
}

/// <summary>One thing for the installer to do.</summary>
/// <param name="Kind">How.</param>
/// <param name="Id">The package or update id; for <see cref="UpdateJobKind.StoreScan"/>, <see cref="AllStoreApps"/>.</param>
/// <param name="Source">The winget source, or null.</param>
/// <param name="Name">What to call it while it runs.</param>
public sealed record UpdateJob(UpdateJobKind Kind, string Id, string? Source, string Name)
{
    /// <summary>The id of the Store job.</summary>
    public const string AllStoreApps = "*";

    /// <summary>Whether programs the installer starts, and that were not running before, are closed again afterwards.</summary>
    public bool CloseLaunchedApps { get; init; }

    /// <summary>What a tool job works with: DNS servers, a hosts file's text, a profile name.</summary>
    public string? Payload { get; init; }

    /// <summary>The job that asks the Store to update everything.</summary>
    public static UpdateJob StoreScan { get; } = new(UpdateJobKind.StoreScan, AllStoreApps, null, "Microsoft Store apps");
}

/// <summary>What became of a job.</summary>
public enum UpdateStatus
{
    /// <summary>Under way now. Only ever a progress report, never a final answer.</summary>
    Running,

    /// <summary>Installed.</summary>
    Updated,

    /// <summary>Installed, and Windows needs a restart to finish.</summary>
    RestartNeeded,

    /// <summary>Asked for and accepted, finishing on its own: the Store works in the background.</summary>
    Started,

    /// <summary>Not installed.</summary>
    Failed,

    /// <summary>Not tried: stopped first, or the administrator prompt was declined.</summary>
    Skipped,
}

/// <summary>A job's progress or result.</summary>
/// <param name="Id">The job's id.</param>
/// <param name="Status">What happened.</param>
/// <param name="Message">In words, for the page.</param>
public sealed record UpdateOutcome(string Id, UpdateStatus Status, string Message)
{
    /// <summary>Whether the update went in, or is going in on its own.</summary>
    public bool Succeeded => Status is UpdateStatus.Updated or UpdateStatus.RestartNeeded or UpdateStatus.Started;
}
