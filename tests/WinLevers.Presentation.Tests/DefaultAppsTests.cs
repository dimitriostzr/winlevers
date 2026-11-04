using WinLevers.Core.Programs;
using WinLevers.Presentation.Programs;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Default apps page: grouping, and noticing a default that was reset.</summary>
public class DefaultAppsTests
{
    private readonly FakeApps _apps = new();
    private readonly MemorySeen _seen = new();

    [Fact]
    public void TheFirstVisitKeepsACopyAndAResetShowsNextTime()
    {
        var page = new DefaultAppsViewModel(_apps, _seen);
        page.Refresh();
        Assert.False(page.HasChanges);
        Assert.Contains(page.Groups, g => g.Key == "Documents");

        _apps.Pdf = "Microsoft Edge";
        page.Refresh();

        var change = Assert.Single(page.Changes);
        Assert.Equal((".pdf", "Adobe Acrobat", "Microsoft Edge"), (change.Type, change.Before, change.After));

        page.Remember();
        page.Refresh();
        Assert.False(page.HasChanges);
    }

    [Fact]
    public void EveryChosenTypeIsOneTickAway()
    {
        var page = new DefaultAppsViewModel(_apps, _seen) { ShowAllChosen = true };

        Assert.Contains(page.Groups, g => g.Key == "Other types you chose" && g.Any(a => a.Type == ".nupkg"));
    }

    private sealed class FakeApps : IDefaultApps
    {
        public string Pdf { get; set; } = "Adobe Acrobat";

        public IReadOnlyList<DefaultApp> Read(IEnumerable<(string Type, string Group)> types) =>
            [.. types.Select(t => new DefaultApp(t.Type, t.Group, "ProgId", t.Type == ".pdf" ? Pdf : "Some app", null))];

        public IReadOnlyList<string> ChosenTypes() => [".pdf", ".nupkg"];

        public bool Choose(string type, IntPtr owner) => true;
    }

    private sealed class MemorySeen : IDefaultAppsSeenStore
    {
        private IReadOnlyDictionary<string, string>? _seen;

        public IReadOnlyDictionary<string, string>? Load() => _seen;

        public void Save(IReadOnlyDictionary<string, string> seen) => _seen = seen;
    }
}
