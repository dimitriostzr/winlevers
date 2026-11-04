using WinLevers.Core.Firewall;
using WinLevers.Core.Settings;
using WinLevers.Presentation.Firewall;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Updates;
using WinLevers.Core.Apply;
using WinLevers.Core.Devices;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Permissions;
using WinLevers.Core.Registry;
using WinLevers.Core.Startup;
using WinLevers.Core.SystemInfo;
using WinLevers.Core.Programs;
using WinLevers.Presentation.Programs;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Devices;
using WinLevers.Presentation.EnvVars;
using WinLevers.Presentation.Privacy;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.Startup;
using WinLevers.Presentation.SystemInfo;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>Every page's export, and the full report that puts them together.</summary>
public sealed class ReportTests : IDisposable
{
    private static readonly DateTimeOffset When = new(2026, 10, 30, 14, 2, 0, TimeSpan.Zero);

    private readonly InMemoryRegistry _registry = new();
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();

    public ReportTests()
    {
        _registry.SetValue(RegistryHive.CurrentUser, ConsentStorePath.ForDesktop("microphone", @"C:\Apps\rec.exe"), "Value",
            RegistryValue.String(ConsentStoreLever.Allow));
        _registry.SetValue(RegistryHive.CurrentUser, EnvironmentKeys.User, "Path", RegistryValue.ExpandString(@"C:\Tools;C:\Tools"));
        _registry.SetValue(RegistryHive.CurrentUser, EnvironmentKeys.User, "EDITOR", RegistryValue.String("code"));
    }

