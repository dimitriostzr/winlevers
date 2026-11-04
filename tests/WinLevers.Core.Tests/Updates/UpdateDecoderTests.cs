using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Levers;
using WinLevers.Core.Programs;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;
using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Updates;

/// <summary>Reading what changed since an update against what WinLevers recorded.</summary>
public class UpdateDecoderTests
{
    private const string Key = @"Software\Test";

    private static readonly DateTimeOffset Monday = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryRegistry _registry = new();

    private ISettingStore Store => new MachineSettings(_registry);

    private static JournaledWrite Write(string name, RegistryValue? value, DateTimeOffset when, BatchKind kind = BatchKind.Apply, bool reverted = false, string lever = "tweak.test") =>
        new(when, kind, reverted, new ChangeResult(
            new WriteOp(lever, new AppKey("tweak:test"), "Test", LeverScope.User, $@"HKCU\{Key}", SettingAddress.Registry(RegistryHive.CurrentUser, Key, name), null, value),
            ChangeStatus.Applied, null, null));

    [Theory]
    [InlineData("2026-10 Cumulative Update for Windows 11, version 24H2 for arm64-based Systems (KB5044284)", InstalledUpdateKind.Windows)]
    [InlineData("Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.421.123.0)", InstalledUpdateKind.Defender)]
    [InlineData("Qualcomm Technologies, Inc. - Display - 31.0.101.5186", InstalledUpdateKind.Driver)]
    [InlineData("Microsoft Office 365 update", InstalledUpdateKind.Other)]
    [InlineData("2026-10 Security Update (KB5044284) (26100.6899)", InstalledUpdateKind.Windows)]
    [InlineData("2026-09 Preview Update (KB5124010) (26100.9550)", InstalledUpdateKind.Windows)]
    [InlineData("Update for Windows Security platform - KB5007651 (Version 10.0.29429.1000)", InstalledUpdateKind.Defender)]
    [InlineData("9NRZT3Q9R3DL-Microsoft.WindowsAppRuntime.2", InstalledUpdateKind.Other)]
    public void UpdatesAreSortedByWhatTheyAre(string title, InstalledUpdateKind kind) =>
        Assert.Equal(kind, UpdateClassifier.KindOf(title));

    [Fact]
    public void TheKbNumberIsReadFromTheTitle()
    {
        Assert.Equal("KB5044284", new InstalledUpdate(Monday, "Cumulative Update (KB5044284)", InstalledUpdateKind.Windows, true).Kb);
        Assert.Equal(string.Empty, new InstalledUpdate(Monday, "Intel - Display - 1.2", InstalledUpdateKind.Driver, true).Kb);
    }

    [Fact]
    public void OnlyTheLastWriteOfAnAppliedBatchStillInForceCountsAsDrift()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Key, "Moved", RegistryValue.DWord(1));
        _registry.SetValue(RegistryHive.CurrentUser, Key, "Held", RegistryValue.DWord(0));
        _registry.SetValue(RegistryHive.CurrentUser, Key, "Undone", RegistryValue.DWord(1));
        _registry.SetValue(RegistryHive.CurrentUser, Key, "Rewritten", RegistryValue.DWord(2));

        var drifts = UpdateDecoder.Drift(
        [
            Write("Moved", RegistryValue.DWord(0), Monday),
            Write("Held", RegistryValue.DWord(0), Monday),
            Write("Undone", RegistryValue.DWord(0), Monday, reverted: true),
            Write("Rewritten", RegistryValue.DWord(0), Monday),
            Write("Rewritten", RegistryValue.DWord(2), Monday.AddDays(1)),
            Write("Gone", RegistryValue.DWord(0), Monday),
            Write("Path", RegistryValue.String("x"), Monday, lever: EnvironmentPlanner.LeverId),
        ], Store);

        Assert.Equal(["Moved", "Gone"], drifts.Select(d => d.Op.Address.Name));
        Assert.Equal(RegistryValue.DWord(1), drifts[0].Now);
        Assert.Null(drifts[1].Now);
    }

    [Fact]
    public void PuttingBackWritesWhatWinLeversSetOverWhatIsThereNow()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Key, "Moved", RegistryValue.DWord(1));
        var drifts = UpdateDecoder.Drift([Write("Moved", RegistryValue.DWord(0), Monday)], Store);

        var op = Assert.Single(UpdateDecoder.PutBack(drifts).Ops);

        Assert.Equal(RegistryValue.DWord(1), op.OldValue);
        Assert.Equal(RegistryValue.DWord(0), op.NewValue);
    }

    [Fact]
    public void AnAppUninstalledAndInstalledAgainIsBack()
    {
        UpdateLogEntry Removed(string name, UpdateStatus status) =>
            new(Monday, name, name, UpdateKind.App, "winget", "1.0", string.Empty, status, string.Empty);

        var back = UpdateDecoder.Returned(
            [Removed("Clipchamp", UpdateStatus.Updated), Removed("Solitaire", UpdateStatus.Updated), Removed("Teams", UpdateStatus.Failed)],
            [new InstalledProgram("a", "clipchamp", ProgramSource.Store), new InstalledProgram("b", "Teams", ProgramSource.Store)]);

        Assert.Equal("clipchamp", Assert.Single(back).Program.Name);
    }

    [Fact]
    public void StartupItemsFirstSeenSinceTheUpdateAreNew()
    {
        StartupItem Item(string id) => new(id, StartupKind.RunKey, id, "Run", $"{id}.exe", null, StartupState.Enabled, null);

        var history = new StartupHistory(Monday.AddDays(2), new Dictionary<string, SeenItem>
        {
            ["old"] = new("old", StartupKind.RunKey, Monday.AddDays(-30)),
            ["after"] = new("after", StartupKind.RunKey, Monday.AddDays(1)),
        });

        var fresh = UpdateDecoder.NewStartup([Item("old"), Item("after"), Item("unseen")], history, Monday);

        Assert.Equal(["after", "unseen"], fresh.Select(i => i.Id));
        Assert.Empty(UpdateDecoder.NewStartup([Item("unseen")], StartupHistory.Empty, Monday));
    }
}
