using Xunit;
using WinLevers.Core.EnvVars.Analysis;
using WinLevers.Core.EnvVars;

namespace WinLevers.Core.Tests.EnvVars;

public class RuleTests
{
    private const string WindowsApps = @"C:\Users\me\AppData\Local\Microsoft\WindowsApps";

    [Fact]
    public void Duplicates_are_compared_after_expansion_ignoring_case_and_trailing_slash()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\Windows\System32");
        var analysis = TestEnv.Analyze(TestEnv.State(machinePath: @"%SystemRoot%\system32", userPath: @"C:\WINDOWS\System32\"), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Duplicate);
        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal([new RemoveEntry(EnvScope.User, 0)], finding.Fix!.Edits);
        Assert.False(finding.Fix.RequiresElevation);
    }

    [Fact]
    public void Dead_folder_is_reported_once_with_all_copies_and_not_as_duplicate()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\Windows");
        var analysis = TestEnv.Analyze(TestEnv.State(machinePath: @"C:\Gone", userPath: @"C:\Gone\"), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Dead);
        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal(2, finding.Fix!.Edits.Count);
        Assert.True(finding.Fix.RequiresElevation);
        Assert.DoesNotContain(analysis.Findings, f => f.RuleId == RuleIds.Duplicate);
    }

    [Fact]
    public void Dead_folder_names_the_app_that_probably_left_it()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\Windows");
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: @"%LOCALAPPDATA%\Programs\Python\Python311\Scripts"), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Dead);
        Assert.Contains("Python 3.11", finding.Explanation);
    }

    [Fact]
    public void Folder_on_missing_drive_is_only_info()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\Windows");
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: @"Q:\tools"), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Dead);
        Assert.Equal(Severity.Info, finding.Severity);
        Assert.Contains("Q:", finding.Explanation);
    }

    [Fact]
    public void Store_alias_hiding_real_python_is_a_warning_with_a_move_fix()
    {
        var fs = new FakeFileSystem()
            .WithAlias(WindowsApps, "python.exe")
            .WithDirectory(@"C:\Python312", "python.exe", "readme.txt");
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: $@"{WindowsApps};C:\Python312"), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Shadowing);
        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Contains("Microsoft Store", finding.Title);
        Assert.Equal([new MoveEntry(EnvScope.User, 1, EnvScope.User, 0)], finding.Fix!.Edits);
    }

    [Fact]
    public void Store_alias_losing_to_real_program_is_not_reported()
    {
        var fs = new FakeFileSystem()
            .WithDirectory(@"C:\Python311", "python.exe")
            .WithAlias(WindowsApps, "python.exe");
        var analysis = TestEnv.Analyze(TestEnv.State(machinePath: @"C:\Python311", userPath: WindowsApps), fs);

        Assert.Empty(analysis.Findings);
    }

    [Fact]
    public void Machine_entry_hiding_user_entry_is_reported_as_scope_order()
    {
        var fs = new FakeFileSystem()
            .WithDirectory(@"C:\Old", "tool.exe")
            .WithDirectory(@"C:\New", "tool.cmd");
        var analysis = TestEnv.Analyze(TestEnv.State(machinePath: @"C:\Old", userPath: @"C:\New"), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.ScopeOrder);
        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal([new MoveEntry(EnvScope.User, 0, EnvScope.Machine, 0)], finding.Fix!.Edits);
        Assert.True(finding.Fix.RequiresElevation);
    }

    [Fact]
    public void Shadowing_respects_PATHEXT()
    {
        var fs = new FakeFileSystem()
            .WithDirectory(@"C:\A", "tool.txt", "only.exe")
            .WithDirectory(@"C:\B", "tool.exe", "only.ps1");
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: @"C:\A;C:\B"), fs);

        Assert.DoesNotContain(analysis.Findings, f => f.RuleId == RuleIds.Shadowing);
    }

    [Fact]
    public void Same_scope_shadowing_is_info()
    {
        var fs = new FakeFileSystem()
            .WithDirectory(@"C:\A", "tool.exe")
            .WithDirectory(@"C:\B", "tool.exe");
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: @"C:\A;C:\B"), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Shadowing);
        Assert.Equal(Severity.Info, finding.Severity);
    }

    [Fact]
    public void Undefined_variable_is_an_error_without_automatic_fix()
    {
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: @"%NOPE%\bin"));

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Unresolved);
        Assert.Equal(Severity.Error, finding.Severity);
        Assert.Null(finding.Fix);
        Assert.DoesNotContain(analysis.Findings, f => f.RuleId == RuleIds.Dead);
    }

    [Fact]
    public void Machine_entry_using_user_variable_is_moved_to_user_path()
    {
        var analysis = TestEnv.Analyze(TestEnv.State(
            machinePath: @"%SystemRoot%;%MYTOOLS%\bin",
            userPath: @"C:\Other",
            user: [TestEnv.User("MYTOOLS", @"D:\tools")]));

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Unresolved);
        Assert.Equal([new MoveEntry(EnvScope.Machine, 1, EnvScope.User, 0)], finding.Fix!.Edits);
    }

    [Fact]
    public void RegSz_path_with_references_is_an_error_and_not_reported_as_dead()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\Windows\system32");
        var analysis = TestEnv.Analyze(TestEnv.State(machinePath: @"%SystemRoot%\system32", machineKind: EnvValueKind.String), fs);

        var finding = Assert.Single(analysis.Findings);
        Assert.Equal(RuleIds.PathKind, finding.RuleId);
        Assert.Equal([new SetPathKind(EnvScope.Machine, EnvValueKind.ExpandString)], finding.Fix!.Edits);
    }

    [Fact]
    public void Malformed_entries_are_reported()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\A").WithDirectory(@"C:\Program Files\X");
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: "C:\\A;;\"C:\\Program Files\\X\";bin"), fs);

        var malformed = analysis.Findings.Where(f => f.RuleId == RuleIds.Malformed).ToList();
        Assert.Contains(malformed, f => f.Title.StartsWith("Empty", StringComparison.Ordinal) && f.Severity == Severity.Info);
        Assert.Contains(malformed, f => f.Title.StartsWith("Quotes", StringComparison.Ordinal)
            && f.Fix!.Edits.SequenceEqual([new ReplaceEntry(EnvScope.User, 2, @"C:\Program Files\X")]));
        Assert.Contains(malformed, f => f.Title.StartsWith("Not a full path", StringComparison.Ordinal) && f.Severity == Severity.Warning);
    }

    [Fact]
    public void Trailing_semicolon_is_not_an_empty_entry()
    {
        var fs = new FakeFileSystem().WithDirectory(@"C:\A");
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: @"C:\A;"), fs);

        Assert.Empty(analysis.Findings);
    }

    [Theory]
    [InlineData(1500, null)]
    [InlineData(1900, Severity.Info)]
    [InlineData(2500, Severity.Warning)]
    [InlineData(4200, Severity.Error)]
    public void Length_thresholds(int length, Severity? expected)
    {
        var dir = @"C:\" + new string('a', length - 3);
        var fs = new FakeFileSystem().WithDirectory(dir);
        var analysis = TestEnv.Analyze(TestEnv.State(userPath: dir), fs);

        var finding = analysis.Findings.SingleOrDefault(f => f.RuleId == RuleIds.Length);
        Assert.Equal(expected, finding?.Severity);
    }

    [Fact]
    public void Length_finding_mentions_savings_from_other_fixes()
    {
        var dir = @"C:\" + new string('a', 1200);
        var fs = new FakeFileSystem().WithDirectory(dir);
        var analysis = TestEnv.Analyze(TestEnv.State(machinePath: dir, userPath: dir), fs);

        var finding = Assert.Single(analysis.Findings, f => f.RuleId == RuleIds.Length);
        Assert.Contains($"save about {dir.Length + 1} characters", finding.Explanation);
    }

    [Fact]
    public void Healthy_path_has_no_findings()
    {
        var fs = new FakeFileSystem()
            .WithDirectory(@"C:\Windows\system32", "cmd.exe")
            .WithDirectory(@"C:\Tools", "jq.exe");
        var analysis = TestEnv.Analyze(TestEnv.State(machinePath: @"%SystemRoot%\system32;", userPath: @"C:\Tools"), fs);

        Assert.Empty(analysis.Findings);
        Assert.Equal(2, analysis.Entries.Count);
    }
}
