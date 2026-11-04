using WinLevers.Core.Apply;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using Xunit;

namespace WinLevers.Core.Tests.EnvVars;

/// <summary>Reading variables, and saving and undoing them through the ordinary apply pipeline.</summary>
public class EnvironmentWriteTests
{
    private const string UserKey = EnvironmentKeys.User;
    private const string MachineKey = EnvironmentKeys.Machine;

    private readonly InMemoryRegistry _registry = new();
    private readonly Journal _journal = new();
    private readonly Snapshots _snapshots = new();

    private MachineSettings Store => new(_registry);

    private EnvironmentReader Reader => new(_registry, new Dictionary<string, string>(), sessionId: 1);

    [Fact]
    public void ReadsBothScopesAndKeepsTheValueType()
    {
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Path", RegistryValue.ExpandString(@"%USERPROFILE%\bin"));
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "TEMP", RegistryValue.String(@"C:\Temp"));
        _registry.SetValue(RegistryHive.LocalMachine, MachineKey, "OS", RegistryValue.String("Windows_NT"));

        var state = Reader.Capture();

        var path = Assert.Single(state.User, v => v.Name == "Path");
        Assert.Equal(@"%USERPROFILE%\bin", path.RawValue);
        Assert.Equal(EnvValueKind.ExpandString, path.Kind);
        Assert.Equal(EnvValueKind.String, state.Find(EnvScope.User, "temp")!.Kind);
        Assert.Equal("Windows_NT", Assert.Single(state.Machine).RawValue);
    }

    [Fact]
    public void ValuesThatAreNotTextAreLeftOut()
    {
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Odd", RegistryValue.DWord(1));
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Fine", RegistryValue.String("x"));

        Assert.Equal(["Fine"], Reader.Read(EnvScope.User).Select(v => v.Name));
    }

    [Fact]
    public void VolatileVariablesIncludeTheSessionsOwnSubkey()
    {
        _registry.SetValue(RegistryHive.CurrentUser, EnvironmentKeys.Volatile, "LOGONSERVER", RegistryValue.String(@"\\PC"));
        _registry.SetValue(RegistryHive.CurrentUser, $@"{EnvironmentKeys.Volatile}\1", "CLIENTNAME", RegistryValue.String("Console"));

        Assert.Equal(["LOGONSERVER", "CLIENTNAME"], Reader.Read(EnvScope.Volatile).Select(v => v.Name));
    }

    [Fact]
    public void SessionVariablesAreTakenFromTheLookup()
    {
        var session = EnvironmentReader.SessionVariables(name => name == "SystemRoot" ? @"C:\Windows" : null);

        Assert.Equal(@"C:\Windows", Assert.Single(session).Value);
        Assert.True(session.ContainsKey("SYSTEMROOT"));
    }

    [Fact]
    public void AnEditIsOneGuardedWriteThatKeepsTheType()
    {
        var before = User("Path", @"C:\a", EnvValueKind.ExpandString);
        var plan = EnvironmentPlanner.Plan(Changes(new VariableChange(EnvScope.User, "Path", before, before with { RawValue = @"C:\a;C:\b" })));

        var op = Assert.Single(plan.Ops);
        Assert.Equal(EnvironmentKeys.Address(EnvScope.User, "Path"), op.Address);
        Assert.Equal(RegistryValue.ExpandString(@"C:\a"), op.OldValue);
        Assert.Equal(RegistryValue.ExpandString(@"C:\a;C:\b"), op.NewValue);
        Assert.Equal(LeverScope.User, op.Scope);
        Assert.Equal("Path", op.Target);
        Assert.True(op.RequireUnchanged);
        Assert.True(plan.MachineFirst);
    }

    [Fact]
    public void MachineVariablesAreMachineScopeAndPlannedFirst()
    {
        var plan = EnvironmentPlanner.Plan(Changes(
            new VariableChange(EnvScope.User, "A", null, User("A", "1")),
            new VariableChange(EnvScope.Machine, "B", null, Machine("B", "2"))));

        Assert.Equal([LeverScope.Machine, LeverScope.User], plan.Ops.Select(op => op.Scope));
        Assert.Equal(SettingStore.LocalMachine, plan.Ops[0].Address.Store);
        Assert.Equal("Machine variables", plan.Ops[0].AppDisplayName);
    }

    [Fact]
    public void ARenameWritesTheNewNameBeforeDeletingTheOld()
    {
        var before = User("OLD", "x");
        var plan = EnvironmentPlanner.Plan(Changes(new VariableChange(EnvScope.User, "NEW", before, before with { Name = "NEW" })));

        Assert.Collection(plan.Ops,
            op =>
            {
                Assert.Equal("NEW", op.Address.Name);
                Assert.Null(op.OldValue);
                Assert.NotNull(op.NewValue);
            },
            op =>
            {
                Assert.Equal("OLD", op.Address.Name);
                Assert.NotNull(op.OldValue);
                Assert.Null(op.NewValue);
            });
    }

    [Fact]
    public void AChangeOfCaseAloneIsWrittenToTheExistingName()
    {
        var before = User("Path", "x");
        var plan = EnvironmentPlanner.Plan(Changes(new VariableChange(EnvScope.User, "PATH", before, before with { Name = "PATH", RawValue = "y" })));

        Assert.Equal("Path", Assert.Single(plan.Ops).Address.Name);
    }

    [Fact]
    public void AnInvalidChangeIsRefusedBeforeAnythingIsPlanned()
    {
        Assert.Throws<ArgumentException>(() => EnvironmentPlanner.Plan(Changes(
            new VariableChange(EnvScope.User, "A=B", null, User("A=B", "x")))));
    }

    [Fact]
    public void SavingAndUndoingPutsEverythingBack()
    {
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Keep", RegistryValue.String("1"));
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Gone", RegistryValue.String("2"));
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Old", RegistryValue.String("3"));
        var state = Reader.Capture();

        var applied = Execute(EnvironmentPlanner.Plan(Changes(
            new VariableChange(EnvScope.User, "Keep", state.Find(EnvScope.User, "Keep"), User("Keep", "changed")),
            new VariableChange(EnvScope.User, "Gone", state.Find(EnvScope.User, "Gone"), null),
            new VariableChange(EnvScope.User, "New", state.Find(EnvScope.User, "Old"), User("New", "3")),
            new VariableChange(EnvScope.User, "Added", null, User("Added", "4")))));

        Assert.Equal(0, applied.FailCount);
        Assert.Equal(["Added", "Keep", "New"], Names(EnvScope.User));

        var revert = new RevertPlanner(Store).Plan(applied.Changes);
        Assert.Empty(revert.Skipped);
        Execute(revert.AsBatch());

        Assert.Equal(["Gone", "Keep", "Old"], Names(EnvScope.User));
        Assert.Equal("1", Reader.Capture().Find(EnvScope.User, "Keep")!.RawValue);
    }

    [Fact]
    public void AValueChangedSincePlanningIsNotOverwritten()
    {
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Path", RegistryValue.String(@"C:\a"));
        var before = Reader.Capture().Find(EnvScope.User, "Path")!;
        var plan = EnvironmentPlanner.Plan(Changes(new VariableChange(EnvScope.User, "Path", before, before with { RawValue = @"C:\mine" })));

        // An installer adds itself in the meantime.
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Path", RegistryValue.String(@"C:\a;C:\installer"));
        var result = Execute(plan);

        var change = Assert.Single(result.Changes);
        Assert.Equal(ChangeStatus.Failed, change.Status);
        Assert.Contains("changed this", change.FailureReason);
        Assert.Equal(RegistryValue.String(@"C:\a;C:\installer"), _registry.GetValue(RegistryHive.CurrentUser, UserKey, "Path"));
    }

    [Fact]
    public void AnOrdinaryOpStillOverwritesWhateverIsThere()
    {
        // Levers keep their behaviour: the guard is opt-in.
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "X", RegistryValue.String("now"));
        var op = new WriteOp("test.lever", EnvironmentPlanner.KeyFor(EnvScope.User), "Test", LeverScope.User, "X",
            EnvironmentKeys.Address(EnvScope.User, "X"), RegistryValue.String("then"), RegistryValue.String("new"));

        Assert.Equal(ChangeStatus.Applied, OpRunner.Run(Store, op).Status);
    }

    [Fact]
    public void WhenTheMachineHalfFailsTheUserHalfIsNotWritten()
    {
        _registry.SetValue(RegistryHive.CurrentUser, UserKey, "Path", RegistryValue.String(@"C:\tool"));
        var state = Reader.Capture();
        var userPath = state.Find(EnvScope.User, "Path")!;

        // Moving C:\tool from the user PATH to the machine PATH.
        var plan = EnvironmentPlanner.Plan(Changes(
            new VariableChange(EnvScope.User, "Path", userPath, null),
            new VariableChange(EnvScope.Machine, "Path", null, Machine("Path", @"C:\tool"))));

        var result = new BatchExecutor(Store, _snapshots, _journal, new FakeRunner(Store) { Decline = true }).Execute(plan);

        Assert.Equal(2, result.FailCount);
        Assert.Contains("machine-wide changes", result.Changes.Single(c => c.Op.Scope == LeverScope.User).FailureReason);
        Assert.Equal(RegistryValue.String(@"C:\tool"), _registry.GetValue(RegistryHive.CurrentUser, UserKey, "Path"));
        Assert.Empty(new RevertPlanner(Store).Plan(result.Changes).Ops);
    }

    [Fact]
    public void WhenTheMachineHalfLandsTheUserHalfFollows()
    {
        var plan = EnvironmentPlanner.Plan(Changes(
            new VariableChange(EnvScope.User, "A", null, User("A", "1")),
            new VariableChange(EnvScope.Machine, "B", null, Machine("B", "2"))));

        var result = new BatchExecutor(Store, _snapshots, _journal, new FakeRunner(Store)).Execute(plan);

        Assert.Equal(0, result.FailCount);
        Assert.Equal(["B", "A"], _journal.Changes.Select(c => c.Op.Target));
    }

    [Fact]
    public void WithoutAHelperMachineFirstStillRunsTheMachineHalfFirst()
    {
        var plan = EnvironmentPlanner.Plan(Changes(
            new VariableChange(EnvScope.User, "A", null, User("A", "1")),
            new VariableChange(EnvScope.Machine, "B", null, Machine("B", "2"))));

        Execute(plan);

        Assert.Equal(["B", "A"], _journal.Changes.Select(c => c.Op.Target));
    }

    [Fact]
    public void OnlyEnvironmentKeysCountAsVariables()
    {
        Assert.True(EnvironmentKeys.IsVariable(EnvironmentKeys.Address(EnvScope.User, "Path")));
        Assert.True(EnvironmentKeys.IsVariable(EnvironmentKeys.Address(EnvScope.Machine, "Path")));
        Assert.False(EnvironmentKeys.IsVariable(SettingAddress.Registry(RegistryHive.CurrentUser, @"Software\Environment", "Path")));
        Assert.False(EnvironmentKeys.IsVariable(SettingAddress.Service("Environment")));
    }

    private BatchResult Execute(BatchPlan plan) => new BatchExecutor(Store, _snapshots, _journal).Execute(plan);

    private List<string> Names(EnvScope scope) => [.. Reader.Read(scope).Select(v => v.Name).Order(StringComparer.Ordinal)];

    private static ChangePlan Changes(params VariableChange[] changes) => new(changes);

    private static EnvVariable User(string name, string value, EnvValueKind kind = EnvValueKind.String) =>
        new(EnvScope.User, name, value, kind);

    private static EnvVariable Machine(string name, string value, EnvValueKind kind = EnvValueKind.String) =>
        new(EnvScope.Machine, name, value, kind);

    /// <summary>Stands in for the administrator helper: runs the ops against the same store, or declines.</summary>
    private sealed class FakeRunner(ISettingStore store) : IElevatedRunner
    {
        public bool Decline { get; init; }

        public IReadOnlyList<OpOutcome> Run(IReadOnlyList<WriteOp> ops) => Decline
            ? [.. ops.Select(_ => new OpOutcome(ChangeStatus.Failed, null, "You declined the administrator prompt."))]
            : [.. ops.Select(op => OpRunner.Run(store, op))];
    }

    private sealed class Snapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "snapshot.json";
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
