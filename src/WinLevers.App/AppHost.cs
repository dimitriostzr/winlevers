using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Extensions.DependencyInjection;
using WinLevers.Core.Apply;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Elevation;
using WinLevers.Data.Journal;
using WinLevers.Data.Snapshots;
using WinLevers.Presentation.Apply;
using WinLevers.Core.Startup;
using WinLevers.Data.Devices;
using WinLevers.Data.Startup;
using WinLevers.Presentation.Devices;
using WinLevers.Presentation.EnvVars;
using WinLevers.Presentation.Startup;
using WinLevers.Windows.Startup;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.ViewModels;
using WinLevers.Windows.Devices;
using WinLevers.Windows.EnvVars;
using WinLevers.Windows.Registry;
using WinLevers.Windows.Services;
using WinLevers.Windows.Tasks;
using WinLevers.Core.Logs;
using WinLevers.Presentation.History;
using WinLevers.Presentation.Logs;
using WinLevers.Windows.Logs;
using WinLevers.Core.Network;
using WinLevers.Presentation.Lock;
using WinLevers.Presentation.Network;
using WinLevers.Windows.Network;
using WinLevers.App.Services;
using WinLevers.Presentation.Home;
using WinLevers.Presentation.Notifications;
using WinLevers.Data.Firewall;
using WinLevers.Presentation.Firewall;
using WinLevers.Windows.Firewall;
using WinLevers.Core.Updates;
using WinLevers.Data.Updates;
using WinLevers.Presentation.Updates;
using WinLevers.Windows.Updates;
using WinLevers.Presentation.Privacy;
using WinLevers.Presentation.Reporting;
using WinLevers.Core.SystemInfo;
using WinLevers.Presentation.SystemInfo;
using WinLevers.Windows.SystemInfo;
using WinLevers.Presentation.Programs;
using WinLevers.Windows.Programs;
using WinLevers.Core.Programs;
using WinLevers.Presentation.Defender;
using WinLevers.Windows.Defender;
using WinLevers.Presentation.Tools;
using WinLevers.Windows.Tools;
using WinLevers.Data.Tools;

namespace WinLevers.App;

