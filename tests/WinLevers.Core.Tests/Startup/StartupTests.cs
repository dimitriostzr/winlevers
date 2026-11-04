using WinLevers.Core.Apply;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;
using Xunit;

namespace WinLevers.Core.Tests.Startup;

/// <summary>Reading every startup place, and switching items off and back on through the pipeline.</summary>
public class StartupTests
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Services = @"SYSTEM\CurrentControlSet\Services";

    private static readonly Dictionary<string, string> Variables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SystemRoot"] = @"C:\Windows",
        ["ProgramFiles"] = @"C:\Program Files",
        ["LOCALAPPDATA"] = @"C:\Users\me\AppData\Local",
    };

    private static readonly DateTimeOffset Now = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryRegistry _registry = new();
    private readonly FakeFolders _folders = new();
    private readonly FakeTasks _tasks = new();
    private readonly FakeFiles _files = new();

    [Theory]
    [InlineData(@"""C:\Program Files\Vendor\app.exe"" --tray", @"C:\Program Files\Vendor\app.exe")]
    [InlineData(@"C:\Program Files\Vendor\app.exe --tray", @"C:\Program Files\Vendor\app.exe")]
    [InlineData(@"%LOCALAPPDATA%\Tool\tool.exe", @"C:\Users\me\AppData\Local\Tool\tool.exe")]
    [InlineData("ctfmon.exe", @"C:\Windows\System32\ctfmon.exe")]
    [InlineData(@"\SystemRoot\System32\svc.exe", @"C:\Windows\System32\svc.exe")]
    [InlineData(@"System32\svc.exe -k x", @"C:\Windows\System32\svc.exe")]
    [InlineData(@"rundll32.exe ""C:\Tools\helper.dll"",Start", @"C:\Tools\helper.dll")]
    [InlineData(@"C:\Windows\system32\rundll32.exe C:\Tools\helper.dll,Start", @"C:\Tools\helper.dll")]
    public void TheFileACommandRunsIsFound(string command, string expected) =>
        Assert.Equal(expected, StartupCommand.ImageOf(command, Variables));

    [Fact]
    public void ARunEntryIsReadWithItsStateAndFileFacts()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Run, "Tray", RegistryValue.String(@"""C:\Apps\tray.exe"" /min"));
        _files.Add(@"C:\Apps\tray.exe", SignatureState.Verified, "Vendor Ltd");

        var item = Assert.Single(Inventory().Read().Items);

        Assert.Equal(StartupKind.RunKey, item.Kind);
        Assert.Equal("Tray", item.Name);
        Assert.Equal(StartupState.Enabled, item.State);
        Assert.Equal("Vendor Ltd", item.File?.Signer);
        Assert.Equal(LeverScope.User, item.Switch!.Scope);
        Assert.False(item.IsMicrosoft);
    }

    [Fact]
    public void AnEntrySwitchedOffInTaskManagerReadsAsDisabled()
    {
        _registry.SetValue(RegistryHive.LocalMachine, Run, "Updater", RegistryValue.String(@"C:\Apps\upd.exe"));
        _registry.SetValue(RegistryHive.LocalMachine, StartupApproved.Run, "Updater", StartupApproved.Disabled(Now));

        var item = Assert.Single(Inventory().Read().Items);

        Assert.Equal(StartupState.Disabled, item.State);
        Assert.Equal(LeverScope.Machine, item.Switch!.Scope);
    }

    [Fact]
    public void RunOnceEntriesAreShownButCannotBeSwitched()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Run + "Once", "Setup", RegistryValue.String(@"C:\setup.exe"));

        var item = Assert.Single(Inventory().Read().Items);

        Assert.Null(item.Switch);
        Assert.NotNull(item.NoSwitchReason);
    }

    [Fact]
    public void DisablingAndUndoingARunEntryLeavesTheEntryWhereItWas()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Run, "Tray", RegistryValue.String(@"C:\Apps\tray.exe"));
        var item = Assert.Single(Inventory().Read().Items);

        var applied = Execute(StartupPlanner.Plan([item], StartupState.Disabled));

        Assert.Equal(0, applied.FailCount);
        Assert.Equal(StartupState.Disabled, Assert.Single(Inventory().Read().Items).State);
        Assert.NotNull(_registry.GetValue(RegistryHive.CurrentUser, Run, "Tray"));

        Execute(new RevertPlanner(Store).Plan(applied.Changes).AsBatch());

        Assert.Null(_registry.GetValue(RegistryHive.CurrentUser, StartupApproved.Run, "Tray"));
        Assert.Equal(StartupState.Enabled, Assert.Single(Inventory().Read().Items).State);
    }

    [Fact]
    public void StartupFolderFilesUseTheirOwnApprovalKey()
    {
        _folders.Files.Add(new StartupFile(false, "Notes.lnk", @"C:\Users\me\Startup\Notes.lnk", @"C:\Apps\notes.exe", Now));
        var item = Assert.Single(Inventory().Read().Items);

        Execute(StartupPlanner.Plan([item], StartupState.Disabled));

        Assert.Equal("Notes", item.Name);
        Assert.True(StartupApproved.IsDisabled(_registry.GetValue(RegistryHive.CurrentUser, StartupApproved.StartupFolder, "Notes.lnk")));
    }

    [Fact]
    public void ATaskIsSwitchedThroughItsEnabledFlag()
    {
        _tasks.Tasks.Add(new TaskInfo(@"\Vendor\Updater", true, "Vendor", "Keeps it fresh", Now, [@"C:\Apps\upd.exe /check"], "Daily", "SYSTEM"));
        var tasks = new InMemoryScheduledTasks();
        tasks.Add(@"\Vendor\Updater", enabled: true);

        var item = Assert.Single(Inventory().Read().Items);
        var plan = StartupPlanner.Plan([item], StartupState.Disabled);
        new BatchExecutor(new MachineSettings(_registry, tasks), new Snapshots(), new Journal()).Execute(plan);

        Assert.Equal("Updater", item.Name);
        Assert.Equal("Vendor", item.Author);
        Assert.Equal(Now, item.AddedUtc);
        Assert.False(tasks.IsEnabled(@"\Vendor\Updater"));
    }

    [Fact]
    public void ServicesAreProgramsOnlyAndAHostedServiceIsItsDll()
    {
        AddService("Mine", type: 0x10, start: 2, image: @"""C:\Apps\svc.exe""");
        AddService("Shared", type: 0x20, start: 3, image: @"%SystemRoot%\System32\svchost.exe -k netsvcs");
        _registry.SetValue(RegistryHive.LocalMachine, $@"{Services}\Shared\Parameters", "ServiceDll", RegistryValue.ExpandString(@"%SystemRoot%\System32\shared.dll"));
        AddService("Driver", type: 0x1, start: 0, image: @"\SystemRoot\System32\drivers\d.sys");
        AddService("Template", type: 0x50, start: 3, image: @"C:\Apps\user.exe");

        var items = Inventory().Read().Items;

        Assert.Equal(["Mine", "Shared"], items.Select(i => i.Name));
        Assert.Equal(@"C:\Windows\System32\shared.dll", items[1].ImagePath);
        Assert.Equal("Manual, when something asks for it", items[1].Trigger);
    }

    [Fact]
    public void DisablingAServiceSetsItsStartTypeAndUndoPutsItBack()
    {
        AddService("Mine", type: 0x10, start: 2, image: @"C:\Apps\svc.exe", delayed: true);
        var services = new InMemoryServices();
        services.Add("Mine", ServiceStartTypes.AutomaticDelayed);
        var store = new MachineSettings(_registry, null, services);

        var item = Assert.Single(Inventory().Read().Items);
        var applied = new BatchExecutor(store, new Snapshots(), new Journal()).Execute(StartupPlanner.Plan([item], StartupState.Disabled));

        Assert.Equal(ServiceStartTypes.Disabled, services.GetStartType("Mine"));

        new BatchExecutor(store, new Snapshots(), new Journal()).Execute(new RevertPlanner(store).Plan(applied.Changes).AsBatch());

        Assert.Equal(ServiceStartTypes.AutomaticDelayed, services.GetStartType("Mine"));
    }

    [Fact]
    public void AShellExtensionRegisteredInSeveralPlacesIsOneItemBlockedThroughExplorersList()
    {
        const string Clsid = "{11111111-2222-3333-4444-555555555555}";
        _registry.SetValue(RegistryHive.LocalMachine, @"Software\Classes\*\shellex\ContextMenuHandlers\Zipper", string.Empty, RegistryValue.String(Clsid));
        _registry.SetValue(RegistryHive.LocalMachine, $@"Software\Classes\Directory\shellex\ContextMenuHandlers\{Clsid}", string.Empty, RegistryValue.String("x"));
        _registry.SetValue(RegistryHive.LocalMachine, $@"Software\Classes\CLSID\{Clsid}", string.Empty, RegistryValue.String("Zipper Menu"));
        _registry.SetValue(RegistryHive.LocalMachine, $@"Software\Classes\CLSID\{Clsid}\InprocServer32", string.Empty, RegistryValue.String(@"C:\Apps\zip.dll"));

        var item = Assert.Single(Inventory().Read().Items);
        Execute(StartupPlanner.Plan([item], StartupState.Disabled));

        Assert.Equal("Zipper Menu", item.Name);
        Assert.Equal(@"C:\Apps\zip.dll", item.ImagePath);
        Assert.Contains("files", item.Location);
        Assert.Contains("folders", item.Location);
        Assert.Equal(RegistryValue.String(string.Empty), _registry.GetValue(RegistryHive.LocalMachine, StartupInventory.BlockedKey, Clsid));
        Assert.Equal(StartupState.Disabled, Assert.Single(Inventory().Read().Items).State);
    }

    [Fact]
    public void ItemsAlreadyInTheStateAskedForAreReportedNotPlanned()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Run, "A", RegistryValue.String(@"C:\a.exe"));
        _registry.SetValue(RegistryHive.CurrentUser, Run + "Once", "B", RegistryValue.String(@"C:\b.exe"));

        var plan = StartupPlanner.Plan(Inventory().Read().Items, StartupState.Enabled);

        Assert.Empty(plan.Ops);
        Assert.Equal(1, plan.Preview.AlreadyAtTargetCount);
        Assert.Equal(1, plan.Preview.NotApplicableAppCount);
    }

    [Fact]
    public void OnlyAVerifiedMicrosoftSignatureCountsAsMicrosoft()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Run, "Real", RegistryValue.String(@"C:\Windows\real.exe"));
        _registry.SetValue(RegistryHive.CurrentUser, Run, "Fake", RegistryValue.String(@"C:\Temp\fake.exe"));
        _files.Add(@"C:\Windows\real.exe", SignatureState.Verified, "Microsoft Windows");
        _files.Add(@"C:\Temp\fake.exe", SignatureState.Unsigned, null, company: "Microsoft Corporation");

        var items = Inventory().Read().Items;

        Assert.True(items.Single(i => i.Name == "Real").IsMicrosoft);
        Assert.False(items.Single(i => i.Name == "Fake").IsMicrosoft);
    }

    [Fact]
    public void AnUnreadablePlaceIsReportedAndTheRestStillRead()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Run, "Tray", RegistryValue.String(@"C:\Apps\tray.exe"));
        _registry.DenyAccessTo(RegistryHive.LocalMachine, Services);

        var scan = Inventory().Read();

        Assert.Single(scan.Items);
        Assert.Contains(scan.Problems, p => p.StartsWith("Services", StringComparison.Ordinal));
    }

    [Fact]
    public void TheDisabledStampIsTheTimeOfTheScan()
    {
        var bytes = StartupApproved.Disabled(Now).AsBinary()!;

        Assert.Equal(3, bytes[0]);
        Assert.Equal(Now, DateTimeOffset.FromFileTime(BitConverter.ToInt64(bytes, 4)));
        Assert.False(StartupApproved.IsDisabled(StartupApproved.Enabled));
        Assert.False(StartupApproved.IsDisabled(null));
    }

    private MachineSettings Store => new(_registry);

    private StartupInventory Inventory() =>
        new(_registry, _folders, _tasks, _files, Variables, clock: new FixedClock(Now));

    private BatchResult Execute(BatchPlan plan) => new BatchExecutor(Store, new Snapshots(), new Journal()).Execute(plan);

    private void AddService(string name, int type, int start, string image, bool delayed = false)
    {
        var key = $@"{Services}\{name}";
        _registry.SetValue(RegistryHive.LocalMachine, key, "Type", RegistryValue.DWord(type));
        _registry.SetValue(RegistryHive.LocalMachine, key, "Start", RegistryValue.DWord(start));
        _registry.SetValue(RegistryHive.LocalMachine, key, "ImagePath", RegistryValue.ExpandString(image));

        if (delayed)
        {
            _registry.SetValue(RegistryHive.LocalMachine, key, "DelayedAutostart", RegistryValue.DWord(1));
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeFolders : IStartupFolders
    {
        public List<StartupFile> Files { get; } = [];

        public IReadOnlyList<StartupFile> List() => Files;
    }

    private sealed class FakeTasks : ITaskInventory
    {
        public List<TaskInfo> Tasks { get; } = [];

        public (IReadOnlyList<TaskInfo> Tasks, int UnreadableFolders) List() => (Tasks, 0);
    }

    private sealed class FakeFiles : IFileInspector
    {
        private readonly Dictionary<string, FileFacts> _known = new(StringComparer.OrdinalIgnoreCase);

        public void Add(string path, SignatureState state, string? signer, string? company = null) =>
            _known[path] = new FileFacts(path, state, signer, company, null, null);

        public FileFacts Inspect(string path) => _known.GetValueOrDefault(path) ?? FileFacts.MissingFile(path);
    }

    private sealed class Snapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "snapshot.json";
    }

    private sealed class Journal : IApplyJournal
    {
        public void BeginBatch(Guid batchId, BatchKind kind, DateTimeOffset startedUtc, string? snapshotPath)
        {
        }

        public void RecordChange(Guid batchId, ChangeResult change)
        {
        }

        public void CompleteBatch(Guid batchId, DateTimeOffset finishedUtc, int okCount, int failCount)
        {
        }
    }
}
