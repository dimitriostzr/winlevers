using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Elevation;
using Xunit;

namespace WinLevers.Data.Tests;

public sealed class ElevationTests : IDisposable
{
    private const string Key = @"SOFTWARE\Policies\Test";
    private const string Task = @"\Vendor\Updater";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"winlevers-elevation-{Guid.NewGuid():n}");
    private readonly InMemoryRegistry _registry = new();
    private readonly InMemoryScheduledTasks _tasks = new();

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private MachineSettings Store => new(_registry, _tasks);

    [Fact]
    public void APlanSurvivesTheRoundTrip()
    {
        var op = MachineOp("a", RegistryValue.ExpandString(@"%SystemRoot%\x")) with { OldValue = RegistryValue.DWord(3) };

        var (path, hash) = ElevatedPlanFile.Write([op], _dir);

        Assert.Equal(op, Assert.Single(ElevatedPlanFile.Read(path, hash)));
    }

    [Fact]
    public void TheHelperKeepsAGuardedOpsCheck()
    {
        // A variable an installer changed while the UAC prompt was up must
        // not be overwritten on the elevated side either.
        _registry.SetValue(RegistryHive.LocalMachine, Key, "a", RegistryValue.String("installer"));
        var op = MachineOp("a", RegistryValue.String("mine")) with { OldValue = RegistryValue.String("before"), RequireUnchanged = true };

        var (path, hash) = ElevatedPlanFile.Write([op], _dir);
        Assert.True(Assert.Single(ElevatedPlanFile.Read(path, hash)).RequireUnchanged);

        Assert.Equal(ElevatedHelper.Ok, ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true));

        Assert.Equal(ChangeStatus.Failed, Assert.Single(ElevatedPlanFile.ReadOutcomes(path)).Status);
        Assert.Equal(RegistryValue.String("installer"), _registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
    }

    [Fact]
    public void APlanChangedAfterApprovalIsRefused()
    {
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1))], _dir);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"a\"", "\"b\""));

        Assert.Throws<InvalidDataException>(() => ElevatedPlanFile.Read(path, hash));
    }

    [Fact]
    public void TheHelperMakesTheChangesAndReportsEachOne()
    {
        _registry.SetValue(RegistryHive.LocalMachine, Key, "a", RegistryValue.DWord(0));
        _tasks.Add(Task, enabled: true);
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1)), TaskOp(Task)], _dir);

        var code = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true);

        Assert.Equal(ElevatedHelper.Ok, code);
        Assert.Equal(RegistryValue.DWord(1), _registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
        Assert.False(_tasks.IsEnabled(Task));

        var outcomes = ElevatedPlanFile.ReadOutcomes(path);
        Assert.Equal(2, outcomes.Count);
        Assert.All(outcomes, o => Assert.Equal(ChangeStatus.Applied, o.Status));
        Assert.Equal(RegistryValue.DWord(0), outcomes[0].ReplacedValue);
        Assert.Equal(RegistryValue.DWord(1), outcomes[1].ReplacedValue);
    }

    [Fact]
    public void TheHelperWritesNothingWhenNotElevated()
    {
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1))], _dir);

        var code = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: false);

        Assert.Equal(ElevatedHelper.NotElevated, code);
        Assert.Null(_registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
        Assert.Empty(ElevatedPlanFile.ReadOutcomes(path));
    }

    [Fact]
    public void TheHelperRefusesATamperedPlanAndSaysWhy()
    {
        var (path, _) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1))], _dir);

        var code = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, new string('0', 64)], Store, isElevated: true);

        Assert.Equal(ElevatedHelper.Refused, code);
        Assert.Null(_registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
        Assert.Contains("modified", File.ReadAllText(ElevatedPlanFile.ErrorPath(path)));
    }

    [Fact]
    public void TheHelperRefusesThePlanWholeIfAnyOpIsUserScope()
    {
        // In the helper, HKCU belongs to whoever answered the UAC prompt.
        var userOp = MachineOp("b", RegistryValue.DWord(1)) with { Scope = LeverScope.User };
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1)), userOp], _dir);

        var code = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true);

        Assert.Equal(ElevatedHelper.Refused, code);
        Assert.Null(_registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
    }

    [Fact]
    public void TheHelperRefusesACurrentUserAddressEvenWhenMarkedMachine()
    {
        const string plain = @"Software\Vendor\App";
        var hkcu = MachineOp("a", RegistryValue.DWord(1)) with
        {
            Address = SettingAddress.Registry(RegistryHive.CurrentUser, plain, "a"),
        };
        var (path, hash) = ElevatedPlanFile.Write([hkcu], _dir);

        // Not even from the same account: only policies need the helper.
        var code = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true, new HelperChecks { FromThisAccount = _ => true });

        Assert.Equal(ElevatedHelper.Refused, code);
        Assert.Null(_registry.GetValue(RegistryHive.CurrentUser, plain, "a"));
    }

    [Fact]
    public void NothingIsWrittenUnlessTheAdministratorApprovesTheListInTheHelpersOwnWindow()
    {
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(7))], _dir);
        IReadOnlyList<string>? shown = null;

        var declined = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true,
            new HelperChecks { Confirm = (_, lines) => { shown = lines; return false; } });

        Assert.Equal(ElevatedHelper.Declined, declined);
        Assert.Null(_registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
        Assert.Equal([$@"Test: HKLM\{Key}\a → 7 (0x00000007)"], shown);
        Assert.Contains("did not approve", File.ReadAllText(ElevatedPlanFile.ErrorPath(path)));

        var (again, againHash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(7))], Path.Combine(_dir, "again"));
        Assert.Equal(ElevatedHelper.Ok, ElevatedHelper.Run([ElevatedPlanFile.Flag, again, againHash], Store, isElevated: true, new HelperChecks { Confirm = (_, _) => true }));
        Assert.Equal(RegistryValue.DWord(7), _registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
    }

    [Fact]
    public void AnUnsafeInstallFolderOrAPlanOnANetworkShareIsRefusedBeforeAnythingIsRead()
    {
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1))], _dir);

        var unsafeFolder = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true,
            new HelperChecks { FolderProblem = () => "Everyone can change the folder." });

        Assert.Equal(ElevatedHelper.Refused, unsafeFolder);
        Assert.Equal("Everyone can change the folder.", File.ReadAllText(ElevatedPlanFile.ErrorPath(path)));
        Assert.Null(_registry.GetValue(RegistryHive.LocalMachine, Key, "a"));

        Assert.Equal(ElevatedHelper.Refused, ElevatedHelper.Run([ElevatedPlanFile.Flag, @"\\server\share\plan.json", hash], Store, isElevated: true));
        Assert.False(HelperChecks.IsLocal(@"\\?\C:\plan.json"));
        Assert.True(HelperChecks.IsLocal(@"C:\Users\x\plan.json"));
    }

    [Fact]
    public void AUserPolicyIsWrittenOnlyWhenTheApproverIsTheUserWhoAsked()
    {
        const string policies = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
        var policy = MachineOp("NoDriveTypeAutoRun", RegistryValue.DWord(255)) with
        {
            Address = SettingAddress.Registry(RegistryHive.CurrentUser, policies, "NoDriveTypeAutoRun"),
        };

        // Approved from another account: that account's HKCU is the one this
        // process would write, so nothing is.
        var (other, otherHash) = ElevatedPlanFile.Write([policy], _dir);
        Assert.Equal(ElevatedHelper.Refused, ElevatedHelper.Run([ElevatedPlanFile.Flag, other, otherHash], Store, isElevated: true, new HelperChecks { FromThisAccount = _ => false }));
        Assert.Null(_registry.GetValue(RegistryHive.CurrentUser, policies, "NoDriveTypeAutoRun"));

        // Without a way to tell, the same.
        var (unknown, unknownHash) = ElevatedPlanFile.Write([policy], Path.Combine(_dir, "unknown"));
        Assert.Equal(ElevatedHelper.Refused, ElevatedHelper.Run([ElevatedPlanFile.Flag, unknown, unknownHash], Store, isElevated: true));

        var (same, sameHash) = ElevatedPlanFile.Write([policy], Path.Combine(_dir, "same"));
        // Asked of the open plan itself, not of a path that could be swapped.
        Assert.Equal(ElevatedHelper.Ok, ElevatedHelper.Run([ElevatedPlanFile.Flag, same, sameHash], Store, isElevated: true,
            new HelperChecks { FromThisAccount = stream => stream.Name == Path.GetFullPath(same) }));
        Assert.Equal(RegistryValue.DWord(255), _registry.GetValue(RegistryHive.CurrentUser, policies, "NoDriveTypeAutoRun"));
    }

    [Fact]
    public void TheHelperWillNotAppendToAnOutcomesFileThatAlreadyExists()
    {
        // Someone else's file, or a link to somewhere an administrator should
        // not be writing: refused before any change is made.
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1))], _dir);
        File.WriteAllText(ElevatedPlanFile.OutcomesPath(path), "");

        var code = ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true);

        Assert.Equal(ElevatedHelper.Refused, code);
        Assert.Null(_registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
    }

    [Fact]
    public void AFailedChangeIsReportedAndTheRestStillRun()
    {
        _tasks.Add(Task, enabled: true);
        _tasks.Lock(Task);
        var (path, hash) = ElevatedPlanFile.Write([TaskOp(Task), MachineOp("a", RegistryValue.DWord(1))], _dir);

        ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true);

        var outcomes = ElevatedPlanFile.ReadOutcomes(path);
        Assert.Equal(ChangeStatus.Failed, outcomes[0].Status);
        Assert.Equal(ChangeStatus.Applied, outcomes[1].Status);
    }

    [Fact]
    public void ALastLineCutOffMidWriteIsIgnored()
    {
        var (path, hash) = ElevatedPlanFile.Write([MachineOp("a", RegistryValue.DWord(1))], _dir);
        ElevatedHelper.Run([ElevatedPlanFile.Flag, path, hash], Store, isElevated: true);
        File.AppendAllText(ElevatedPlanFile.OutcomesPath(path), "{\"Status\":\"Appl");

        Assert.Single(ElevatedPlanFile.ReadOutcomes(path));
    }

    [Fact]
    public void ABadCommandLineIsRefused()
    {
        Assert.Equal(ElevatedHelper.Refused, ElevatedHelper.Run([ElevatedPlanFile.Flag], Store, isElevated: true));
        Assert.False(ElevatedHelper.IsRequested([]));
        Assert.True(ElevatedHelper.IsRequested([ElevatedPlanFile.Flag, "x", "y"]));
    }

    private static WriteOp MachineOp(string valueName, RegistryValue? newValue) =>
        new("test.lever", new AppKey("machine:test"), "Test", LeverScope.Machine, valueName,
            SettingAddress.Registry(RegistryHive.LocalMachine, Key, valueName), null, newValue);

    private static WriteOp TaskOp(string taskPath) =>
        new("startup.task", new AppKey($"task:{taskPath}"), taskPath, LeverScope.Machine, taskPath,
            SettingAddress.ScheduledTask(taskPath), RegistryValue.DWord(1), RegistryValue.DWord(0));
}