/// <summary>Builds the object graph the shell runs on.</summary>
/// <remarks>
/// The composition root, and the only place the real registry is named. Every
/// view model takes <see cref="IRegistry"/>, which is what lets all of them be
/// tested against the in-memory fake.
/// </remarks>
internal static class AppHost
{
    public static ServiceProvider Build()
    {
        var services = new ServiceCollection();

        // The demo keeps its settings in a temporary folder of its own.
        var settings = Demo.DemoMode.IsOn ? Demo.DemoMode.Settings() : new UiSettingsStore();
        settings.Load();
        services.AddSingleton(settings);

        // The areas and pages the user turned off in Settings, which the
        // shell, Home and the full report all leave out.
        services.AddSingleton(_ => new Features(() => settings.Current.Features, settings.Save));

        services.AddSingleton<IRegistry, WindowsRegistry>();
        services.AddSingleton(_ => MachineStore());

        var elevated = IsElevated();

        // One journal for the life of the process. Reopening the database per
        // refresh would make History pay a file open for every keystroke.
        services.AddSingleton(_ => SqliteApplyJournal.ForFile());
        services.AddSingleton<ISnapshotStore>(_ => new JsonSnapshotStore());

        // No helper when the app was started elevated: the changes are made
        // here, and a UAC prompt for a process that already has the rights
        // would only be noise.
        // Notifications are decided by the user's settings, read at each
        // event, and stay quiet while this window is in front if asked to.
        services.AddSingleton<WindowsNotifications>();
        services.AddSingleton(provider => new AppNotifier(
            provider.GetRequiredService<WindowsNotifications>(),
            () => settings.Current.Notifications,
            () => App.IsInFront));

        services.AddSingleton(provider =>
        {
            var apply = new ApplyService(
                provider.GetRequiredService<ISettingStore>(),
                provider.GetRequiredService<SqliteApplyJournal>(),
                provider.GetRequiredService<ISnapshotStore>(),
                elevated ? null : new ElevatedProcessRunner(Environment.ProcessPath!, ElevatedProcessRunner.DefaultWorkDirectory, HelperSecurity.FolderProblem),
                new EnvironmentBroadcast());

            var notifier = provider.GetRequiredService<AppNotifier>();

            // Every batch, from whichever page made it.
            apply.BatchFinished += (_, result) =>
            {
                if (result.FailCount > 0)
                {
                    notifier.Notify(NotifyTopic.ChangesFailed, "Some changes failed",
                        $"{result.OkCount} written, {result.FailCount} failed. History says which and why.");
                }
                else if (result.OkCount > 0)
                {
                    notifier.Notify(NotifyTopic.ChangesApplied,
                        result.Kind == WinLevers.Core.Apply.BatchKind.Revert ? "Changes undone" : "Changes applied",
                        result.OkCount == 1 ? "1 setting written." : $"{result.OkCount} settings written.");
                }
            };

            return apply;
        });

        services.AddSingleton(provider => new EnvironmentService(
            new EnvironmentReader(
                provider.GetRequiredService<IRegistry>(),
                EnvironmentReader.SessionVariables(),
                Process.GetCurrentProcess().SessionId),
            new PhysicalFileSystem(),
            provider.GetRequiredService<ApplyService>()));
        services.AddSingleton<EnvironmentViewModel>();
        services.AddSingleton(provider => new WinLevers.Presentation.Tweaks.TweaksViewModel(provider.GetRequiredService<ISettingStore>()));
        services.AddSingleton(provider => new WinLevers.Presentation.Tweaks.RegImportViewModel(provider.GetRequiredService<ISettingStore>()));
        services.AddSingleton(provider => new WinLevers.Presentation.Power.PowerViewModel(provider.GetRequiredService<ISettingStore>()));
        services.AddSingleton(provider => new WinLevers.Presentation.Tweaks.AppNotificationsViewModel(
            provider.GetRequiredService<IRegistry>(), provider.GetRequiredService<ISettingStore>(), provider.GetRequiredService<ShellViewModel>()));
        services.AddSingleton(_ => new KnownNetworksViewModel(new WinLevers.Windows.Network.WindowsNetworkCategories()));
        services.AddSingleton(provider => new WinLevers.Presentation.Profiles.ProfilesViewModel(
            provider.GetRequiredService<ISettingStore>(),
            provider.GetRequiredService<ShellViewModel>(),
            provider.GetRequiredService<FirewallViewModel>(),
            new WinLevers.Presentation.Profiles.ProfileLibrary()));
        services.AddSingleton(provider => new EnvProfilesViewModel(provider.GetRequiredService<EnvironmentService>().Capture, new WinLevers.Data.EnvVars.JsonEnvironmentProfileStore()));

        services.AddSingleton(provider => new StartupInventory(
            provider.GetRequiredService<IRegistry>(),
            new WindowsStartupFolders(),
            new WindowsTaskInventory(),
            new WindowsFileInspector(),
            ProcessVariables(),
            IndirectStrings.Resolve));
        services.AddSingleton(provider => new StartupViewModel(new StartupService(provider.GetRequiredService<StartupInventory>().Read, new JsonStartupHistoryStore())));

        services.AddSingleton(provider => new FirewallViewModel(new WindowsFirewall(), new JsonBlockedProgramStore(), provider.GetRequiredService<AppNotifier>()));
        services.AddSingleton(provider => new UsbHistoryViewModel(new WindowsDeviceInventory(), new JsonLastCheckStore(), notifier: provider.GetRequiredService<AppNotifier>()));
        services.AddSingleton(_ => new BluetoothViewModel(new WindowsDeviceInventory(), new WindowsBluetoothPairing()));

        // Installing needs administrator rights for the whole list, asked for
        // once; an app already started elevated installs in its own process.
        // One log, written by the Updates page as results land and read by the Log page.
        services.AddSingleton<IUpdateLog>(_ => new JsonlUpdateLog());
        services.AddSingleton(provider => new UpdatesViewModel(
            new WingetCli(),
            new WindowsUpdateAgent(),
            elevated
                ? new LocalUpdateInstaller(() => new WindowsUpdateExecutor())
                : new ElevatedUpdateRunner(Environment.ProcessPath!, ElevatedProcessRunner.DefaultWorkDirectory, HelperSecurity.FolderProblem),
            new JsonUpdateHoldStore(),
            provider.GetRequiredService<IUpdateLog>(),
            provider.GetRequiredService<AppNotifier>())
        {
            CloseLaunchedApps = settings.Current.CloseAppsAfterUpdate,
        });
        services.AddSingleton(provider => new UpdateLogViewModel(provider.GetRequiredService<IUpdateLog>()));

        // Store apps and per-user programs are removed in this process;
        // programs installed for every user go to the administrator helper
        // together, which reads their uninstall commands from HKLM itself.
        var removals = new JsonlUpdateLog(Path.Combine(Path.GetDirectoryName(JsonlUpdateLog.DefaultPath)!, "uninstall-log.jsonl"));
        services.AddSingleton(provider => new ProgramsViewModel(
            new WindowsProgramInventory(provider.GetRequiredService<IRegistry>()),
            new LocalUpdateInstaller(() => new WindowsUpdateExecutor()),
            elevated
                ? new LocalUpdateInstaller(() => new WindowsUpdateExecutor())
                : new ElevatedUpdateRunner(Environment.ProcessPath!, ElevatedProcessRunner.DefaultWorkDirectory, HelperSecurity.FolderProblem),
            removals,
            provider.GetRequiredService<AppNotifier>()));
        services.AddSingleton(_ => new RemovedAppsViewModel(removals));

        // Reads the other pages' records without marking anything as seen:
        // the defaults and environment pages are refreshed for their counts.
        services.AddSingleton(provider => new UpdateDecoderViewModel(
            new WindowsUpdateHistory(),
            () => provider.GetRequiredService<SqliteApplyJournal>().Entries()
                .Select(e => new WinLevers.Core.Updates.JournaledWrite(e.AppliedUtc, e.BatchKind, e.BatchReverted, e.Change)),
            provider.GetRequiredService<ISettingStore>(),
            removals,
            new WindowsProgramInventory(provider.GetRequiredService<IRegistry>()),
            () => provider.GetRequiredService<StartupInventory>().Read().Items,
            new JsonStartupHistoryStore(),
            () =>
            {
                var defaults = provider.GetRequiredService<DefaultAppsViewModel>();
                defaults.Refresh();
                return defaults.Changes.Count;
            },
            () =>
            {
                var environment = provider.GetRequiredService<EnvProfilesViewModel>();
                environment.Refresh();
                return environment.Changes.Count;
            }));
        services.AddSingleton<IDefaultApps, WindowsDefaultApps>();
        services.AddSingleton(provider => new DefaultAppsViewModel(provider.GetRequiredService<IDefaultApps>(), new WinLevers.Data.Programs.JsonDefaultAppsSeenStore()));

        // One reader for the Overview, Connections and Home, so they share
        // its cache of process names.
        services.AddSingleton<INetworkReader, WindowsNetworkReader>();
        services.AddSingleton(provider => new ExposureViewModel(
            provider.GetRequiredService<INetworkReader>(),
            provider.GetRequiredService<FirewallViewModel>(),
            Environment.ExpandEnvironmentVariables));
        services.AddSingleton(provider => new ConnectionsViewModel(provider.GetRequiredService<INetworkReader>(), new DnsHostNames())
        {
            IntervalSeconds = settings.Current.ConnectionsRefreshSeconds,
        });
        services.AddSingleton(provider => new Shortcuts(provider.GetRequiredService<ShellViewModel>(), () => settings.Current.HomeShortcuts, settings.Save));

        services.AddSingleton(provider => new HomeViewModel(
            provider.GetRequiredService<UpdatesViewModel>(),
            provider.GetRequiredService<IUpdateLog>(),
            provider.GetRequiredService<FirewallViewModel>(),
            provider.GetRequiredService<HistoryViewModel>(),
            provider.GetRequiredService<BluetoothViewModel>(),
            provider.GetRequiredService<ExposureViewModel>(),
            features: provider.GetRequiredService<Features>()));

        services.AddSingleton(_ => new AppLock(() => settings.Current.Lock, settings.Save));

        services.AddSingleton(_ => new LogsViewModel(new WindowsEventLogs()));
        services.AddSingleton(_ => new SystemInfoViewModel(new WindowsSystemInfo(), new IpifyPublicAddress()));
        services.AddSingleton(_ => new LiveLoad(new WindowsSystemLoad()));
        services.AddSingleton<WindowsLanScanner>();
        services.AddSingleton(_ => new DefenderViewModel(new WindowsDefender()));

        // The small tools share one way to run as an administrator: the
        // same helper and prompt as updates, or this process when elevated.
        IUpdateInstaller toolAdmin = elevated
            ? new LocalUpdateInstaller(() => new WindowsUpdateExecutor())
            : new ElevatedUpdateRunner(Environment.ProcessPath!, ElevatedProcessRunner.DefaultWorkDirectory, HelperSecurity.FolderProblem);
        services.AddSingleton(_ => new SpaceViewModel(new WindowsSpaceScanner()));
        services.AddSingleton(_ => new AllDevicesViewModel(new WindowsDeviceInventory(), toolAdmin));
        services.AddSingleton(_ => new CleanupViewModel(new WindowsCleaner(), toolAdmin));
        services.AddSingleton(_ => new DnsViewModel(new WindowsDnsTools(), new JsonDnsPresetStore(), toolAdmin));
        services.AddSingleton(_ => new HostsViewModel(new WindowsHostsStore(), toolAdmin));
        services.AddSingleton(_ => new WifiViewModel(new WindowsWifi(), toolAdmin));
        services.AddSingleton(_ => new RestorePointsViewModel(new WindowsRestorePoints(), toolAdmin, WindowsRestorePoints.FromJson));
        services.AddSingleton(provider => new ScannerViewModel(provider.GetRequiredService<WindowsLanScanner>()));
        services.AddSingleton(provider => new NetToolsViewModel(provider.GetRequiredService<WindowsLanScanner>()));
        services.AddSingleton(provider => new JournalViewModel(provider.GetRequiredService<ApplyService>()));
        services.AddSingleton(_ => new AppLogViewModel(() => AppDiagnostics.Directory));
        services.AddSingleton<FullReport>();

        services.AddSingleton(provider => new ShellViewModel(
            provider.GetRequiredService<IRegistry>(),
            provider.GetRequiredService<ApplyService>(),
            elevated,
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            features: provider.GetRequiredService<Features>())
        {
            AlternateRows = settings.Current.AlternateRowShading,
            TintDenied = settings.Current.TintDeniedRows,
        });

        services.AddSingleton(provider => new HistoryViewModel(provider.GetRequiredService<ApplyService>())
        {
            AlternateRows = settings.Current.AlternateRowShading,
        });
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<PrivacyAdvisorViewModel>();

        // Last, so the demo's sources replace the real ones.
        if (Demo.DemoMode.IsOn)
        {
            Demo.DemoMode.Register(services);
            var demo = services.BuildServiceProvider();
            Demo.DemoMode.Seed(demo);
            return demo;
        }

        return services.BuildServiceProvider();
    }

    /// <summary>Every setting WinLevers can change: the registry, scheduled tasks, services, Bluetooth names and firewall rules.</summary>
    /// <remarks>Also what the administrator helper writes through, so both make changes the same way.</remarks>
    internal static ISettingStore MachineStore()
    {
        return WinLevers.Windows.WindowsSettingStore.Create();
    }

    /// <summary>This process's environment, for expanding %VARIABLES% in startup commands.</summary>
    private static Dictionary<string, string> ProcessVariables()
    {
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            variables[(string)entry.Key] = (string?)entry.Value ?? string.Empty;
        }

        return variables;
    }

    /// <summary>Whether this process can write HKLM.</summary>
    /// <remarks>
    /// Asked once at startup and never assumed. A machine-scope lever that
    /// looked writable and then failed on every app would produce a batch of
    /// several hundred journaled failures.
    /// </remarks>
    internal static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or InvalidOperationException)
        {
            // Unknown means not elevated. Guessing the other way would offer
            // the user writes that cannot land.
            return false;
        }
    }
}
