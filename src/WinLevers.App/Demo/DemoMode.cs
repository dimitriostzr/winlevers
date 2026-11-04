using Microsoft.Extensions.DependencyInjection;
using WinLevers.Core.Apply;
using WinLevers.Core.Devices;
using WinLevers.Core.Firewall;
using WinLevers.Core.Network;
using WinLevers.Core.Permissions;
using WinLevers.Core.Power;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;
using WinLevers.Core.Tweaks;
using WinLevers.Core.Updates;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Devices;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Home;
using WinLevers.Presentation.Network;
using WinLevers.Presentation.Profiles;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.Startup;
using WinLevers.Presentation.Updates;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Demo;

/// <summary>A made-up PC for screenshots and demonstrations: <c>WinLevers.App.exe --demo</c>.</summary>
/// <remarks>
/// Every source of data the pages in the README show is replaced by one held
/// in memory and filled with plausible, invented contents: a PC called
/// DEMO-PC with a dozen well-known apps, some updates, startup items,
/// devices, networks and firewall rules. Nothing is read from this PC for
/// those pages, and nothing is written to it: the registry, services, power
/// plan, firewall, journal and settings file are all in memory or in a
/// temporary folder. Pages the README does not show may still read the real
/// PC, but write nothing, since every store they would write through is
/// replaced too.
/// </remarks>
internal static class DemoMode
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    /// <summary>Whether the app was started with --demo.</summary>
    public static bool IsOn { get; set; }

    /// <summary>Where --screenshots puts its pictures, or null when it was not asked for.</summary>
    public static string? ScreenshotFolder { get; set; }

    /// <summary>The demo's own folder, emptied at each start.</summary>
    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "WinLevers-demo");

    /// <summary>The demo's settings file.</summary>
    public static string SettingsPath => Path.Combine(Folder, "settings.json");

    /// <summary>A profile as a colleague might send one, for the review page.</summary>
    public static SettingsProfile ColleagueProfile { get; } = new(
        "Support laptops",
        "The settings our help desk laptops use: quieter Windows, tidy taskbar, sleep later on mains.",
        "Alex at the help desk",
        "HELPDESK-01",
        Now.AddDays(-2),
        [
            new ProfileTweak("explorer.extensions", true),
            new ProfileTweak("explorer.hidden", true),
            new ProfileTweak("start.suggestions", true),
            new ProfileTweak("start.recommendations", true),
            new ProfileTweak("taskbar.left", true),
            new ProfileTweak("taskbar.endtask", true),
            new ProfileTweak("security.autoplay", true),
            new ProfileTweak("services.telemetry", true),
        ],
        [
            new ProfilePower("screen.off", true, 1200),
            new ProfilePower("sleep.after", true, 3600),
            new ProfilePower("lid.action", true, 0),
        ],
        ["smb-to-internet", "name-poisoning"],
        []);

    /// <summary>Starts the demo afresh: an empty folder with a settings file that pins a few pages to Home.</summary>
    public static UiSettingsStore Settings()
    {
        try
        {
            if (Directory.Exists(Folder))
            {
                Directory.Delete(Folder, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A demo left open elsewhere; its files are overwritten instead.
        }

        Directory.CreateDirectory(Folder);
        var settings = new UiSettingsStore(SettingsPath);
        settings.Load();
        settings.Current.HomeShortcuts = ["page:FirewallConnections", "page:Tweaks", "page:Power", "page:ProfilesLibrary", "lever:permission.microphone"];
        settings.Save();
        return settings;
    }

    /// <summary>Replaces every data source the README's pages use with the demo's own.</summary>
    /// <remarks>Registered after the real ones, so these are the ones the app gets.</remarks>
    public static void Register(IServiceCollection services)
    {
        var registry = Registry();
        var tasks = new InMemoryScheduledTasks();
        var serviceStore = Services();
        var firewall = Firewall();
        var power = Power();
        var networks = Networks();
        var store = new MachineSettings(registry, tasks, serviceStore, null, firewall, power, networks);

        services.AddSingleton<IRegistry>(registry);
        services.AddSingleton<ISettingStore>(store);
        services.AddSingleton(_ => SqliteApplyJournal.InMemory());
        services.AddSingleton<ISnapshotStore>(new NoSnapshots());
        services.AddSingleton(provider => new ApplyService(store, provider.GetRequiredService<SqliteApplyJournal>(), provider.GetRequiredService<ISnapshotStore>(), null));

        services.AddSingleton<IUpdateLog>(UpdateLog());
        services.AddSingleton(provider => new UpdatesViewModel(new DemoUpdates(), new DemoUpdates(), new NothingInstalled(), new InMemoryUpdateHolds(), provider.GetRequiredService<IUpdateLog>()));
        services.AddSingleton(provider => new FirewallViewModel(firewall, new InMemoryBlockedPrograms()));
        services.AddSingleton<INetworkReader>(new DemoNetwork());
        services.AddSingleton(_ => new BluetoothViewModel(new DemoDevices(), new NoPairing()));
        services.AddSingleton(_ => new AllDevicesViewModel(new DemoDevices(), null));
        services.AddSingleton(_ => new StartupViewModel(new StartupService(() => new StartupScan(StartupItems(), []), new NoStartupHistory())));
        services.AddSingleton(_ => new KnownNetworksViewModel(networks));
        services.AddSingleton(provider => new ProfilesViewModel(
            store,
            provider.GetRequiredService<ShellViewModel>(),
            provider.GetRequiredService<FirewallViewModel>(),
            Library()));
        services.AddSingleton(provider => new ShellViewModel(
            registry,
            provider.GetRequiredService<ApplyService>(),
            isElevated: false,
            features: provider.GetRequiredService<Features>()));
        services.AddSingleton(provider => new HomeViewModel(
            provider.GetRequiredService<UpdatesViewModel>(),
            provider.GetRequiredService<IUpdateLog>(),
            provider.GetRequiredService<FirewallViewModel>(),
            provider.GetRequiredService<HistoryViewModel>(),
            provider.GetRequiredService<BluetoothViewModel>(),
            provider.GetRequiredService<ExposureViewModel>(),
            features: provider.GetRequiredService<Features>())
        {
            MachineName = "DEMO-PC",
        });
    }

    /// <summary>A few batches in History, as if the demo PC had been used for a while; made in memory like everything else.</summary>
    public static void Seed(IServiceProvider provider)
    {
        var apply = provider.GetRequiredService<ApplyService>();
        var store = provider.GetRequiredService<ISettingStore>();
        var tweaks = TweakCatalog.All.Where(t => t.Id is "explorer.extensions" or "explorer.hidden" or "taskbar.endtask" or "start.suggestions" or "start.tips" or "privacy.adid").ToList();

        apply.Apply(TweakPlanner.Plan(tweaks, on: true, store));
        apply.Apply(PowerPlanner.Plan([new PowerChange(PowerCatalog.Find("sleep.after")!, true, 1800)], store));
    }

    private static InMemoryRegistry Registry()
    {
        var registry = new InMemoryRegistry();

        (string Key, string Name, string Publisher, string Folder, string Exe)[] apps =
        [
            ("Zoom", "Zoom Workplace", "Zoom Video Communications, Inc.", @"C:\Program Files\Zoom\bin", "Zoom.exe"),
            ("Slack", "Slack", "Slack Technologies Inc.", @"C:\Program Files\Slack", "slack.exe"),
            ("Discord", "Discord", "Discord Inc.", @"C:\Program Files\Discord", "Discord.exe"),
            ("Firefox", "Mozilla Firefox", "Mozilla", @"C:\Program Files\Mozilla Firefox", "firefox.exe"),
            ("Chrome", "Google Chrome", "Google LLC", @"C:\Program Files\Google\Chrome\Application", "chrome.exe"),
            ("OBS", "OBS Studio", "OBS Project", @"C:\Program Files\obs-studio\bin\64bit", "obs64.exe"),
            ("VLC", "VLC media player", "VideoLAN", @"C:\Program Files\VideoLAN\VLC", "vlc.exe"),
            ("Spotify", "Spotify", "Spotify AB", @"C:\Program Files\Spotify", "Spotify.exe"),
            ("Teams", "Microsoft Teams classic", "Microsoft Corporation", @"C:\Program Files\Teams", "Teams.exe"),
            ("Audacity", "Audacity", "Audacity Team", @"C:\Program Files\Audacity", "Audacity.exe"),
            ("Steam", "Steam", "Valve Corporation", @"C:\Program Files\Steam", "steam.exe"),
            ("Signal", "Signal", "Signal Messenger, LLC", @"C:\Program Files\Signal", "Signal.exe"),
            ("7zip", "7-Zip", "Igor Pavlov", @"C:\Program Files\7-Zip", "7zFM.exe"),
            ("Notepad++", "Notepad++", "Notepad++ Team", @"C:\Program Files\Notepad++", "notepad++.exe"),
        ];

        foreach (var (key, name, publisher, folder, exe) in apps)
        {
            var uninstall = $@"{WinLevers.Core.Inventory.UninstallScan.MachineRoot}\{key}";
            registry.SetValue(RegistryHive.LocalMachine, uninstall, "DisplayName", RegistryValue.String(name));
            registry.SetValue(RegistryHive.LocalMachine, uninstall, "Publisher", RegistryValue.String(publisher));
            registry.SetValue(RegistryHive.LocalMachine, uninstall, "InstallLocation", RegistryValue.String(folder));
            registry.SetValue(RegistryHive.LocalMachine, uninstall, "DisplayIcon", RegistryValue.String($@"{folder}\{exe},0"));
            registry.SetValue(RegistryHive.LocalMachine, uninstall, "DisplayVersion", RegistryValue.String("1.0"));
        }

        // Who may use the microphone, camera and location, with when each last did.
        void Consent(string capability, string exe, string folder, bool allow, int hoursAgo)
        {
            var key = ConsentStorePath.ForDesktop(capability, $@"{folder}\{exe}");
            registry.SetValue(RegistryHive.CurrentUser, key, "Value", RegistryValue.String(allow ? ConsentStoreLever.Allow : ConsentStoreLever.Deny));

            if (hoursAgo >= 0)
            {
                registry.SetValue(RegistryHive.CurrentUser, key, "LastUsedTimeStart", RegistryValue.QWord(Now.AddHours(-hoursAgo).ToFileTime()));
                registry.SetValue(RegistryHive.CurrentUser, key, "LastUsedTimeStop", RegistryValue.QWord(Now.AddHours(-hoursAgo).AddMinutes(25).ToFileTime()));
            }
        }

        var allowMicrophone = new HashSet<string> { "Zoom", "Slack", "Discord", "OBS", "Teams", "Audacity", "Signal", "Chrome", "Firefox" };
        var hours = 2;

        foreach (var (key, _, _, folder, exe) in apps.Take(12))
        {
            Consent("microphone", exe, folder, allowMicrophone.Contains(key), allowMicrophone.Contains(key) ? hours : -1);
            Consent("webcam", exe, folder, key is "Zoom" or "Teams" or "OBS" or "Signal" or "Chrome", key is "Zoom" or "Teams" ? hours + 5 : -1);
            hours += 7;
        }

        Consent("location", "chrome.exe", @"C:\Program Files\Google\Chrome\Application", true, 30);
        Consent("location", "firefox.exe", @"C:\Program Files\Mozilla Firefox", false, -1);

        // Apps that have sent notifications, for the Notifications page.
        foreach (var (id, enabled) in new[]
        {
            ("Microsoft.WindowsStore_8wekyb3d8bbwe!App", true),
            ("Windows.SystemToast.SecurityAndMaintenance", true),
            ("Windows.SystemToast.BackupReminder", false),
            (@"C:/Program Files/Slack/slack.exe", true),
            (@"C:/Program Files/Discord/Discord.exe", false),
            ("Microsoft.Office.OUTLOOK.EXE.15", true),
            ("Windows.Defender.SecurityCenter", true),
        })
        {
            var key = $@"{AppNotifications.Key}\{id}";
            registry.SetValue(RegistryHive.CurrentUser, key, "LastNotificationAddedTime", RegistryValue.QWord(Now.AddHours(-30).ToFileTime()));

            if (!enabled)
            {
                registry.SetValue(RegistryHive.CurrentUser, key, "Enabled", RegistryValue.DWord(0));
            }
        }

        return registry;
    }

    // Every service a tweak names, at Windows 11's own start type.
    private static InMemoryServices Services()
    {
        var services = new InMemoryServices();

        foreach (var value in TweakCatalog.All.SelectMany(t => t.Values).Where(v => v.ServiceName is not null))
        {
            services.Add(value.ServiceName!, value.Off!.AsString()!);
        }

        return services;
    }

    private static InMemoryFirewall Firewall()
    {
        var firewall = new InMemoryFirewall();

        void Rule(string name, string group, FirewallDirection direction, FirewallAction action, string program, string ports) =>
            firewall.Add(new FirewallRule(FirewallRules.Key(name), name, group, direction, action, true, FirewallProfiles.All, program, string.Empty, FirewallRules.Tcp, ports, string.Empty, "*"));

        Rule("Zoom Video Meeting", "Zoom", FirewallDirection.In, FirewallAction.Allow, @"C:\Program Files\Zoom\bin\Zoom.exe", "*");
        Rule("Steam", "Steam", FirewallDirection.In, FirewallAction.Allow, @"C:\Program Files\Steam\steam.exe", "27036");
        Rule("Spotify Music", "Spotify", FirewallDirection.In, FirewallAction.Allow, @"C:\Program Files\Spotify\Spotify.exe", "57621");
        Rule("Remote Desktop - User Mode (TCP-In)", "Remote Desktop", FirewallDirection.In, FirewallAction.Allow, "System", "3389");
        Rule("Block telemetry uploader", "Contoso", FirewallDirection.Out, FirewallAction.Block, @"C:\Program Files\Contoso\uploader.exe", "*");
        firewall.State = new FirewallState(FirewallProfiles.All, FirewallProfiles.Private);
        return firewall;
    }

    private static InMemoryPower Power()
    {
        var power = new InMemoryPower();
        uint[] pluggedIn = [600, 1800, 0, 1200, 1, 1, 1, 0, 1, 1];
        uint[] onBattery = [180, 600, 7200, 600, 1, 1, 1, 2, 1, 0];

        for (var i = 0; i < PowerCatalog.All.Count; i++)
        {
            var setting = PowerCatalog.All[i];
            power.Set(setting.Subgroup, setting.Setting, true, pluggedIn[i % pluggedIn.Length]);
            power.Set(setting.Subgroup, setting.Setting, false, onBattery[i % onBattery.Length]);
        }

        return power;
    }

    private static InMemoryNetworks Networks()
    {
        var networks = new InMemoryNetworks();
        networks.Add(new KnownNetwork(Guid.Parse("6f1d3a52-7a1e-4d8a-9b11-2c0d7e4a9f01"), "Home Wi-Fi", "Home Wi-Fi", NetworkCategory.Private, true, Now.AddYears(-2), Now));
        networks.Add(new KnownNetwork(Guid.Parse("6f1d3a52-7a1e-4d8a-9b11-2c0d7e4a9f02"), "Office", "Office", NetworkCategory.Private, false, Now.AddMonths(-14), Now.AddDays(-3)));
        networks.Add(new KnownNetwork(Guid.Parse("6f1d3a52-7a1e-4d8a-9b11-2c0d7e4a9f03"), "Airport Free WiFi", "Airport Free WiFi", NetworkCategory.Private, false, Now.AddMonths(-5), Now.AddMonths(-5)));
        networks.Add(new KnownNetwork(Guid.Parse("6f1d3a52-7a1e-4d8a-9b11-2c0d7e4a9f04"), "Hotel Guest", "Hotel Guest", NetworkCategory.Public, false, Now.AddMonths(-8), Now.AddMonths(-8)));
        networks.Add(new KnownNetwork(Guid.Parse("6f1d3a52-7a1e-4d8a-9b11-2c0d7e4a9f05"), "Phone hotspot", "Phone hotspot", NetworkCategory.Public, false, Now.AddMonths(-11), Now.AddDays(-20)));
        return networks;
    }

    private static InMemoryUpdateLog UpdateLog()
    {
        var log = new InMemoryUpdateLog();
        log.Append(new UpdateLogEntry(Now.AddDays(-3), "Mozilla Firefox", "Mozilla.Firefox", UpdateKind.App, "winget", "131.0", "132.0", UpdateStatus.Updated, "Updated."));
        log.Append(new UpdateLogEntry(Now.AddDays(-3), "7-Zip", "7zip.7zip", UpdateKind.App, "winget", "24.07", "24.08", UpdateStatus.Updated, "Updated."));
        log.Append(new UpdateLogEntry(Now.AddDays(-1), "Notepad++", "Notepad++.Notepad++", UpdateKind.App, "winget", "8.7", "8.7.1", UpdateStatus.Updated, "Updated."));
        return log;
    }

    private static List<StartupItem> StartupItems()
    {
        StartupItem Item(string id, StartupKind kind, string name, string location, string path, string signer, StartupState state) =>
            new(id, kind, name, location, path, path, state, null)
            {
                File = new FileFacts(path, SignatureState.Verified, signer, signer, name, Now.AddMonths(-6)),
            };

        return
        [
            Item("run:spotify", StartupKind.RunKey, "Spotify", "Run key (you)", @"C:\Program Files\Spotify\Spotify.exe", "Spotify AB", StartupState.Enabled),
            Item("run:discord", StartupKind.RunKey, "Discord", "Run key (you)", @"C:\Program Files\Discord\Discord.exe", "Discord Inc.", StartupState.Disabled),
            Item("run:steam", StartupKind.RunKey, "Steam", "Run key (you)", @"C:\Program Files\Steam\steam.exe", "Valve Corp.", StartupState.Enabled),
            Item("run:zoom", StartupKind.RunKey, "Zoom", "Run key (you)", @"C:\Program Files\Zoom\bin\Zoom.exe", "Zoom Video Communications, Inc.", StartupState.Enabled),
            Item("folder:obs", StartupKind.StartupFolder, "OBS Studio", "Startup folder (you)", @"C:\Program Files\obs-studio\bin\64bit\obs64.exe", "OBS Project", StartupState.Disabled),
            Item("run:teams", StartupKind.RunKey, "Microsoft Teams classic", "Run key (everyone)", @"C:\Program Files\Teams\Teams.exe", "Microsoft Corporation", StartupState.Enabled),
        ];
    }

    private static ProfileLibrary Library()
    {
        var library = new ProfileLibrary(Path.Combine(Folder, "profiles"));
        library.Save(ColleagueProfile);
        library.Save(SettingsProfile.Empty("My gaming PC", "DEMO-PC", Now.AddDays(-9)) with
        {
            Description = "Quiet, fast, nothing in the background while playing.",
            Tweaks = [new ProfileTweak("gaming.dvr", true), new ProfileTweak("services.xbox", false), new ProfileTweak("network.throttling", true)],
            Power = [new ProfilePower("sleep.after", true, 0), new ProfilePower("usb.suspend", true, 0)],
        });
        return library;
    }

    private sealed class NoSnapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "memory://demo";
    }

    private sealed class NothingInstalled : IUpdateInstaller
    {
        public Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop) =>
            Task.FromResult<IReadOnlyList<UpdateOutcome>>([.. jobs.Select(j => new UpdateOutcome(j.Id, UpdateStatus.Skipped, "The demo installs nothing."))]);
    }

    private sealed class DemoUpdates : IAppUpdateFinder, IWindowsUpdateFinder
    {
        Task<UpdateScan> IAppUpdateFinder.FindAsync(CancellationToken cancellationToken) => Task.FromResult(new UpdateScan(
        [
            new(UpdateKind.App, "Zoom.Zoom", "Zoom Workplace", "6.2.5", "6.3.0", "winget"),
            new(UpdateKind.App, "SlackTechnologies.Slack", "Slack", "4.40.128", "4.41.97", "winget"),
            new(UpdateKind.App, "Discord.Discord", "Discord", "1.0.9163", "1.0.9171", "winget"),
            new(UpdateKind.App, "OBSProject.OBSStudio", "OBS Studio", "30.2.3", "31.0.0", "winget"),
            new(UpdateKind.App, "VideoLAN.VLC", "VLC media player", "3.0.20", "3.0.21", "winget"),
            new(UpdateKind.App, "Valve.Steam", "Steam", "2.10.91.91", "2.10.91.92", "winget"),
        ]));

        Task<UpdateScan> IWindowsUpdateFinder.FindAsync(CancellationToken cancellationToken) => Task.FromResult(new UpdateScan(
        [
            new(UpdateKind.Windows, "5c4e0b8e-1f0a-4c9d-9a63-2d7b0a1e7c11", "2026-11 Cumulative Update for Windows 11", null, "KB5048685", "Windows Update") { MayRestart = true, Detail = "Security update" },
            new(UpdateKind.Windows, "5c4e0b8e-1f0a-4c9d-9a63-2d7b0a1e7c12", "Security Intelligence Update for Microsoft Defender Antivirus", null, "KB2267602", "Windows Update") { Detail = "Definition update" },
        ]));
    }

    private sealed class DemoDevices : IDeviceInventory
    {
        public IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses) =>
            [.. ListAll().Where(d => buses.Contains(d.Bus))];

        public IReadOnlyList<DeviceRecord> ListAll()
        {
            DeviceRecord Device(string id, string name, string cls, string maker, bool present = true, int? problem = null, int? battery = null) =>
                new(id, name, cls, maker, null, maker, "10.0.26100.1", Guid.NewGuid(), present, Now.AddMonths(-10), present ? Now.AddHours(-3) : Now.AddMonths(-2), null)
                {
                    ProblemCode = problem,
                    BatteryPercent = battery,
                    DriverDateUtc = Now.AddMonths(-14),
                };

            return
            [
                Device(@"PCI\VEN_8086&DEV_A7A0&SUBSYS_00000000\3&11583659&0&10", "Intel(R) Iris(R) Xe Graphics", "Display", "Intel Corporation"),
                Device(@"PCI\VEN_8086&DEV_2725&SUBSYS_00248086\4&2A0D2C27&0&00E8", "Intel(R) Wi-Fi 6E AX211 160MHz", "Net", "Intel Corporation"),
                Device(@"PCI\VEN_10EC&DEV_8168&SUBSYS_00000000\4&1C0B6B0&0&00E0", "Realtek PCIe GbE Family Controller", "Net", "Realtek"),
                Device(@"USB\VID_046D&PID_085E\2A3B4C5D", "Logitech BRIO", "Camera", "Logitech"),
                Device(@"HID\VID_046D&PID_C52B&MI_00\7&1F2A3B4C&0&0000", "Logitech Unifying receiver", "HIDClass", "Logitech"),
                Device(@"USB\VID_0BDA&PID_8153\000001", "Realtek USB GbE Family Controller", "Net", "Realtek", problem: 28),
                Device(@"USBSTOR\DISK&VEN_SANDISK&PROD_ULTRA&REV_1.00\4C530001", "SanDisk Ultra USB Device", "DiskDrive", "SanDisk", present: false),
                Device(@"SCSI\DISK&VEN_NVME&PROD_SAMSUNG_SSD_980\5&2D4E6F&0&000000", "Samsung SSD 980 PRO 1TB", "DiskDrive", "Samsung"),
                Device(@"HDAUDIO\FUNC_01&VEN_10EC&DEV_0257\4&2B7D7E3&0&0001", "Realtek(R) Audio", "MEDIA", "Realtek"),
                Device(@"BTHLE\DEV_C0FFEE123456\7&4&0&C0FFEE123456", "MX Master 3S", "Bluetooth", "Logitech", battery: 85),
                Device(@"BTHENUM\{0000110B-0000-1000-8000-00805F9B34FB}_VID&0001004C\8&1&0", "AirPods Pro", "Bluetooth", "Apple", battery: 25),
                Device(@"BTHLE\DEV_A1B2C3D4E5F6\7&4&0&A1B2C3D4E5F6", "Surface Keyboard", "Bluetooth", "Microsoft", battery: 60),
                Device(@"DISPLAY\DELA0B1\5&3A4B5C6&0&UID4352", "Dell U2723QE", "Monitor", "Dell", present: false),
                Device(@"ACPI\INT33A1\1", "Intel(R) Power Engine Plug-in", "System", "Intel Corporation"),
            ];
        }
    }

    private sealed class NoPairing : IBluetoothPairing
    {
        public Task<string?> ForgetAsync(BluetoothDevice device) => Task.FromResult<string?>("The demo forgets nothing.");
    }

    private sealed class NoStartupHistory : IStartupHistoryStore
    {
        public StartupHistory Load() => StartupHistory.Empty;

        public void Save(StartupHistory history)
        {
        }
    }

    private sealed class DemoNetwork : INetworkReader
    {
        public NetworkSnapshot Read() => new([], new Dictionary<int, NetProcess>(), DateTimeOffset.UtcNow);
    }
}
