using WinLevers.Core.EnvVars;
using WinLevers.Presentation.EnvVars;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>What installers changed in the environment, putting it back, and profiles.</summary>
public class EnvProfilesTests
{
    private static EnvVariable User(string name, string value) => new(EnvScope.User, name, value, EnvValueKind.String);

    private static EnvVariable Machine(string name, string value) => new(EnvScope.Machine, name, value, EnvValueKind.String);

    private EnvironmentState _state = new() { User = [User("Path", @"C:\Tools"), User("EDITOR", "code")], Machine = [Machine("Path", @"C:\Windows")] };

    private readonly MemoryStore _store = new();

    [Fact]
    public void TheFirstVisitKeepsACopyAndTheNextShowsWhatChanged()
    {
        var page = new EnvProfilesViewModel(() => _state, _store);
        page.Refresh();
        Assert.False(page.HasChanges);

        _state = _state with { User = [User("Path", @"C:\Tools;C:\Java\bin"), User("JAVA_HOME", @"C:\Java")] };
        page.Refresh();

        Assert.Equal(["EDITOR (you)", "JAVA_HOME (you)", "Path (you)"], page.Changes.Select(c => c.Title).Order());
        Assert.Equal(@"+ C:\Java\bin", page.Changes.Single(c => c.Change.Name == "Path").Detail);
        Assert.Equal("Removed", page.Changes.Single(c => c.Change.Name == "EDITOR").Kind);
    }

    [Fact]
    public void PuttingBackReversesEachChange()
    {
        var page = new EnvProfilesViewModel(() => _state, _store);
        page.Refresh();
        _state = _state with { User = [User("Path", @"C:\Tools;C:\Java\bin"), User("EDITOR", "code"), User("JAVA_HOME", @"C:\Java")] };
        page.Refresh();

        var plan = page.PlanPutBack(page.Changes);

        Assert.Equal(ChangeKind.Removed, plan.Changes.Single(c => c.Name == "JAVA_HOME").Kind);
        Assert.Equal(@"C:\Tools", plan.Changes.Single(c => c.Name == "Path").After!.RawValue);
    }

    [Fact]
    public void WinLeversOwnSavesAreNotShownAsSomeoneElses()
    {
        var page = new EnvProfilesViewModel(() => _state, _store);
        page.Refresh();

        var mine = new ChangePlan([new VariableChange(EnvScope.User, "EDITOR", User("EDITOR", "code"), User("EDITOR", "vim"))]);
        _state = _state with { User = [User("Path", @"C:\Tools"), User("EDITOR", "vim"), User("NEW", "1")] };
        page.NoteSaved(mine);
        page.Refresh();

        Assert.Equal("NEW (you)", Assert.Single(page.Changes).Title);
    }

    [Fact]
    public void AProfileLoadsBackAddingAndChangingAndOnlyRemovesWhenExact()
    {
        var page = new EnvProfilesViewModel(() => _state, _store) { NewName = "Work" };
        page.Refresh();
        page.SaveProfile();

        _state = _state with { User = [User("Path", @"C:\Other"), User("EXTRA", "1")] };
        var row = Assert.Single(page.Profiles);

        var plan = page.PlanLoad(row);
        Assert.Equal(["EDITOR", "Path"], plan.Changes.Select(c => c.Name).Order());
        Assert.DoesNotContain(plan.Changes, c => c.Scope == EnvScope.Machine);

        page.Exact = true;
        Assert.Contains(page.PlanLoad(row).Changes, c => c.Name == "EXTRA" && c.Kind == ChangeKind.Removed);
    }

    [Fact]
    public void AnImportThatWouldReplaceASavedProfileNamesIt()
    {
        var page = new EnvProfilesViewModel(() => _state, _store) { NewName = "Work" };
        page.Refresh();
        page.SaveProfile();
        var json = page.Export();

        var fresh = new EnvProfilesViewModel(() => _state, new MemoryStore());
        Assert.Empty(fresh.NamesReplacedBy(json));
        Assert.Equal(["Work"], page.NamesReplacedBy(json));
        Assert.Empty(page.NamesReplacedBy("not json"));
    }

    private sealed class MemoryStore : IEnvironmentProfileStore
    {
        private IReadOnlyList<EnvironmentProfile> _profiles = [];
        private EnvironmentSeen? _seen;

        public IReadOnlyList<EnvironmentProfile> LoadProfiles() => _profiles;

        public void SaveProfiles(IReadOnlyList<EnvironmentProfile> profiles) => _profiles = profiles;

        public EnvironmentSeen? LoadSeen() => _seen;

        public void SaveSeen(EnvironmentSeen seen) => _seen = seen;
    }
}
