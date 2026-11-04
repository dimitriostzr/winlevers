using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Tweaks;

/// <summary>One registry value a tweak sets.</summary>
/// <param name="Hive">HKCU or HKLM.</param>
/// <param name="Key">The key, under the hive.</param>
/// <param name="Name">The value's name; empty for the key's default value.</param>
/// <param name="On">What the tweak writes.</param>
/// <param name="Off">What turning it off writes; null deletes the value, which is Windows' own default.</param>
public sealed record TweakValue(RegistryHive Hive, string Key, string Name, RegistryValue On, RegistryValue? Off)
{
    /// <summary>For a service's start type rather than a registry value, the service's name; null otherwise.</summary>
    /// <remarks>
    /// Changed through the Service Control Manager, as the Services page does,
    /// not by writing the service's registry key, so the change takes effect
    /// the way Windows' own tools make it and protected services refuse
    /// cleanly. <see cref="Hive"/> is HKLM, so it asks for administrator rights.
    /// </remarks>
    public string? ServiceName { get; init; }

    /// <summary>Where it lives: a registry value, or a service's start type.</summary>
    public SettingAddress Address => ServiceName is { } service
        ? SettingAddress.Service(service)
        : SettingAddress.Registry(Hive, Key, Name);

    /// <summary>"HKCU\Software\...\Name = 1" or "Service DiagTrack: Disabled", for the tooltip and the report.</summary>
    public string Describe() => ServiceName is { } service
        ? $"Service {service}: {On.Data}"
        : $@"{(Hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU")}\{Key}\{(Name.Length == 0 ? "(Default)" : Name)} = {On.Data}";
}

/// <summary>A known change to how Windows behaves, as one or more registry values.</summary>
/// <param name="Id">Its stable id.</param>
/// <param name="Name">"Show file extensions".</param>
/// <param name="Description">What it does, and what to expect.</param>
/// <param name="Category">Explorer, Taskbar, Start and tips, Search, Notifications, Privacy, Security, Network, Services, Appearance, System, Gaming.</param>
/// <param name="Values">What it sets.</param>
public sealed record Tweak(string Id, string Name, string Description, string Category, IReadOnlyList<TweakValue> Values)
{
    /// <summary>Whether it writes under HKLM, so applies to everyone on the PC.</summary>
    public LeverScope Scope => Values.Any(v => v.Hive == RegistryHive.LocalMachine) ? LeverScope.Machine : LeverScope.User;

    /// <summary>Whether writing it needs administrator rights: it writes under HKLM, or sets a policy, which Windows protects even in HKCU.</summary>
    public bool NeedsAdmin => Values.Any(v => v.Hive == RegistryHive.LocalMachine || SettingAddress.IsPolicyKey(v.Key));

    /// <summary>When it shows: at once, after Explorer restarts, or after signing in again.</summary>
    public string Takes { get; init; } = "At once";
}

/// <summary>Whether a tweak is in force.</summary>
public enum TweakState
{
    /// <summary>None of its values are set its way.</summary>
    Off,

    /// <summary>Some are.</summary>
    Partly,

    /// <summary>All are.</summary>
    On,
}

/// <summary>A named set of tweaks to tick together.</summary>
/// <param name="Name">"Quieter Windows".</param>
/// <param name="Description">What it is for.</param>
/// <param name="TweakIds">The tweaks in it.</param>
public sealed record TweakPackage(string Name, string Description, IReadOnlyList<string> TweakIds);

/// <summary>The catalogue: well-known, documented tweaks that turn off as cleanly as they turn on.</summary>
/// <remarks>
/// Left out on purpose: tweaks Windows 11 now blocks or resets (hiding
/// Widgets, the classic context menu, whose undo would leave a key behind),
/// and anything that switches off security or updates.
/// </remarks>
public static class TweakCatalog
{
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Content = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
    private const string SearchSettings = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static TweakValue User(string key, string name, RegistryValue on, RegistryValue? off) => new(RegistryHive.CurrentUser, key, name, on, off);

    private static TweakValue Machine(string key, string name, RegistryValue on, RegistryValue? off) => new(RegistryHive.LocalMachine, key, name, on, off);

    // A service set to a start type, and put back to the one Windows 11
    // gives it. Never deleted: a service always has a start type.
    private static TweakValue Service(string service, string on, string windowsDefault) =>
        new(RegistryHive.LocalMachine, service, SettingAddress.ServiceStartType, S(on), S(windowsDefault)) { ServiceName = service };

