using Xunit;
using WinLevers.Core.EnvVars.Analysis;
using WinLevers.Core.EnvVars;

namespace WinLevers.Core.Tests.EnvVars;

public class PathFixPlannerTests
{
    [Fact]
    public void Remove_keeps_trailing_semicolon_and_kind()
    {
        var state = TestEnv.State(userPath: @"C:\A;C:\B;C:\C;");

        var plan = PathFixPlanner.Plan(state, [new RemoveEntry(EnvScope.User, 1)]);

        var change = Assert.Single(plan.Changes);
        Assert.Equal(@"C:\A;C:\C;", change.After!.RawValue);
        Assert.Equal(EnvValueKind.ExpandString, change.After.Kind);
        Assert.False(plan.RequiresElevation);
    }

    [Fact]
    public void Move_across_scopes_changes_both_and_requires_elevation()
    {
        var state = TestEnv.State(machinePath: @"C:\Old;C:\M", userPath: @"C:\New");

        var plan = PathFixPlanner.Plan(state, [new MoveEntry(EnvScope.User, 0, EnvScope.Machine, 0)]);

        Assert.Equal(2, plan.Changes.Count);
        Assert.Equal(@"C:\New;C:\Old;C:\M", plan.Changes.Single(c => c.Scope == EnvScope.Machine).After!.RawValue);
        Assert.Equal("", plan.Changes.Single(c => c.Scope == EnvScope.User).After!.RawValue);
        Assert.True(plan.RequiresElevation);
    }

    [Fact]
    public void Combined_edits_apply_against_original_positions()
    {
        var state = TestEnv.State(userPath: @"C:\A;C:\B;C:\C;C:\D");

        var plan = PathFixPlanner.Plan(state,
        [
            new RemoveEntry(EnvScope.User, 0),
            new MoveEntry(EnvScope.User, 3, EnvScope.User, 1),
            new ReplaceEntry(EnvScope.User, 2, @"C:\Cee"),
        ]);

        Assert.Equal(@"C:\D;C:\B;C:\Cee", Assert.Single(plan.Changes).After!.RawValue);
    }

    [Fact]
    public void Remove_wins_over_move_of_the_same_entry()
    {
        var state = TestEnv.State(userPath: @"C:\A;C:\B");

        var plan = PathFixPlanner.Plan(state, [new MoveEntry(EnvScope.User, 1, EnvScope.User, 0), new RemoveEntry(EnvScope.User, 1)]);

        Assert.Equal(@"C:\A", Assert.Single(plan.Changes).After!.RawValue);
    }

    [Fact]
    public void Set_kind_changes_only_the_kind()
    {
        var state = TestEnv.State(machinePath: @"%SystemRoot%", machineKind: EnvValueKind.String);

        var change = Assert.Single(PathFixPlanner.Plan(state, [new SetPathKind(EnvScope.Machine, EnvValueKind.ExpandString)]).Changes);

        Assert.Equal(@"%SystemRoot%", change.After!.RawValue);
        Assert.Equal(EnvValueKind.ExpandString, change.After.Kind);
        Assert.Equal(EnvValueKind.String, change.Before!.Kind);
    }

    [Fact]
    public void Moving_into_missing_user_path_creates_it()
    {
        var state = TestEnv.State(machinePath: @"C:\A;%MYTOOLS%");

        var plan = PathFixPlanner.Plan(state, [new MoveEntry(EnvScope.Machine, 1, EnvScope.User, null)]);

        var user = plan.Changes.Single(c => c.Scope == EnvScope.User);
        Assert.Equal(ChangeKind.Added, user.Kind);
        Assert.Equal("%MYTOOLS%", user.After!.RawValue);
    }

    [Fact]
    public void No_op_edits_give_an_empty_plan()
    {
        var state = TestEnv.State(userPath: @"C:\A");

        Assert.True(PathFixPlanner.Plan(state, [new ReplaceEntry(EnvScope.User, 0, @"C:\A")]).IsEmpty);
    }

    [Fact]
    public void Edits_for_missing_entries_are_rejected()
    {
        var state = TestEnv.State(userPath: @"C:\A");

        Assert.Throws<ArgumentException>(() => PathFixPlanner.Plan(state, [new RemoveEntry(EnvScope.User, 5)]));
    }

    [Fact]
    public void Applying_all_proposed_fixes_gives_a_clean_path()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\Windows\System32").WithDirectory(@"C:\Tools");
        var state = TestEnv.State(machinePath: @"%SystemRoot%\System32;C:\Gone", userPath: @"C:\Tools;;C:\windows\system32\");
        var analysis = TestEnv.Analyze(state, fs);

        var plan = PathFixPlanner.Plan(state, analysis.Findings.Where(f => f.Fix is not null).SelectMany(f => f.Fix!.Edits));
        var fixedState = state with
        {
            Machine = ApplyTo(state.Machine, plan, EnvScope.Machine),
            User = ApplyTo(state.User, plan, EnvScope.User),
        };

        Assert.Empty(TestEnv.Analyze(fixedState, fs).Findings);
    }

    private static List<EnvVariable> ApplyTo(IReadOnlyList<EnvVariable> variables, ChangePlan plan, EnvScope scope)
    {
        var changes = plan.Changes.Where(c => c.Scope == scope).ToList();
        return
        [
            .. variables.Where(v => !changes.Any(c => EnvNames.Comparer.Equals(c.Name, v.Name))),
            .. changes.Where(c => c.After is not null).Select(c => c.After!),
        ];
    }
}
