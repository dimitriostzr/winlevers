using WinLevers.Core.Registry;
using WinLevers.Core.Startup;
using Xunit;

namespace WinLevers.Core.Tests.Startup;

/// <summary>WinLevers' own record of when each startup item appeared and went.</summary>
public class StartupHistoryTests
{
    private static readonly DateTimeOffset Monday = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Friday = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheFirstCheckRecordsEverythingAndCallsNothingNew()
    {
        var check = StartupHistory.Empty.Check([Item("a"), Item("b")], Monday);

        Assert.Null(check.PreviousCheckUtc);
        Assert.Empty(check.Added);
        Assert.Equal(Monday, check.History.FirstSeen("a"));
    }

    [Fact]
    public void ALaterCheckReportsWhatAppearedAndWhatWent()
    {
        var first = StartupHistory.Empty.Check([Item("a"), Item("b")], Monday).History;

        var check = first.Check([Item("a"), Item("c")], Friday);

        Assert.Equal(Monday, check.PreviousCheckUtc);
        Assert.Equal("c", Assert.Single(check.Added).Id);
        Assert.Equal("b", Assert.Single(check.Removed).Name);
        Assert.Equal(Monday, check.History.FirstSeen("a"));
        Assert.Equal(Friday, check.History.FirstSeen("c"));
        Assert.Null(check.History.FirstSeen("b"));
    }

    [Fact]
    public void ATaskRunningACOMHandlerIsTracedToItsDll()
    {
        const string Clsid = "{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}";
        var registry = new InMemoryRegistry();
        registry.SetValue(RegistryHive.LocalMachine, $@"Software\Classes\CLSID\{Clsid}\InprocServer32", string.Empty,
            RegistryValue.ExpandString(@"%SystemRoot%\System32\handler.dll"));
        var tasks = new Tasks(new TaskInfo(@"\Microsoft\Windows\Thing", true, null, null, null, [$"COM handler {Clsid}"], "Daily", null));

        var item = Assert.Single(new StartupInventory(registry, new NoFolders(), tasks, new NoFiles(),
            new Dictionary<string, string> { ["SystemRoot"] = @"C:\Windows" }).Read().Items);

        Assert.Equal(@"C:\Windows\System32\handler.dll", item.ImagePath);
    }

    [Fact]
    public void ALockedServiceKeyHidesOnlyThatService()
    {
        const string Services = @"SYSTEM\CurrentControlSet\Services";
        var registry = new InMemoryRegistry();

        foreach (var name in new[] { "Open", "Locked", "Other" })
        {
            registry.SetValue(RegistryHive.LocalMachine, $@"{Services}\{name}", "Type", RegistryValue.DWord(0x10));
            registry.SetValue(RegistryHive.LocalMachine, $@"{Services}\{name}", "Start", RegistryValue.DWord(3));
            registry.SetValue(RegistryHive.LocalMachine, $@"{Services}\{name}", "ImagePath", RegistryValue.String($@"C:\{name}.exe"));
        }

        registry.DenyAccessTo(RegistryHive.LocalMachine, $@"{Services}\Locked");

        var scan = new StartupInventory(registry, new NoFolders(), new Tasks(), new NoFiles(), new Dictionary<string, string>()).Read();

        Assert.Equal(["Open", "Other"], scan.Items.Select(i => i.Name));
        Assert.Contains("1 service could not be read", Assert.Single(scan.Problems));
    }

    private static StartupItem Item(string id) =>
        new(id, StartupKind.RunKey, id, "Run key", $@"C:\{id}.exe", null, StartupState.Enabled, null);

    private sealed class NoFolders : IStartupFolders
    {
        public IReadOnlyList<StartupFile> List() => [];
    }

    private sealed class Tasks(params TaskInfo[] tasks) : ITaskInventory
    {
        public (IReadOnlyList<TaskInfo> Tasks, int UnreadableFolders) List() => (tasks, 0);
    }

    private sealed class NoFiles : IFileInspector
    {
        public FileFacts Inspect(string path) => FileFacts.MissingFile(path);
    }
}
