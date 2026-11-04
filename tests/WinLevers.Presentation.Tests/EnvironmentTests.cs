using WinLevers.Core.Apply;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.EnvVars;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Environment section: reading, saving through the journal, undoing, and the two pages.</summary>
public sealed class EnvironmentTests : IDisposable
{
    private static readonly Dictionary<string, string> Session = new(EnvNames.Comparer)
    {
        ["USERPROFILE"] = @"C:\Users\me",
        ["SystemRoot"] = @"C:\Windows",
    };

    private readonly InMemoryRegistry _registry = new();
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();
    private readonly CountingBroadcast _broadcast = new();
    private readonly Folders _folders = new(@"C:\Windows", @"C:\Users\me\bin", @"C:\Tools");

    public EnvironmentTests()
    {
        SetUser("Path", @"%USERPROFILE%\bin;C:\Gone", expand: true);
        SetUser("EDITOR", "code");
        SetMachine("Path", @"C:\Windows;C:\Tools;C:\Tools", expand: false);
        SetMachine("OS", "Windows_NT");
    }

    public void Dispose()
    {
        _journal.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void SavingWritesJournalsAndTellsRunningPrograms()
    {
        var state = Service().Load().State;
        var editor = state.Find(EnvScope.User, "EDITOR")!;

        var result = Service().Save(Plan(new VariableChange(EnvScope.User, "EDITOR", editor, editor with { RawValue = "vim" })));

        Assert.True(result.Succeeded);
        Assert.Equal(RegistryValue.String("vim"), _registry.GetValue(RegistryHive.CurrentUser, EnvironmentKeys.User, "EDITOR"));
        Assert.Equal(1, _broadcast.Count);
        Assert.Single(Apply().Recent());
    }

    [Fact]
    public void ASaveIsRefusedWholeIfAnyVariableChangedMeanwhile()
    {
        var state = Service().Load().State;
        var editor = state.Find(EnvScope.User, "EDITOR")!;
        var path = state.Find(EnvScope.User, "Path")!;

        SetUser("Path", @"C:\Installer", expand: true);

        var result = Service().Save(Plan(
            new VariableChange(EnvScope.User, "EDITOR", editor, editor with { RawValue = "vim" }),
            new VariableChange(EnvScope.User, "Path", path, path with { RawValue = "x" })));

        Assert.Null(result.Batch);
        Assert.Contains("changed by something else", result.Problem);
        Assert.Equal(RegistryValue.String("code"), _registry.GetValue(RegistryHive.CurrentUser, EnvironmentKeys.User, "EDITOR"));
        Assert.Empty(Apply().Recent());
        Assert.Equal(0, _broadcast.Count);
    }

    [Fact]
    public void AnInvalidPlanIsRefusedWithItsReason()
    {
        var result = Service().Save(Plan(new VariableChange(EnvScope.User, "A=B", null, new EnvVariable(EnvScope.User, "A=B", "x", EnvValueKind.String))));

        Assert.Null(result.Batch);
        Assert.Contains("not a valid variable name", result.Problem);
    }

    [Fact]
    public void UndoingASaveFromHistoryPutsItBackAndTellsRunningProgramsAgain()
    {
        var editor = Service().Load().State.Find(EnvScope.User, "EDITOR")!;
        var saved = Service().Save(Plan(new VariableChange(EnvScope.User, "EDITOR", editor, null))).Batch!;

        var apply = Apply();
        apply.Revert(saved.BatchId, apply.PlanRevert(saved.BatchId));

        Assert.Equal(RegistryValue.String("code"), _registry.GetValue(RegistryHive.CurrentUser, EnvironmentKeys.User, "EDITOR"));
        Assert.Equal(2, _broadcast.Count);
    }

    [Fact]
    public void AChangeThatIsNotAVariableDoesNotBroadcast()
    {
        var op = new Core.Levers.WriteOp("test", new Core.Apps.AppKey("desktop:x"), "X", Core.Levers.LeverScope.User, "x",
            SettingAddress.Registry(RegistryHive.CurrentUser, @"Software\Test", "x"), null, RegistryValue.String("1"));

        Apply().Apply(new BatchPlan([op], [], BatchPreview.Empty));

        Assert.Equal(0, _broadcast.Count);
    }

    [Fact]
    public void TheVariablesPageListsAScopeAndFiltersIt()
    {
        var page = LoadedSection().Variables;

        Assert.Equal(["EDITOR", "Path"], page.Variables.Select(v => v.Name));
        Assert.True(page.CanCreate);

        page.Filter = "code";

        Assert.Equal("EDITOR", Assert.Single(page.Variables).Name);
        Assert.Same(page.Variables[0], page.SelectedVariable);
    }

    [Fact]
    public void TheCombinedViewSaysWhereEachValueComesFromAndIsReadOnly()
    {
        var page = LoadedSection().Variables;
        page.SelectedScopeIndex = page.Scopes.ToList().FindIndex(s => s.Scope == EnvScope.Process);

        var path = page.Variables.Single(v => v.Name == "Path");
        Assert.Equal("from Machine + User", path.Origin);
        Assert.Equal(@"C:\Windows;C:\Tools;C:\Tools;C:\Users\me\bin;C:\Gone", path.Raw);
        Assert.Equal("from Windows", page.Variables.Single(v => v.Name == "SystemRoot").Origin);
        Assert.False(page.CanCreate);
        Assert.Null(page.BeginNew());
        Assert.Null(page.PlanDelete());
    }

    [Fact]
    public void AListVariableShowsItsEntriesExpandedAndMarksMissingFolders()
    {
        var page = LoadedSection().Variables;
        var path = page.Variables.Single(v => v.Name == "Path");

        Assert.True(path.IsList);
        Assert.Equal(@"C:\Users\me\bin", path.Items[0].Expanded);
        Assert.False(path.Items[0].IsMissing);
        Assert.True(path.Items[1].IsMissing);
    }

    [Fact]
    public void DeletingPlansOneRemoval()
    {
        var page = LoadedSection().Variables;
        page.SelectedVariable = page.Variables.Single(v => v.Name == "EDITOR");

        var change = Assert.Single(page.PlanDelete()!.Changes);

        Assert.Equal(ChangeKind.Removed, change.Kind);
        Assert.Equal("EDITOR", change.Name);
    }

    [Fact]
    public void TheEditorBuildsAChangeAndRefusesADuplicateName()
    {
        var page = LoadedSection().Variables;
        var editor = page.BeginNew()!;

        editor.Name = "path";
        Assert.False(editor.CanSave);
        Assert.Contains("already a user variable", editor.Error);

        editor.Name = "JAVA_HOME";
        editor.Text = @"C:\Java";
        var change = editor.BuildChange()!;

        Assert.Equal(ChangeKind.Added, change.Kind);
        Assert.Equal(EnvValueKind.ExpandString, change.After!.Kind);
    }

    [Fact]
    public void ChangingOnlyTheCapitalsOfANameIsExplainedAndNotSaved()
    {
        var page = LoadedSection().Variables;
        page.SelectedVariable = page.Variables.Single(v => v.Name == "EDITOR");
        var editor = page.BeginEdit()!;

        editor.Name = "Editor";

        Assert.False(editor.CanSave);
        Assert.Contains("stays EDITOR", editor.Warning);
    }

    [Fact]
    public void TheListEditorKeepsEntriesInOrderAndJoinsThemBack()
    {
        var page = LoadedSection().Variables;
        page.SelectedVariable = page.Variables.Single(v => v.Name == "Path");
        var editor = page.BeginEdit()!;

        Assert.True(editor.IsListMode);
        editor.Move(1, 0);

        Assert.Equal(@"C:\Gone;%USERPROFILE%\bin", editor.BuildChange()!.After!.RawValue);
    }

    [Fact]
    public void ThePathPageReportsFindingsAndPlansTheTickedFixes()
    {
        var page = LoadedSection().Path;

        Assert.NotEmpty(page.Findings);
        Assert.Equal(3, page.MachineEntries.Count);
        Assert.Equal(2, page.UserEntries.Count);
        Assert.Null(page.PlanFixes());

        var duplicate = page.Findings.First(f => f.Finding.RuleId == Core.EnvVars.Analysis.RuleIds.Duplicate && f.HasFix);
        duplicate.IsSelected = true;

        Assert.True(page.CanReviewFixes);
        var change = Assert.Single(page.PlanFixes()!.Changes);
        Assert.Equal(EnvScope.Machine, change.Scope);
        Assert.Equal(@"C:\Windows;C:\Tools", change.After!.RawValue);
    }

    [Fact]
    public void SelectingAFindingMarksItsEntries()
    {
        var page = LoadedSection().Path;

        page.SelectedFinding = page.Findings.First(f => f.Finding.RuleId == Core.EnvVars.Analysis.RuleIds.Dead);

        Assert.True(page.UserEntries[1].IsHighlighted);
        Assert.False(page.UserEntries[0].IsHighlighted);
    }

    [Fact]
    public void ThePreviewShowsAListVariableAsAddedAndRemovedEntries()
    {
        var before = new EnvVariable(EnvScope.User, "Path", @"C:\a;C:\b", EnvValueKind.ExpandString);
        var preview = new EnvironmentPreviewViewModel(Plan(new VariableChange(EnvScope.User, "Path", before, before with { RawValue = @"C:\a;C:\c" })));

        Assert.Equal("1 variable will change", preview.Summary);
        Assert.Equal(["  C:\\a", "\u2212 C:\\b", "+ C:\\c"], Assert.Single(preview.Changes).Lines.Select(l => $"{l.Marker} {l.Text}"));
        Assert.False(preview.RequiresElevation);
    }

    private EnvironmentViewModel LoadedSection()
    {
        var section = new EnvironmentViewModel(Service());
        section.RefreshAsync().GetAwaiter().GetResult();
        return section;
    }

    private EnvironmentService Service() =>
        new(new EnvironmentReader(_registry, Session), _folders, Apply());

    private ApplyService Apply() => new(new MachineSettings(_registry), _journal, new NullSnapshots(), null, _broadcast);

    private static ChangePlan Plan(params VariableChange[] changes) => new(changes);

    private void SetUser(string name, string value, bool expand = false) =>
        _registry.SetValue(RegistryHive.CurrentUser, EnvironmentKeys.User, name,
            expand ? RegistryValue.ExpandString(value) : RegistryValue.String(value));

    private void SetMachine(string name, string value, bool expand = false) =>
        _registry.SetValue(RegistryHive.LocalMachine, EnvironmentKeys.Machine, name,
            expand ? RegistryValue.ExpandString(value) : RegistryValue.String(value));

    private sealed class CountingBroadcast : IEnvironmentBroadcast
    {
        public int Count { get; private set; }

        public void Broadcast() => Count++;
    }

    private sealed class NullSnapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "memory://snapshot";
    }

    /// <summary>A file system with the given folders and nothing in them.</summary>
    private sealed class Folders(params string[] existing) : IFileSystem
    {
        private readonly HashSet<string> _existing = new(existing, StringComparer.OrdinalIgnoreCase);

        public bool DirectoryExists(string path) => _existing.Contains(path.TrimEnd('\\'));

        public IReadOnlyList<FileEntry> GetFiles(string directory) => [];
    }
}