    private const string Disabled = ServiceStartTypes.Disabled;
    private const string Manual = ServiceStartTypes.Manual;
    private const string Automatic = ServiceStartTypes.Automatic;
    private const string Delayed = ServiceStartTypes.AutomaticDelayed;
    private const string Notifications = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
    private const string Push = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";

    private static RegistryValue D(int value) => RegistryValue.DWord(value);

    private static RegistryValue S(string value) => RegistryValue.String(value);

    /// <summary>Every tweak, by category.</summary>
    /// <remarks>
    /// Where Windows keeps a value of its own when the setting is at its
    /// default, Off writes that value back; where the default is "absent",
    /// Off deletes it. Policies (keys under Policies) make Settings say some
    /// settings are managed by your organisation, which is how Windows shows a
    /// policy; turning the tweak off removes the policy and the message.
    /// </remarks>
    public static IReadOnlyList<Tweak> All { get; } =
    [
        // Explorer
        new("explorer.extensions", "Show file extensions", "Shows .exe, .pdf and the rest, so a file named invoice.pdf.exe cannot pass for a document.", "Explorer",
            [User(Advanced, "HideFileExt", D(0), D(1))]),
        new("explorer.hidden", "Show hidden files", "Shows files and folders marked hidden, such as AppData. Protected Windows files stay hidden.", "Explorer",
            [User(Advanced, "Hidden", D(1), D(2))]),
        new("explorer.superhidden", "Show protected operating system files", "Shows files Windows protects, such as desktop.ini and pagefile.sys. Useful when tracking down what takes space; leave them alone.", "Explorer",
            [User(Advanced, "ShowSuperHidden", D(1), D(0))]),
        new("explorer.thispc", "Open File Explorer to This PC", "File Explorer opens on your drives instead of Home.", "Explorer",
            [User(Advanced, "LaunchTo", D(1), null)]),
        new("explorer.norecent", "No recent files in Home", "File Explorer's Home and Quick access stop listing the files you opened lately.", "Explorer",
            [User(ExplorerKey, "ShowRecent", D(0), null)]),
        new("explorer.nofrequent", "No frequent folders in Quick access", "Quick access keeps only the folders you pinned.", "Explorer",
            [User(ExplorerKey, "ShowFrequent", D(0), null)]),
        new("explorer.checkboxes", "Tick boxes to select files", "A tick box on each file and folder, to pick several without holding Ctrl.", "Explorer",
            [User(Advanced, "AutoCheckSelect", D(1), D(0))]),
        new("explorer.compact", "Compact view", "Less space between files and folders, as in Windows 10.", "Explorer",
            [User(Advanced, "UseCompactMode", D(1), D(0))]),
        new("explorer.emptydrives", "Show empty drives", "Card readers and DVD drives show in This PC even with nothing in them.", "Explorer",
            [User(Advanced, "HideDrivesWithNoMedia", D(0), D(1))]),
        new("explorer.driveletters", "Drive letters before drive names", "This PC shows \"(C:) Windows\" rather than \"Windows (C:)\".", "Explorer",
            [User(ExplorerKey, "ShowDriveLettersFirst", D(4), null)]) { Takes = "After Explorer restarts" },
        new("explorer.expandnav", "Navigation pane follows the open folder", "The pane on the left expands to the folder you are in.", "Explorer",
            [User(Advanced, "NavPaneExpandToCurrentFolder", D(1), null)]),
        new("explorer.allfolders", "Show all folders in the navigation pane", "The pane lists the desktop, Control Panel and Recycle Bin as well as your drives.", "Explorer",
            [User(Advanced, "NavPaneShowAllFolders", D(1), null)]),
        new("explorer.syncads", "No OneDrive and other sync ads in File Explorer", "Stops File Explorer showing banners that offer OneDrive or Microsoft 365.", "Explorer",
            [User(Advanced, "ShowSyncProviderNotifications", D(0), null)]),
        new("explorer.shortcutname", "No \"- Shortcut\" on new shortcuts", "A new shortcut is named after what it opens, without \" - Shortcut\" at the end.", "Explorer",
            [User(ExplorerKey + @"\NamingTemplates", "ShortcutNameTemplate", S("%s.lnk"), null)]) { Takes = "After Explorer restarts" },

        // Taskbar
        new("explorer.seconds", "Show seconds in the taskbar clock", "The clock shows seconds. Uses a little more power on laptops.", "Taskbar",
            [User(Advanced, "ShowSecondsInSystemClock", D(1), null)]),
        new("taskbar.endtask", "End task from the taskbar", "Right-clicking an app on the taskbar offers End task, to close one that has stopped responding.", "Taskbar",
            [User(Advanced + @"\TaskbarDeveloperSettings", "TaskbarEndTask", D(1), null)]),
        new("taskbar.left", "Taskbar icons on the left", "Puts the Start button and apps at the left, as before Windows 11.", "Taskbar",
            [User(Advanced, "TaskbarAl", D(0), null)]),
        new("taskbar.taskview", "Hide the Task view button", "Removes the Task view button; Win+Tab still opens it.", "Taskbar",
            [User(Advanced, "ShowTaskViewButton", D(0), null)]),
        new("taskbar.search", "Hide the search box", "Removes search from the taskbar; typing after pressing Start still searches.", "Taskbar",
            [User(@"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", D(0), null)]),
        new("taskbar.nevercombine", "Never combine taskbar buttons", "Each window gets its own button with its title, on every display. Needs Windows 11 23H2 or later.", "Taskbar",
            [User(Advanced, "TaskbarGlomLevel", D(2), null), User(Advanced, "MMTaskbarGlomLevel", D(2), null)]),
        new("taskbar.lastactive", "Clicking an app opens its last window", "With several windows of one app, clicking its button goes straight to the one you used last instead of showing them all.", "Taskbar",
            [User(Advanced, "LastActiveClick", D(1), null)]) { Takes = "After Explorer restarts" },
        new("taskbar.nobadges", "No badges on taskbar apps", "Apps stop showing unread counts and other badges on their buttons.", "Taskbar",
            [User(Advanced, "TaskbarBadges", D(0), null)]),

        // Start and tips
        new("start.suggestions", "No app suggestions in Start", "Stops Start suggesting apps to install.", "Start and tips",
            [User(Content, "SubscribedContent-338388Enabled", D(0), null), User(Content, "SystemPaneSuggestionsEnabled", D(0), null)]),
        new("start.recommendations", "No recommendations in Start", "Start stops recommending tips, shortcuts and new apps.", "Start and tips",
            [User(Advanced, "Start_IrisRecommendations", D(0), null)]),
        new("start.recentitems", "No recently opened items", "Start, Jump Lists and File Explorer stop listing what you opened lately.", "Start and tips",
            [User(Advanced, "Start_TrackDocs", D(0), null)]),
        new("start.mostused", "No most used apps", "Windows stops keeping track of which apps you start, so Start cannot list the most used.", "Start and tips",
            [User(Advanced, "Start_TrackProgs", D(0), null)]),
        new("start.account", "No account notifications in Start", "Stops Start nagging about your Microsoft account, backup and OneDrive.", "Start and tips",
            [User(Advanced, "Start_AccountNotifications", D(0), null)]),
        new("start.tips", "No tips and suggestions", "Stops the tips Windows shows while you use it.", "Start and tips",
            [User(Content, "SubscribedContent-338389Enabled", D(0), null), User(Content, "SoftLandingEnabled", D(0), null)]),
        new("start.welcome", "No welcome screen after updates", "Windows stops showing what is new, and offers, after a big update.", "Start and tips",
            [User(Content, "SubscribedContent-310093Enabled", D(0), null)]),
        new("start.finishsetup", "No \"Let's finish setting up\" screen", "Stops the full-screen reminder to set up Microsoft services.", "Start and tips",
            [User(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", D(0), null)]),
        new("start.silentapps", "No apps installed without asking", "Stops Windows quietly installing suggested apps and games, and putting back the ones that came with the PC.", "Start and tips",
            [User(Content, "SilentInstalledAppsEnabled", D(0), null), User(Content, "PreInstalledAppsEnabled", D(0), null), User(Content, "OemPreInstalledAppsEnabled", D(0), null)]),
        new("start.lockscreen", "No fun facts and ads on the lock screen", "Keeps the lock screen to your picture.", "Start and tips",
            [User(Content, "RotatingLockScreenOverlayEnabled", D(0), null), User(Content, "SubscribedContent-338387Enabled", D(0), null)]),
        new("start.settings", "No suggestions in Settings", "Stops Settings suggesting content and offers.", "Start and tips",
            [User(Content, "SubscribedContent-338393Enabled", D(0), null), User(Content, "SubscribedContent-353694Enabled", D(0), null), User(Content, "SubscribedContent-353696Enabled", D(0), null)]),

        // Search
        new("start.websearch", "No web results in Start search", "Searching from Start looks only at this PC, not Bing.", "Search",
            [User(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", D(1), null)]) { Takes = "After Explorer restarts" },
        new("search.highlights", "No search highlights", "Search stops showing the day's events and trending searches.", "Search",
            [User(SearchSettings, "IsDynamicSearchBoxEnabled", D(0), null)]),
        new("search.cloud", "Search leaves your online accounts out", "Search no longer looks in your Microsoft, work or school account's OneDrive, Outlook and Bing.", "Search",
            [User(SearchSettings, "IsMSACloudSearchEnabled", D(0), null), User(SearchSettings, "IsAADCloudSearchEnabled", D(0), null)]),
        new("search.history", "No search history on this PC", "Search stops remembering what you searched for here.", "Search",
            [User(SearchSettings, "IsDeviceSearchHistoryEnabled", D(0), null)]),

        // Notifications
        new("notifications.off", "No notifications at all", "Apps and Windows stop showing notifications. Each app can still be switched on its own on the Notifications page.", "Notifications",
            [User(Push, "ToastEnabled", D(0), null)]) { Takes = "After signing in again" },
        new("notifications.lockscreen", "No notifications on the lock screen", "Notifications wait until you sign in, so what they say is not shown to whoever is at the PC.", "Notifications",
            [User(Notifications, "NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK", D(0), null), User(Push, "LockScreenToastEnabled", D(0), null)]),
        new("notifications.sounds", "No notification sounds", "Notifications arrive without a sound.", "Notifications",
            [User(Notifications, "NOC_GLOBAL_SETTING_ALLOW_NOTIFICATION_SOUND", D(0), null)]),

        // Privacy
        new("privacy.adid", "No advertising ID", "Apps cannot use an ID to show you personalised ads.", "Privacy",
            [User(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", D(0), null)]),
        new("privacy.tailored", "No tailored experiences", "Microsoft does not use diagnostic data to personalise tips and offers.", "Privacy",
            [User(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", D(0), null)]),
        new("privacy.activity", "No activity history", "Windows does not keep or send a history of the apps and files you use.", "Privacy",
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", D(0), null), Machine(@"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", D(0), null)]),
        new("privacy.diagnostics", "Send only required diagnostic data", "Windows sends Microsoft the minimum it needs to keep Windows secure and up to date, and nothing optional. Set as a policy.", "Privacy",
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", D(1), null)]),
        new("privacy.feedback", "Never ask for feedback", "Windows stops popping up questions about how it is doing.", "Privacy",
            [User(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", D(0), null)]),
        new("privacy.inking", "No inking and typing personalisation", "Windows stops collecting what you type and write by hand, and your contacts, to build a personal dictionary.", "Privacy",
            [User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", D(1), D(0)), User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", D(1), D(0)), User(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", D(0), D(1))]),
        new("privacy.typinginsights", "No typing insights", "Windows stops keeping statistics on how you type.", "Privacy",
            [User(@"Software\Microsoft\input\Settings", "InsightsEnabled", D(0), null)]),
        new("privacy.languages", "Websites cannot see your language list", "Sites are not told which languages you have installed, one less detail for fingerprinting.", "Privacy",
            [User(@"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", D(1), null)]),
        new("privacy.recall", "No Recall snapshots", "Recall does not save snapshots of your screen. Matters only on Copilot+ PCs; set as a policy.", "Privacy",
            [User(@"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", D(1), null)]),

        // Security: each closes a door; none turns protection off.
        new("security.autorun", "No AutoRun from any drive", "A USB stick or disc cannot start a program by itself when it is put in.", "Security",
            [User(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun", D(255), null)]) { Takes = "After Explorer restarts" },
        new("security.autoplay", "No AutoPlay", "Windows stops asking what to do with each drive, phone or camera you plug in.", "Security",
            [User(ExplorerKey + @"\AutoplayHandlers", "DisableAutoplay", D(1), D(0))]),
        new("security.scripthost", "No Windows Script Host", "Stops .vbs and .js files running when double-clicked, a common way in for malware. Some older sign-in scripts and installers need it.", "Security",
            [User(@"Software\Microsoft\Windows Script Host\Settings", "Enabled", D(0), null)]),
        new("security.remoteassist", "No Remote Assistance", "Nobody can be invited to see or control this PC through Remote Assistance. Quick Assist is not affected.", "Security",
            [Machine(@"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", D(0), D(1))]),

        // Network
        new("network.wpad", "No automatic proxy discovery", "Windows stops looking on the network for a proxy to use (WPAD), which a rogue device on public Wi-Fi can answer. Workplaces that hand out a proxy this way need it.", "Network",
            [User(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings\Wpad", "WpadOverride", D(1), null)]),
        new("network.llmnr", "No LLMNR name guessing", "Windows stops asking every device on the network for names DNS does not know, an easy way for someone nearby to pose as a server. Set as a policy.", "Network",
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", D(0), null)]),
        new("network.preferipv4", "Prefer IPv4 over IPv6", "Where a name has both, Windows connects over IPv4 first. Helps with networks whose IPv6 is broken; IPv6 still works. Microsoft's own recommended setting for this.", "Network",
            [Machine(@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", D(0x20), null)]) { Takes = "From the next restart" },
        new("network.throttling", "No network throttling for media", "Windows stops holding back network traffic while audio or video plays, which some games and transfers notice.", "Network",
            [Machine(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", D(-1), D(10))]) { Takes = "From the next restart" },

        // Services: each set to Disabled; off puts Windows 11's own start type back.
        new("services.telemetry", "No telemetry service", "Stops Connected User Experiences and Telemetry, the service that sends diagnostic data to Microsoft.", "Services",
            [Service("DiagTrack", Disabled, Automatic)]),
        new("services.wappush", "No device management push service", "Stops the WAP push message service. Work or school PCs managed by Intune need it; leave it on those.", "Services",
            [Service("dmwappushservice", Disabled, Manual)]),
        new("services.maps", "No offline maps service", "Stops Downloaded Maps Manager. Offline maps in the Maps app stop updating.", "Services",
            [Service("MapsBroker", Disabled, Delayed)]),
        new("services.xbox", "No Xbox services", "Stops the Xbox sign-in, game save, networking and accessory services. Xbox and Game Pass games, and Xbox controller settings, need them.", "Services",
            [Service("XblAuthManager", Disabled, Manual), Service("XblGameSave", Disabled, Manual), Service("XboxNetApiSvc", Disabled, Manual), Service("XboxGipSvc", Disabled, Manual)]),
        new("services.retaildemo", "No retail demo service", "Stops the service that runs shop display mode.", "Services",
            [Service("RetailDemo", Disabled, Manual)]),
        new("services.errorreporting", "No error reporting service", "Windows stops sending crash reports to Microsoft, and stops looking for solutions to them.", "Services",
            [Service("WerSvc", Disabled, Manual)]),
        new("services.printing", "No printing service", "Stops Print Spooler. Nothing on this PC can print, not even to PDF, and a service attacks have often aimed at is closed. For PCs that never print.", "Services",
            [Service("Spooler", Disabled, Automatic)]),
        new("services.location", "No location service", "Stops the Geolocation service, so no app can find where the PC is, whatever its permission says.", "Services",
            [Service("lfsvc", Disabled, Manual)]),
        new("services.mediasharing", "No Windows Media Player sharing", "Stops sharing your music and videos with other devices through Windows Media Player.", "Services",
            [Service("WMPNetworkSvc", Disabled, Manual)]),
        new("services.insider", "No Windows Insider service", "Stops the Windows Insider service. The PC cannot join or stay in the Insider programme.", "Services",
            [Service("wisvc", Disabled, Manual)]),
        new("services.sharing", "No internet sharing or mobile hotspot", "Stops Internet Connection Sharing and the Mobile hotspot service, so this PC cannot share its connection.", "Services",
            [Service("SharedAccess", Disabled, Manual), Service("icssvc", Disabled, Manual)]),
        new("services.remotedesktop", "No Remote Desktop host", "Stops Remote Desktop Services, so nobody can connect to this PC with Remote Desktop. Connecting from this PC to others still works.", "Services",
            [Service("TermService", Disabled, Manual)]),
        new("services.upnp", "No UPnP device discovery", "Stops SSDP Discovery and UPnP Device Host. Finding media players and some printers on the network, and casting to them, can stop working.", "Services",
            [Service("SSDPSRV", Disabled, Manual), Service("upnphost", Disabled, Manual)]),
        new("services.parental", "No parental controls service", "Stops the Parental Controls service. Microsoft Family Safety limits on this PC stop working.", "Services",
            [Service("WpcMonSvc", Disabled, Manual)]),
        new("services.payments", "No NFC payments service", "Stops the Payments and NFC manager. Tap-to-pay from this PC stops working.", "Services",
            [Service("SEMgrSvc", Disabled, Manual)]),

        // Appearance
        new("appearance.darkapps", "Dark mode for apps", "Apps that follow Windows use their dark colours.", "Appearance",
            [User(Personalize, "AppsUseLightTheme", D(0), D(1))]) { Takes = "After signing in again" },
        new("appearance.darkwindows", "Dark mode for Windows", "The taskbar, Start and notifications use dark colours.", "Appearance",
            [User(Personalize, "SystemUsesLightTheme", D(0), D(1))]) { Takes = "After signing in again" },
        new("appearance.notransparency", "No transparency effects", "Start, the taskbar and windows are solid rather than see-through. Can help on slower PCs.", "Appearance",
            [User(Personalize, "EnableTransparency", D(0), D(1))]) { Takes = "After signing in again" },
        new("appearance.accenttitle", "Accent colour on title bars", "Title bars and window borders take your accent colour.", "Appearance",
            [User(@"Software\Microsoft\Windows\DWM", "ColorPrevalence", D(1), D(0))]) { Takes = "After signing in again" },
        new("appearance.wallpaperquality", "Full-quality desktop picture", "Windows stops recompressing a JPEG desktop picture to 85% quality. Takes effect when you next set the picture.", "Appearance",
            [User(@"Control Panel\Desktop", "JPEGImportQuality", D(100), null)]),

        // System
        new("system.longpaths", "Allow long file paths", "Lets programs that support it use paths longer than 260 characters, as deep node_modules folders need.", "System",
            [Machine(@"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", D(1), D(0))]),
        new("system.clipboard", "Clipboard history", "Win+V shows the last things you copied, not only the last one.", "System",
            [User(@"Software\Microsoft\Clipboard", "EnableClipboardHistory", D(1), null)]),
        new("system.printer", "Windows does not change your default printer", "The default printer stays the one you chose, instead of the one you used last.", "System",
            [User(@"Software\Microsoft\Windows NT\CurrentVersion\Windows", "LegacyDefaultPrinterMode", D(1), D(0))]),
        new("system.verbose", "Detailed start-up and shut-down messages", "Windows says what it is doing while it starts and stops, which helps find what is slow.", "System",
            [Machine(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "VerboseStatus", D(1), null)]) { Takes = "From the next restart" },
        new("system.stopdetails", "Details on a blue screen", "A stop error shows the error's parameters, which helps when looking up what went wrong.", "System",
            [Machine(@"SYSTEM\CurrentControlSet\Control\CrashControl", "DisplayParameters", D(1), null)]),
        new("system.fastboot", "Turn off Fast Startup", "Shut down really shuts down, instead of half-hibernating. Helps with dual booting and with drivers and updates that need a clean start; starting takes a few seconds longer.", "System",
            [Machine(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", D(0), D(1))]) { Takes = "From the next shut-down" },
        new("system.hibernatemenu", "Hibernate in the power menu", "Adds Hibernate next to Sleep and Shut down, when this PC can hibernate.", "System",
            [Machine(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FlyoutMenuSettings", "ShowHibernateOption", D(1), null)]),
        new("system.startupdelay", "No delay for apps at sign-in", "Apps that start when you sign in start at once, instead of Windows holding them back for a few seconds.", "System",
            [User(ExplorerKey + @"\Serialize", "StartupDelayInMSec", D(0), null)]) { Takes = "From the next sign-in" },
        new("system.menudelay", "Menus open faster", "Submenus open after 0.1 seconds of hovering instead of 0.4.", "System",
            [User(@"Control Panel\Desktop", "MenuShowDelay", S("100"), S("400"))]) { Takes = "After signing in again" },
        new("system.fastshutdown", "Shut down a little faster", "Windows waits 2 seconds rather than 5 for services to stop when shutting down.", "System",
            [Machine(@"SYSTEM\CurrentControlSet\Control", "WaitToKillServiceTimeout", S("2000"), S("5000"))]) { Takes = "From the next restart" },
        new("system.peerupdates", "Share updates only on your own network", "Delivery Optimization still shares Windows updates between PCs on your network, but no longer with PCs on the internet. Set as a policy.", "System",
            [Machine(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", D(1), null)]),
        new("system.mouseaccel", "No mouse acceleration", "The pointer moves the same distance however fast you move the mouse.", "System",
            [User(@"Control Panel\Mouse", "MouseSpeed", S("0"), S("1")), User(@"Control Panel\Mouse", "MouseThreshold1", S("0"), S("6")), User(@"Control Panel\Mouse", "MouseThreshold2", S("0"), S("10"))]) { Takes = "After signing in again" },
        new("system.stickykeys", "No Sticky Keys prompt", "Pressing Shift five times no longer asks to turn on Sticky Keys.", "System",
            [User(@"Control Panel\Accessibility\StickyKeys", "Flags", S("506"), S("510"))]) { Takes = "After signing in again" },

        // Gaming
        new("gaming.dvr", "No background game recording", "Turns off Game DVR's background recording, which costs some performance in games.", "Gaming",
            [User(@"System\GameConfigStore", "GameDVR_Enabled", D(0), D(1)), User(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", D(0), null)]),
        new("gaming.xboxbutton", "Xbox button does not open Game Bar", "Pressing the Xbox button on a controller no longer opens Game Bar.", "Gaming",
            [User(@"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", D(0), null)]),
    ];

    /// <summary>Ready-made sets.</summary>
    public static IReadOnlyList<TweakPackage> Packages { get; } =
    [
        new("Quieter Windows", "No suggestions, recommendations, tips, welcome screens, lock screen ads or silent app installs.",
            ["start.suggestions", "start.recommendations", "start.account", "start.tips", "start.welcome", "start.finishsetup", "start.silentapps", "start.lockscreen", "start.settings", "explorer.syncads"]),
        new("Search this PC only", "No web results, highlights, online accounts or search history.", ["start.websearch", "search.highlights", "search.cloud", "search.history"]),
        new("Privacy basics", "No advertising ID, tailored experiences, activity history, typing collection or feedback questions.",
            ["privacy.adid", "privacy.tailored", "privacy.activity", "privacy.feedback", "privacy.inking", "privacy.typinginsights", "privacy.languages"]),
        new("Safer by default", "File extensions shown, no AutoRun, no AutoPlay, no script host, no Remote Assistance.",
            ["explorer.extensions", "security.autorun", "security.autoplay", "security.scripthost", "security.remoteassist"]),
        new("For developers", "File extensions, hidden files, long paths, End task and clipboard history.", ["explorer.extensions", "explorer.hidden", "system.longpaths", "taskbar.endtask", "system.clipboard"]),
        new("Tidy taskbar", "Icons on the left, without Task view, the search box or badges.", ["taskbar.left", "taskbar.taskview", "taskbar.search", "taskbar.nobadges"]),
        new("Feels faster", "No start-up delay for apps, quicker menus and a quicker shut-down.", ["system.startupdelay", "system.menudelay", "system.fastshutdown"]),
        new("Fewer background services", "No telemetry, error reporting, retail demo, offline maps, media sharing or Insider services.",
            ["services.telemetry", "services.errorreporting", "services.retaildemo", "services.maps", "services.mediasharing", "services.insider"]),
        new("Quieter notifications", "No notifications on the lock screen, no sounds, no tips.", ["notifications.lockscreen", "notifications.sounds", "start.tips"]),
        new("Safer on public networks", "No proxy discovery, no LLMNR, no sharing, no UPnP, no Remote Desktop host.",
            ["network.wpad", "network.llmnr", "services.sharing", "services.upnp", "services.remotedesktop"]),
    ];
}

/// <summary>Reads a tweak's state and plans turning tweaks on or off as one batch.</summary>
public static class TweakPlanner
{
    /// <summary>The lever id a tweak's writes are journaled under.</summary>
    public static string LeverIdFor(Tweak tweak) => $"tweak.{tweak.Id}";

    /// <summary>Whether a tweak is on, off or partly on, among the values this PC has.</summary>
    public static TweakState StateOf(Tweak tweak, ISettingStore store)
    {
        var present = tweak.Values.Where(v => IsPresent(store, v)).ToList();
        var on = present.Count(v => Equals(Read(store, v), v.On));
        return on == 0 ? TweakState.Off : on == present.Count ? TweakState.On : TweakState.Partly;
    }

    /// <summary>Whether this PC has what a tweak changes: false only when every value is a service that is not installed.</summary>
    public static bool IsAvailable(Tweak tweak, ISettingStore store) => tweak.Values.Any(v => IsPresent(store, v));

    // A registry value can always be written; a service must exist.
    private static bool IsPresent(ISettingStore store, TweakValue value) => value.ServiceName is null || Read(store, value) is not null;

    /// <summary>One batch that turns the tweaks on, or off, skipping values already there.</summary>
    public static BatchPlan Plan(IEnumerable<Tweak> tweaks, bool on, ISettingStore store)
    {
        var ops = new List<WriteOp>();
        var rejections = new List<PlanRejection>();

        foreach (var tweak in tweaks.DistinctBy(t => t.Id))
        {
            var before = ops.Count;

            var missing = 0;

            foreach (var value in tweak.Values)
            {
                var current = Read(store, value);
                var target = on ? value.On : value.Off;

                if (value.ServiceName is not null && current is null)
                {
                    missing++;
                    continue;
                }

                if (!Equals(current, target))
                {
                    ops.Add(new WriteOp(LeverIdFor(tweak), new AppKey($"tweak:{tweak.Id}"), tweak.Name,
                        value.ServiceName is not null ? LeverScope.Machine : ScopeOf(value.Hive, value.Key),
                        value.ServiceName is { } service ? $"Service {service}" : $@"{(value.Hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU")}\{value.Key}",
                        value.Address, current, target));
                }
            }

            if (ops.Count == before && missing == tweak.Values.Count)
            {
                rejections.Add(new PlanRejection(LeverIdFor(tweak), new AppKey($"tweak:{tweak.Id}"), tweak.Name, RejectionReason.NotApplicable, "This PC does not have it."));
            }
            else if (ops.Count == before)
            {
                rejections.Add(new PlanRejection(LeverIdFor(tweak), new AppKey($"tweak:{tweak.Id}"), tweak.Name, RejectionReason.AlreadyAtTarget, on ? "Already on." : "Already off."));
            }
        }

        return new BatchPlan(ops, rejections, new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Select(o => o.AppKey).Distinct().Count(),
            NotApplicableAppCount: 0,
            AlreadyAtTargetCount: rejections.Count,
            UnrecognisedCount: 0,
            SystemComponentAppCount: 0))
        {
            MachineFirst = ops.Any(o => o.Scope == LeverScope.Machine),
        };
    }

    /// <summary>One batch that applies an imported .reg file's values, skipping those already set.</summary>
    /// <param name="file">The file's name, for History.</param>
    /// <param name="entries">The values it sets or deletes.</param>
    /// <param name="store">Where the current values are read.</param>
    public static BatchPlan PlanImport(string file, IEnumerable<RegEntry> entries, ISettingStore store)
    {
        var ops = new List<WriteOp>();
        var same = 0;

        foreach (var entry in entries)
        {
            var current = Read(store, new TweakValue(entry.Hive, entry.Key, entry.Name, RegistryValue.DWord(0), null));

            if (Equals(current, entry.Value))
            {
                same++;
                continue;
            }

            ops.Add(new WriteOp("tweak.import", new AppKey($"regfile:{file}"), file,
                ScopeOf(entry.Hive, entry.Key),
                $@"{(entry.Hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU")}\{entry.Key}",
                SettingAddress.Registry(entry.Hive, entry.Key, entry.Name), current, entry.Value));
        }

        return new BatchPlan(ops, [], new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Count > 0 ? 1 : 0,
            NotApplicableAppCount: 0,
            AlreadyAtTargetCount: same,
            UnrecognisedCount: 0,
            SystemComponentAppCount: 0))
        {
            MachineFirst = ops.Any(o => o.Scope == LeverScope.Machine),
        };
    }

    // Machine scope routes a write through the administrator helper: HKLM
    // always, and an HKCU policy, which only administrators may write.
    private static LeverScope ScopeOf(RegistryHive hive, string key) =>
        hive == RegistryHive.LocalMachine || SettingAddress.IsPolicyKey(key) ? LeverScope.Machine : LeverScope.User;

    private static RegistryValue? Read(ISettingStore store, TweakValue value)
    {
        try
        {
            return store.Read(value.Address);
        }
        catch (Exception exception) when (exception is RegistryAccessDeniedException or SettingAccessException)
        {
            return null;
        }
    }
}