    public void Dispose()
    {
        _journal.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void ACsvCellWithACommaOrQuoteIsQuoted()
    {
        var table = new ReportTable("T", null, ["Name", "Value"], [["a,b", "say \"hi\""]]);

        Assert.Equal("Name,Value\r\n\"a,b\",\"say \"\"hi\"\"\"\r\n", table.ToCsv());
    }

    [Fact]
    public void AMarkdownReportCarriesItsTitleMachineTimeAndPrivacyNote()
    {
        var page = new FakePage(new ReportTable("Things", "Some things.", ["Name", "Path"], [["pipe|name", @"C:\Tools"]]));

        var markdown = Report.Markdown(page, When, "PC-1");

        Assert.StartsWith("# Fake page", markdown);
        Assert.Contains("**PC-1**", markdown);
        Assert.Contains(Report.PrivacyNote, markdown);
        Assert.Contains("## Things", markdown);
        Assert.Contains(@"| pipe\|name | C:\Tools |", markdown);
    }

    [Fact]
    public void AnEmptyTableSaysSoInsteadOfDrawingAnEmptyGrid()
    {
        var markdown = Report.Markdown(new FakePage(new ReportTable("Nothing here", null, ["A"], [])), When, "PC");

        Assert.Contains("Nothing to list.", markdown);
        Assert.DoesNotContain("| A |", markdown);
    }

    [Fact]
    public void FileNamesCarryThePageAndTheTime()
    {
        Assert.Equal("winlevers-startup-tasks-20261030-1402", Report.FileName("startup-tasks", When));
    }

    [Fact]
    public void TheVariablesExportIsTheListAsFiltered()
    {
        var section = Environment();
        section.Variables.Filter = "code";

        var table = section.Variables.CsvTable();

        Assert.Equal("variables-user", section.Variables.ReportSlug);
        Assert.Equal(["EDITOR"], table.Rows.Select(r => r[0]));
        Assert.Contains("matching \"code\"", table.Intro);
    }

    [Fact]
    public void ThePathExportListsEveryEntryWithItsStatusAndTheFindings()
    {
        var path = Environment().Path;

        var entries = path.CsvTable();
        var findings = path.ReportTables()[1];

        Assert.Equal(2, entries.Rows.Count);
        Assert.Equal("Duplicate", entries.Rows[1][4]);
        Assert.Contains(findings.Rows, r => r[0] == "Warning" || r[0] == "Problem");
    }

    [Fact]
    public void TheStartupExportSaysWhatItLeftOut()
    {
        var startup = Startup();

        var table = startup.CsvTable();

        Assert.Equal(["Tray"], table.Rows.Select(r => r[0]));
        Assert.Contains("verified Microsoft signature are left out", table.Intro);
    }

    [Fact]
    public async Task TheFullReportHasEverySectionAndOnlyOneTitle()
    {
        var markdown = await Full().BuildAsync(When, "PC-1");

        Assert.StartsWith("# WinLevers full report", markdown);
        Assert.Single(markdown.Split('\n'), line => line.StartsWith("# ", StringComparison.Ordinal));

        foreach (var section in new[] { "## This PC", "## Privacy and permissions", "## Environment", "## Startup", "## Firewall", "## USB devices", "## Bluetooth", "## Installed apps", "## Updates", "## History" })
        {
            Assert.Contains(section, markdown);
        }

        Assert.Contains("### Summary", markdown);
        Assert.Contains("rec.exe", markdown);
        Assert.Contains("| EDITOR |", markdown);
        Assert.Contains("| Tray |", markdown);
        Assert.DoesNotContain("| OneDrive |", markdown);
        Assert.Contains("Virtual Keyboard", markdown);
        Assert.Contains("| VLC media player |", markdown);
        Assert.Contains("| Vendor sync |", markdown);
        Assert.Contains("| Model | Surface Laptop |", markdown);
        Assert.Contains("| 7-Zip |", markdown);
    }

    [Fact]
    public async Task TheFullReportLeavesOutWhatIsTurnedOff()
    {
        var features = new Features();
        features.Set(AppSection.Firewall, false);
        features.Set(AppSection.Startup, false);
        features.Set(AppSection.Tasks, false);
        features.Set(LensKind.Bluetooth, false);
        features.Set(LensKind.Path, false);

        var markdown = await Full(features).BuildAsync(When, "PC-1");

        foreach (var section in new[] { "## Firewall", "## Startup", "## Bluetooth", "Services and drivers", "| Tray |", "| Vendor sync |" })
        {
            Assert.DoesNotContain(section, markdown);
        }

        // Variables stay when only PATH is off; History is always there.
        Assert.Contains("## Environment", markdown);
        Assert.Contains("| EDITOR |", markdown);
        Assert.Contains("## USB devices", markdown);
        Assert.Contains("## History", markdown);
        Assert.Contains("Sections: This PC · Privacy and permissions · Environment · USB devices · Installed apps · Updates · History", markdown);
    }

    private ApplyService Apply() => new(_registry, _journal, new NullSnapshots());

    private EnvironmentViewModel Environment()
    {
        var section = new EnvironmentViewModel(new EnvironmentService(
            new EnvironmentReader(_registry, new Dictionary<string, string>()), new NoFolders(), Apply()));
        section.RefreshAsync().GetAwaiter().GetResult();
        return section;
    }

    private static StartupViewModel Startup()
    {
        var startup = new StartupViewModel(new StartupService(() => new StartupScan(
        [
            StartupItem("run:tray", "Tray", "Vendor Ltd"),
            StartupItem("run:onedrive", "OneDrive", "Microsoft Corporation"),
        ], []), new History()));
        startup.ShowAsync(LensKind.StartupSignIn).GetAwaiter().GetResult();
        return startup;
    }

    private FullReport Full(Features? features = null)
    {
        var shell = new ShellViewModel(_registry, Apply(), isElevated: false);
        shell.Rescan();

        var usb = new UsbHistoryViewModel(new OneKeyboard(), new NoChecks());

        return new FullReport(
            new SystemInfoViewModel(new OnePc(), new NoInternet()),
            new DashboardViewModel(shell, Apply()),
            new PrivacyAdvisorViewModel(shell),
            Environment(),
            Startup(),
            new FirewallViewModel(OneFirewall(), new InMemoryBlockedPrograms()),
            usb,
            new BluetoothViewModel(new OneKeyboard(), new NoPairing()),
            new ProgramsViewModel(new OneProgram(), new LocalUpdateInstaller(() => null!), new LocalUpdateInstaller(() => null!), new InMemoryUpdateLog()),
            new UpdatesViewModel(new OneUpdate(), new OneUpdate(), new LocalUpdateInstaller(() => null!), new InMemoryUpdateHolds(), new InMemoryUpdateLog()),
            new HistoryViewModel(Apply()),
            features: features);
    }

    private static StartupItem StartupItem(string id, string name, string signer) =>
        new(id, StartupKind.RunKey, name, "Run key", $@"C:\{name}.exe", $@"C:\{name}.exe", StartupState.Enabled, null)
        {
            File = new FileFacts($@"C:\{name}.exe", SignatureState.Verified, signer, null, null, null),
        };

    private sealed class OneProgram : IProgramInventory
    {
        public Task<(IReadOnlyList<InstalledProgram> Programs, IReadOnlyList<string> Problems)> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<(IReadOnlyList<InstalledProgram>, IReadOnlyList<string>)>(([new InstalledProgram("desktop:HKLM64:7z", "7-Zip", ProgramSource.Desktop) { UninstallCommand = "u.exe" }], []));
    }

    private sealed class OnePc : ISystemInfoReader
    {
        public Task<SystemReport> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new SystemReport([new InfoSection("Computer", "", [new("Model", "Surface Laptop")])], []));
    }

