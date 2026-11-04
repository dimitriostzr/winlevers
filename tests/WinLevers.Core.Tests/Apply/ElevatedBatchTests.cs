using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using Xunit;

namespace WinLevers.Core.Tests.Apply;

public class ElevatedBatchTests
{
    private const string Key = @"Software\Test";
    private const string Task = @"\Vendor\Updater";

    private readonly InMemoryRegistry _registry = new();
    private readonly InMemoryScheduledTasks _tasks = new();
    private readonly InMemoryServices _services = new();
    private readonly Journal _journal = new();
    private readonly Snapshots _snapshots = new();

    private MachineSettings Store => new(_registry, _tasks, _services);

    [Fact]
    public void MachineOpsGoToTheHelperAndUserOpsDoNot()
    {
        _tasks.Add(Task, enabled: true);
        var runner = new FakeRunner(Store);

        Execute(runner, UserOp("a", "x"), TaskOp(Task, enabled: false));

        var sent = Assert.Single(runner.Calls);
        Assert.Equal(SettingStore.ScheduledTask, Assert.Single(sent).Address.Store);
        Assert.Equal(RegistryValue.String("x"), _registry.GetValue(RegistryHive.CurrentUser, Key, "a"));
        Assert.False(_tasks.IsEnabled(Task));
    }

    [Fact]
    public void EveryMachineOpOfABatchGoesToTheHelperInOneCall()
    {
        // One UAC prompt per batch, not one per change.
        _tasks.Add(Task, enabled: true);
        _services.Add("Svc", ServiceStartTypes.Automatic);
        var runner = new FakeRunner(Store);

        Execute(runner, TaskOp(Task, enabled: false), UserOp("a", "x"), ServiceOp("Svc", ServiceStartTypes.Disabled));

        Assert.Equal(2, Assert.Single(runner.Calls).Count);
    }

    [Fact]
    public void UserOpsRunFirstAndPlanOrderIsKeptWithinEachScope()
    {
        _tasks.Add(@"\T1", enabled: true);
        _tasks.Add(@"\T2", enabled: true);
        var runner = new FakeRunner(Store);

        Execute(runner, TaskOp(@"\T1", false), UserOp("a", "x"), TaskOp(@"\T2", false), UserOp("b", "y"));

        Assert.Equal(["a", "b", @"\T1", @"\T2"], _journal.Changes.Select(c => c.Op.Target));
    }

    [Fact]
    public void WithoutAHelperMachineOpsRunHere()
    {
        // The app was started elevated: no second process, no prompt.
        _tasks.Add(Task, enabled: true);

        var result = new BatchExecutor(Store, _snapshots, _journal).Execute(Plan(TaskOp(Task, enabled: false)));

        Assert.Equal(1, result.OkCount);
        Assert.False(_tasks.IsEnabled(Task));
    }

    [Fact]
    public void TheHelpersOutcomesAreJournaledWithWhatTheyReplaced()
    {
        _services.Add("Svc", ServiceStartTypes.AutomaticDelayed);

        Execute(new FakeRunner(Store), ServiceOp("Svc", ServiceStartTypes.Disabled));

        var change = Assert.Single(_journal.Changes);
        Assert.Equal(ChangeStatus.Applied, change.Status);
        Assert.Equal(RegistryValue.String(ServiceStartTypes.AutomaticDelayed), change.ReplacedValue);
    }

    [Fact]
    public void ADeclinedPromptFailsEveryMachineOpAndWritesNothing()
    {
        _tasks.Add(Task, enabled: true);
        var runner = new FakeRunner(Store) { Decline = true };

        var result = Execute(runner, UserOp("a", "x"), TaskOp(Task, enabled: false));

        Assert.Equal(1, result.OkCount);
        Assert.Equal(1, result.FailCount);
        Assert.True(_tasks.IsEnabled(Task));
        Assert.Contains("declined", _journal.Changes.Single(c => c.Status == ChangeStatus.Failed).FailureReason);
    }

    [Fact]
    public void OpsTheHelperDidNotReportOnAreRecordedAsFailed()
    {
        // Not known to have happened is recorded as not having happened, and
        // a revert then leaves them alone rather than guessing.
        _tasks.Add(@"\T1", enabled: true);
        _tasks.Add(@"\T2", enabled: true);
        var runner = new FakeRunner(Store) { ReportOnly = 1 };

        var result = Execute(runner, TaskOp(@"\T1", false), TaskOp(@"\T2", false));

        Assert.Equal(1, result.OkCount);
        Assert.Equal(1, result.FailCount);
        Assert.Equal(2, _journal.Changes.Count);
    }

