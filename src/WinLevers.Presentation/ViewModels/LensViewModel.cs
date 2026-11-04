using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Levers;
using WinLevers.Presentation.Scanning;

namespace WinLevers.Presentation.ViewModels;

/// <summary>What kind of sidebar entry a lens is.</summary>
public enum LensKind
{
    /// <summary>The whole app at a glance: what is running, what needs attention, what changed.</summary>
    Home,

    /// <summary>The machine at a glance, and the report export.</summary>
    Dashboard,

    /// <summary>Which apps hold the permissions that matter most, and a way to take them back.</summary>
    Privacy,

    /// <summary>One lever: the grid shows that lever's state per app.</summary>
    Lever,

    /// <summary>Every app, with a column per lever.</summary>
    AllApps,

    /// <summary>User, machine and session environment variables, and the editor.</summary>
    Variables,

    /// <summary>The PATH health check and every PATH entry in search order.</summary>
    Path,

    /// <summary>What installers changed in the environment, and saved profiles.</summary>
    EnvProfiles,

    /// <summary>The registry tweak catalogue.</summary>
    Tweaks,

    /// <summary>Importing a .reg file.</summary>
    RegImport,

    /// <summary>The power plan in use, plugged in and on battery.</summary>
    Power,

    /// <summary>Which apps may show notifications.</summary>
    AppNotifications,

    /// <summary>Every network this PC has joined, public or private.</summary>
    KnownNetworks,

    /// <summary>The profiles kept on this PC.</summary>
    ProfilesLibrary,

    /// <summary>Building or editing a profile.</summary>
    ProfileEditor,

    /// <summary>A profile opened to review and apply.</summary>
    ProfileApply,

    /// <summary>Run entries and Startup folder files: what starts at sign-in.</summary>
    StartupSignIn,

    /// <summary>Every scheduled task.</summary>
    StartupTasks,

    /// <summary>Every service.</summary>
    StartupServices,

    /// <summary>The extensions Explorer loads into itself.</summary>
    StartupShell,

    /// <summary>Who can reach what: listening servers, the internet, connections now.</summary>
    FirewallExposure,

    /// <summary>Every TCP connection, sampled live.</summary>
    FirewallConnections,

    /// <summary>Every Windows Firewall rule.</summary>
    FirewallRules,

    /// <summary>Named sets of firewall rules.</summary>
    FirewallPackages,

    /// <summary>Every USB gadget ever plugged in.</summary>
    UsbHistory,

    /// <summary>Paired Bluetooth devices.</summary>
    Bluetooth,

    /// <summary>App, Store and Windows updates.</summary>
    Updates,

    /// <summary>Every update WinLevers has run.</summary>
    UpdateLog,

    /// <summary>What the last Windows updates changed, against what WinLevers knows.</summary>
    UpdateChanges,

    /// <summary>Installed desktop programs and Store apps.</summary>
    Programs,

    /// <summary>Every app WinLevers uninstalled.</summary>
    ProgramsRemoved,

    /// <summary>Which app opens each file type and link.</summary>
    DefaultApps,

    /// <summary>Defender's protection, scans and intelligence.</summary>
    DefenderOverview,

    /// <summary>Defender's detection history and its analysis.</summary>
    DefenderDetections,

    /// <summary>Defender's event log.</summary>
    DefenderEvents,

    /// <summary>Devices on the local network.</summary>
    NetworkScanner,

    /// <summary>Ping, trace route, look up, check a port.</summary>
    NetworkTools,

    /// <summary>Which DNS each adapter uses, and switching it.</summary>
    NetworkDns,

    /// <summary>The hosts file.</summary>
    NetworkHosts,

    /// <summary>Saved Wi-Fi networks.</summary>
    NetworkWifi,

    /// <summary>Every device Windows has.</summary>
    AllDevices,

    /// <summary>What takes the disk space.</summary>
    StorageSpace,

    /// <summary>What can be cleaned.</summary>
    StorageCleanup,

    /// <summary>System restore points.</summary>
    RestorePoints,

    /// <summary>Windows' event logs, read and analysed.</summary>
    EventLogs,

    /// <summary>The PC's hardware, Windows and addresses.</summary>
    SystemInfo,

    /// <summary>Every write WinLevers made, across all batches.</summary>
    Journal,

    /// <summary>WinLevers' own diagnostic log.</summary>
    AppLog,

    /// <summary>Past batches.</summary>
    History,

    /// <summary>Preferences.</summary>
    Settings,

    /// <summary>What this is, which build, and where it keeps things.</summary>
    About,
}

/// <summary>One entry in the left sidebar.</summary>
/// <remarks>
/// The lever entries carry live counts — "Microphone — 8 allowed · 31 denied ·
/// 104 not set". That line is the design's answer to "which apps are in which
/// state", which is why no separate overview screen exists.
/// </remarks>
public sealed partial class LensViewModel : ObservableObject
{
    private LensViewModel(LensKind kind, string title, ILever? lever)
    {
        Kind = kind;
        Title = title;
        Lever = lever;
    }

    /// <summary>Which kind of entry this is.</summary>
    public LensKind Kind { get; }

    /// <summary>The label in the sidebar.</summary>
    public string Title { get; }

    /// <summary>The lever this lens shows, null for the fixed entries.</summary>
    public ILever? Lever { get; }

    /// <summary>Which sidebar group this belongs to, null for the fixed entries.</summary>
    public LeverCategory? Category => Lever?.Category;

    /// <summary>The main section this page is listed under.</summary>
    public AppSection Section => SectionViewModel.Of(Kind);

    /// <summary>Whether choosing this lens shows the app grid.</summary>
    public bool ShowsGrid => Kind is LensKind.Lever or LensKind.AllApps;

    /// <summary>The icon drawn beside the title.</summary>
    public string Glyph => Lever is null ? LeverIcons.GlyphFor(Kind) : LeverIcons.GlyphFor(Lever);

    /// <summary>The group header drawn above this entry, or empty for none.</summary>
    /// <remarks>
    /// Carried by the first lever of each category, so the sidebar reads as
    /// "Battery" and "Permissions" groups without grouped-list machinery in
    /// the markup. Set once when the sidebar is built, never afterwards.
    /// </remarks>
    public string GroupTitle { get; internal set; } = string.Empty;

    /// <summary>The counts line, refreshed on every scan.</summary>
    [ObservableProperty]
    public partial string CountSummary { get; set; } = string.Empty;

    /// <summary>A lens over one lever.</summary>
    public static LensViewModel For(ILever lever) =>
        new(LensKind.Lever, lever.DisplayName, lever);

    /// <summary>One of the entries that are not levers.</summary>
    public static LensViewModel Fixed(LensKind kind, string title) => new(kind, title, null);

    /// <summary>Recomputes the counts line against a new scan.</summary>
    internal void Refresh(MachineScan scan)
    {
        if (Lever is not null)
        {
            CountSummary = scan.CountsFor(Lever).Summary;
        }
    }
}