    private sealed class NoInternet : IPublicAddress
    {
        public Task<(string? Address, string? Problem)> LookUpAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<(string?, string?)>((null, "Offline"));
    }

    private sealed class FakePage(ReportTable table) : IReportable
    {
        public string ReportTitle => "Fake page";

        public string ReportSlug => "fake";

        public ReportTable CsvTable() => table;

        public IReadOnlyList<ReportTable> ReportTables() => [table];
    }

    private sealed class NoFolders : IFileSystem
    {
        public bool DirectoryExists(string path) => true;

        public IReadOnlyList<FileEntry> GetFiles(string directory) => [];
    }

    private sealed class NullSnapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "memory://snapshot";
    }

    private sealed class History : IStartupHistoryStore
    {
        public StartupHistory Load() => StartupHistory.Empty;

        public void Save(StartupHistory history)
        {
        }
    }

    private sealed class OneKeyboard : IDeviceInventory
    {
        public IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses) =>
            [new(@"HID\VID_203A&PID_FFFB\1", "Virtual Keyboard", "Keyboard", null, "kbdhid", null, null, Guid.NewGuid(), true, When, When, null)];
    }

    private static InMemoryFirewall OneFirewall()
    {
        var firewall = new InMemoryFirewall();
        firewall.Add(new FirewallRule(FirewallRules.Key("Vendor sync"), "Vendor sync", "Vendor", FirewallDirection.Out, FirewallAction.Allow,
            true, FirewallProfiles.All, @"C:\Vendor\sync.exe", string.Empty, FirewallRules.Tcp, string.Empty, "443", "*"));
        return firewall;
    }

    private sealed class OneUpdate : IAppUpdateFinder, IWindowsUpdateFinder
    {
        public Task<UpdateScan> FindAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new UpdateScan([new(UpdateKind.App, "VideoLAN.VLC", "VLC media player", "3.0.23", "3.0.24", "winget")]));
    }

    private sealed class NoPairing : IBluetoothPairing
    {
        public Task<string?> ForgetAsync(BluetoothDevice device) => Task.FromResult<string?>(null);
    }

    private sealed class NoChecks : ILastCheckStore
    {
        public DateTimeOffset? Get(string area) => null;

        public void Set(string area, DateTimeOffset at)
        {
        }
    }
}