    [Fact]
    public void TheSnapshotCapturesATasksStateBeforeTheBatch()
    {
        _tasks.Add(Task, enabled: true);

        Execute(new FakeRunner(Store), TaskOp(Task, enabled: false));

        var entry = Assert.Single(Assert.Single(_snapshots.Saved).Entries);
        Assert.Equal(SettingAddress.ScheduledTask(Task), entry.Address);
        Assert.Equal(RegistryValue.DWord(1), entry.Value);
    }

    [Fact]
    public void RevertingADisabledTaskEnablesItAgainThroughTheHelper()
    {
        _tasks.Add(Task, enabled: true);
        var runner = new FakeRunner(Store);
        var applied = Execute(runner, TaskOp(Task, enabled: false));

        var revert = new RevertPlanner(Store).Plan(applied.Changes);
        new BatchExecutor(Store, _snapshots, _journal, runner).Execute(revert.AsBatch(), BatchKind.Revert);

        Assert.True(_tasks.IsEnabled(Task));
        Assert.Equal(2, runner.Calls.Count);
    }

    [Fact]
    public void ATaskChangedSinceIsNotReverted()
    {
        _tasks.Add(Task, enabled: true);
        var applied = Execute(new FakeRunner(Store), TaskOp(Task, enabled: false));

        // The user turned it back on in Task Scheduler themselves.
        _tasks.SetEnabled(Task, true);

        var revert = new RevertPlanner(Store).Plan(applied.Changes);

        Assert.Empty(revert.Ops);
        Assert.Equal(RevertSkipReason.Drifted, Assert.Single(revert.Skipped).Reason);
    }

    [Fact]
    public void ALockedServiceFailsOnlyItsOwnChange()
    {
        _services.Add("Locked", ServiceStartTypes.Automatic);
        _services.Add("Open", ServiceStartTypes.Automatic);
        _services.Lock("Locked");

        var result = Execute(new FakeRunner(Store),
            ServiceOp("Locked", ServiceStartTypes.Disabled), ServiceOp("Open", ServiceStartTypes.Disabled));

        Assert.Equal(1, result.OkCount);
        Assert.Equal(1, result.FailCount);
        Assert.Equal(ServiceStartTypes.Disabled, _services.GetStartType("Open"));
    }

    private BatchResult Execute(IElevatedRunner runner, params WriteOp[] ops) =>
        new BatchExecutor(Store, _snapshots, _journal, runner).Execute(Plan(ops));

    private static BatchPlan Plan(params WriteOp[] ops) =>
        new(ops, [], new BatchPreview(ops.Length, 1, 0, 0, 0, 0));

    private static WriteOp UserOp(string valueName, string value) =>
        new("test.lever", new AppKey("desktop:test"), "Test app", LeverScope.User, valueName,
            SettingAddress.Registry(RegistryHive.CurrentUser, Key, valueName), null, RegistryValue.String(value));

    private static WriteOp TaskOp(string taskPath, bool enabled) =>
        new("startup.task", new AppKey($"task:{taskPath}"), taskPath, LeverScope.Machine, taskPath,
            SettingAddress.ScheduledTask(taskPath), RegistryValue.DWord(enabled ? 0 : 1), RegistryValue.DWord(enabled ? 1 : 0));

    private static WriteOp ServiceOp(string name, string startType) =>
        new("startup.service", new AppKey($"service:{name}"), name, LeverScope.Machine, name,
            SettingAddress.Service(name), null, RegistryValue.String(startType));

    /// <summary>Stands in for the administrator helper: runs the ops against the same store.</summary>
    private sealed class FakeRunner(ISettingStore store) : IElevatedRunner
    {
        public List<IReadOnlyList<WriteOp>> Calls { get; } = [];

        public bool Decline { get; init; }

        public int? ReportOnly { get; init; }

        public IReadOnlyList<OpOutcome> Run(IReadOnlyList<WriteOp> ops)
        {
            Calls.Add(ops);

            if (Decline)
            {
                return [.. ops.Select(_ => new OpOutcome(ChangeStatus.Failed, null, "You declined the administrator prompt."))];
            }

            return [.. ops.Take(ReportOnly ?? ops.Count).Select(op => OpRunner.Run(store, op))];
        }
    }

    private sealed class Snapshots : ISnapshotStore
    {
        public List<Snapshot> Saved { get; } = [];

        public string Save(Snapshot snapshot)
        {
            Saved.Add(snapshot);
            return "snapshot.json";
        }
    }

    private sealed class Journal : IApplyJournal
    {
        public List<ChangeResult> Changes { get; } = [];

        public void BeginBatch(Guid batchId, BatchKind kind, DateTimeOffset startedUtc, string? snapshotPath)
        {
        }

        public void RecordChange(Guid batchId, ChangeResult change) => Changes.Add(change);

        public void CompleteBatch(Guid batchId, DateTimeOffset finishedUtc, int okCount, int failCount)
        {
        }
    }
}
