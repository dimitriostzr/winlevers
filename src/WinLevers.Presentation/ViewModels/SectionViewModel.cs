namespace WinLevers.Presentation.ViewModels;

/// <summary>The main areas of the app, one per entry in the left-most column.</summary>
public enum AppSection
{
    /// <summary>The whole app at a glance.</summary>
    Home,

    /// <summary>The PC itself: hardware, Windows, and network addresses.</summary>
    SystemInfo,

    /// <summary>Disk space: what takes it, and what can be cleaned.</summary>
    Storage,

    /// <summary>Per-app settings: the dashboard, the privacy advisor and every lever.</summary>
    Permissions,

    /// <summary>Environment variables and PATH.</summary>
    Environment,

    /// <summary>Registry tweaks, power settings and .reg import.</summary>
    Tweaks,

    /// <summary>Sets of settings to keep, share and apply.</summary>
    Profiles,

    /// <summary>Everything Windows starts: sign-in entries, scheduled tasks, services and shell extensions.</summary>
    Startup,

    /// <summary>Every scheduled task: what runs on a timer or a trigger, and who put it there.</summary>
    Tasks,

    /// <summary>Windows Firewall: its rules, and packages of rules applied together.</summary>
    Firewall,

    /// <summary>Microsoft Defender: status, scans, detections and its log.</summary>
    Defender,

    /// <summary>The local network: a scanner and single-host tools.</summary>
    Network,

    /// <summary>The hardware this PC has seen: USB gadgets and Bluetooth devices.</summary>
    Devices,

    /// <summary>Installed apps, and removing them.</summary>
    Programs,

    /// <summary>Every app, Store and Windows update, installed from one list.</summary>
    Updates,

    /// <summary>Windows' event logs.</summary>
    Logs,

    /// <summary>Every batch, from any section, and the way to undo it.</summary>
    History,

    /// <summary>Preferences.</summary>
    Settings,

    /// <summary>What this is, which build, and where it keeps things.</summary>
    About,
}

/// <summary>One entry in the left-most column.</summary>
/// <param name="Kind">Which section.</param>
/// <param name="ShortTitle">The label under the icon, short enough for the narrow column.</param>
/// <param name="Title">The heading above the section's pages.</param>
/// <param name="Glyph">A Segoe Fluent Icons codepoint.</param>
/// <remarks>
/// The column holds areas, the next one holds an area's pages. History,
/// Settings and About have one page each, so choosing them shows the page
/// straight away and the middle column steps aside.
/// </remarks>
public sealed record SectionViewModel(AppSection Kind, string ShortTitle, string Title, string Glyph)
{
    /// <summary>Whether the section has pages of its own to choose between.</summary>
    public bool HasPages => Kind is AppSection.Permissions or AppSection.Environment or AppSection.Tweaks or AppSection.Profiles or AppSection.Startup or AppSection.Firewall or AppSection.Defender or AppSection.Network or AppSection.Storage or AppSection.Devices or AppSection.Programs or AppSection.Updates or AppSection.History;

    /// <summary>Whether its pages are few enough to show as tabs above the page rather than in a column beside it.</summary>
    /// <remarks>
    /// Only the per-app area keeps the column: it has a page per lever, thirty
    /// or more, with counts on each. The others have two to four pages, and a
    /// column for those left most of a 270-pixel strip empty.
    /// </remarks>
    public bool UsesTabs => HasPages && Kind != AppSection.Permissions;

    /// <summary>The section a page belongs to.</summary>
    public static AppSection Of(LensKind kind) => kind switch
    {
        LensKind.Variables or LensKind.Path or LensKind.EnvProfiles => AppSection.Environment,
        LensKind.Tweaks or LensKind.Power or LensKind.AppNotifications or LensKind.RegImport => AppSection.Tweaks,
        LensKind.ProfilesLibrary or LensKind.ProfileEditor or LensKind.ProfileApply => AppSection.Profiles,
        LensKind.StartupTasks => AppSection.Tasks,
        LensKind.StartupSignIn or LensKind.StartupServices or LensKind.StartupShell => AppSection.Startup,
        LensKind.FirewallExposure or LensKind.FirewallConnections or LensKind.FirewallRules or LensKind.FirewallPackages => AppSection.Firewall,
        LensKind.DefenderOverview or LensKind.DefenderDetections or LensKind.DefenderEvents => AppSection.Defender,
        LensKind.NetworkScanner or LensKind.NetworkTools or LensKind.NetworkDns or LensKind.NetworkHosts or LensKind.NetworkWifi or LensKind.KnownNetworks => AppSection.Network,
        LensKind.StorageSpace or LensKind.StorageCleanup => AppSection.Storage,
        LensKind.AllDevices or LensKind.UsbHistory or LensKind.Bluetooth => AppSection.Devices,
        LensKind.Programs or LensKind.ProgramsRemoved or LensKind.DefaultApps => AppSection.Programs,
        LensKind.Updates or LensKind.UpdateLog or LensKind.UpdateChanges => AppSection.Updates,
        LensKind.Home => AppSection.Home,
        LensKind.SystemInfo => AppSection.SystemInfo,
        LensKind.History or LensKind.Journal or LensKind.AppLog or LensKind.RestorePoints => AppSection.History,
        LensKind.EventLogs => AppSection.Logs,
        LensKind.Settings => AppSection.Settings,
        LensKind.About => AppSection.About,
        _ => AppSection.Permissions,
    };

    /// <summary>Used by screen readers to name the entry.</summary>
    public override string ToString() => Title;
}
