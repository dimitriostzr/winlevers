using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using WinLevers.Presentation.Tweaks;
using Xunit;

namespace WinLevers.Presentation.Tests.Tweaks;

/// <summary>The Tweaks and Import a .reg file pages.</summary>
public class TweaksViewModelTests
{
    private readonly InMemoryRegistry _registry = new();

    private ISettingStore Store => new MachineSettings(_registry);

    [Fact]
    public void RefreshGroupsTheCatalogueAndReadsEachState()
    {
        var tweak = TweakCatalog.All.First();
        foreach (var value in tweak.Values)
        {
            _registry.SetValue(value.Hive, value.Key, value.Name, value.On);
        }

        var page = new TweaksViewModel(Store);
        page.Refresh();

        Assert.Equal(TweakCatalog.All.Select(t => t.Category).Distinct().Count(), page.Groups.Count);
        Assert.Equal(TweakState.On, page.Rows.Single(r => r.Tweak == tweak).State);
        Assert.StartsWith("1 of ", page.Status);

        page.Refresh();
        Assert.Equal(TweakCatalog.All.Select(t => t.Category).Distinct().Count(), page.Groups.Count);
    }

    [Fact]
    public void ATickedTweakTheFilterHidesIsNotApplied()
    {
        var page = new TweaksViewModel(Store);
        page.Refresh();
        page.Rows.Single(r => r.Tweak.Id == "explorer.extensions").IsTicked = true;
        page.Rows.Single(r => r.Tweak.Id == "security.autoplay").IsTicked = true;

        page.Search = "AutoPlay";

        Assert.Equal(["tweak.security.autoplay"], page.Plan(on: true).Ops.Select(o => o.LeverId).Distinct());

        // A package clears the filters so all of its tweaks can be seen.
        page.Tick(TweakCatalog.Packages.First());
        Assert.Empty(page.Search);
        Assert.Equal(TweakCatalog.All.Count, page.VisibleRows.Count);
    }

    [Fact]
    public void SearchCategoryAndStateNarrowTheListAndSelectAllSeesOnlyWhatIsShown()
    {
        var tweak = TweakCatalog.All.Single(t => t.Id == "explorer.extensions");
        _registry.SetValue(tweak.Values[0].Hive, tweak.Values[0].Key, tweak.Values[0].Name, tweak.Values[0].On);
        var page = new TweaksViewModel(Store);
        page.Refresh();

        page.Search = "HideFileExt";
        Assert.Equal([tweak], page.VisibleRows.Select(r => r.Tweak));
        Assert.EndsWith("· 1 shown", page.Status);

        page.Search = string.Empty;
        page.CategoryIndex = page.Categories.ToList().IndexOf("Security");
        Assert.All(page.VisibleRows, r => Assert.Equal("Security", r.Tweak.Category));
        Assert.Single(page.Groups);

        page.CategoryIndex = 0;
        page.StateIndex = 1;
        Assert.Equal([tweak], page.VisibleRows.Select(r => r.Tweak));

        page.Search = "no such tweak";
        Assert.True(page.IsEmpty);
        Assert.Empty(page.Groups);
    }

    [Fact]
    public void APackageTicksExactlyItsTweaksAndPlansThem()
    {
        var page = new TweaksViewModel(Store);
        page.Refresh();
        var package = TweakCatalog.Packages.First();

        page.Tick(package);

        Assert.Equal(package.TweakIds.OrderBy(i => i), page.Rows.Where(r => r.IsTicked).Select(r => r.Tweak.Id).OrderBy(i => i));
        Assert.NotEmpty(page.Plan(on: true).Ops);
    }

    [Fact]
    public void AnImportedFileIsComparedWithThePc()
    {
        _registry.SetValue(RegistryHive.CurrentUser, @"Software\Test", "Same", RegistryValue.DWord(1));
        var page = new RegImportViewModel(Store);

        page.Load("test.reg", "[HKEY_CURRENT_USER\\Software\\Test]\n\"Same\"=dword:00000001\n\"New\"=\"x\"\n[HKEY_CLASSES_ROOT\\.foo]\n@=\"bar\"\n");

        Assert.Equal(2, page.Entries.Count);
        Assert.Equal("Already set", page.Entries.Single(e => e.Entry.Name == "Same").Effect);
        Assert.Equal("not set", page.Entries.Single(e => e.Entry.Name == "New").Now);
        Assert.True(page.CanApply);
        Assert.True(page.HasSkipped);
        Assert.Single(page.Plan().Ops);
    }

    [Fact]
    public void NothingToApplyUntilAFileIsOpened()
    {
        var page = new RegImportViewModel(Store);

        Assert.False(page.CanApply);
        Assert.Empty(page.Plan().Ops);
    }
}
