using WinLevers.Core.Firewall;
using WinLevers.Core.Permissions;
using WinLevers.Core.Power;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Power;
using WinLevers.Presentation.Profiles;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>Shareable profiles: the file, the library, building one and applying one from someone else.</summary>
public sealed class SettingsProfileTests : IDisposable
{
    private static readonly DateTimeOffset When = new(2026, 11, 4, 10, 0, 0, TimeSpan.Zero);

    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();
    private readonly InMemoryRegistry _registry = new();
    private readonly InMemoryPower _power = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"winlevers-profiles-{Guid.NewGuid():n}");

    public SettingsProfileTests()
    {
        _registry.SetValue(RegistryHive.CurrentUser, ConsentStorePath.ForDesktop("microphone", @"C:\Apps\rec.exe"), "Value", RegistryValue.String(ConsentStoreLever.Allow));

        var screen = PowerCatalog.Find("screen.off")!;
        _power.Set(screen.Subgroup, screen.Setting, true, 600);
        _power.Set(screen.Subgroup, screen.Setting, false, 180);
    }

    public void Dispose()
    {
        _journal.Dispose();

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private ISettingStore Store => new MachineSettings(_registry, power: _power);

    [Fact]
    public void AProfileSurvivesTheTripThroughAFile()
    {
        var profile = new SettingsProfile("Support laptops", "For the help desk.", "Dimitrios", "PC-1", When,
            [new ProfileTweak("explorer.extensions", true)], [new ProfilePower("screen.off", true, 900)], ["block-smb-internet"],
            [new ProfileRule(new ProfileApp("app:x", Core.Apps.AppKind.Desktop, "Rec", null, ["rec.exe"]), "permission.microphone", "Deny")]);

        var json = profile.ToJson();
        var back = SettingsProfile.FromJson(json);

        Assert.Contains("\"kind\": \"winlevers-profile\"", json);
        Assert.Equal(profile.Name, back.Name);
        Assert.Equal(profile.Tweaks, back.Tweaks);
        Assert.Equal(profile.Power, back.Power);
        Assert.Equal(profile.FirewallPackages, back.FirewallPackages);
        Assert.Equal("Rec", Assert.Single(back.Permissions).App.DisplayName);
        Assert.Equal("1 tweak · 1 power setting · 1 firewall package · 1 app permission", back.Contents);
    }

    [Fact]
    public void AnOlderPermissionsOnlyProfileStillOpens()
    {
        var old = new Profile("Laptop", When, "PC-0",
            [new ProfileRule(new ProfileApp("app:x", Core.Apps.AppKind.Desktop, "Rec", null, ["rec.exe"]), "permission.microphone", "Deny")]);

        var back = SettingsProfile.FromJson(old.ToJson());

        Assert.Equal(("Laptop", "PC-0", 1), (back.Name, back.Machine, back.Permissions.Count));
        Assert.Empty(back.Tweaks);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"kind\":\"something-else\",\"format\":2,\"profile\":{\"name\":\"x\"}}")]
    [InlineData("{\"kind\":\"winlevers-profile\",\"format\":99,\"profile\":{\"name\":\"x\"}}")]
    [InlineData("{\"kind\":\"winlevers-profile\",\"format\":2,\"profile\":{\"name\":\"x\",\"tweaks\":[{\"on\":true}]}}")]
    public void WhatIsNotAProfileIsRefusedWithAReason(string json) =>
        Assert.Throws<InvalidDataException>(() => SettingsProfile.FromJson(json));

    [Fact]
    public void AHandWrittenProfileWithListsLeftOutStillOpens()
    {
        var back = SettingsProfile.FromJson("{\"kind\":\"winlevers-profile\",\"format\":2,\"profile\":{\"name\":\"  \",\"tweaks\":[{\"id\":\"explorer.hidden\",\"on\":true}]}}");

        Assert.Equal("Untitled profile", back.Name);
        Assert.Single(back.Tweaks);
        Assert.Empty(back.Power);
        Assert.Empty(back.Permissions);
    }

    [Fact]
    public void TheLibraryKeepsListsAndDeletesOnlyItsOwnFiles()
    {
        var library = new ProfileLibrary(_folder);
        var first = SettingsProfile.Empty("Office: PCs / 2", "PC-1", When) with { Tweaks = [new ProfileTweak("explorer.hidden", true)] };

        var path = library.Save(first);
        var second = library.Save(first with { SavedUtc = When.AddHours(1) });

        Assert.Equal("Office- PCs - 2.winlevers", Path.GetFileName(path));
        Assert.Equal("Office- PCs - 2 (2).winlevers", Path.GetFileName(second));
        Assert.Equal([second, path], library.List().Select(p => p.Path));

        // Saving over the one being edited keeps its file.
        Assert.Equal(path, library.Save(first with { Description = "edited" }, path));

        var outside = Path.Combine(Path.GetTempPath(), $"outside-{Guid.NewGuid():n}.winlevers");
        File.WriteAllText(outside, first.ToJson());
        library.Delete(outside);
        Assert.True(File.Exists(outside));
        File.Delete(outside);

        File.WriteAllText(Path.Combine(_folder, "broken.winlevers"), "{ not a profile");
        library.Delete(path);
        Assert.Single(library.List());
    }

    [Fact]
    public async Task ANewProfileStartsFromThisPcAndCarriesWhatIsTicked()
    {
        var hidden = TweakCatalog.All.Single(t => t.Id == "explorer.hidden");
        _registry.SetValue(hidden.Values[0].Hive, hidden.Values[0].Key, hidden.Values[0].Name, hidden.Values[0].On);
        var page = Page();

        await page.BeginNewAsync();

        Assert.True(page.Tweaks.Single(t => t.Tweak.Id == "explorer.hidden").Include);
        Assert.Equal(1, page.Tweaks.Count(t => t.Include));

        var screen = page.Power.Single(p => p.Row.Setting.Id == "screen.off");
        screen.Include = true;
        screen.Row.PluggedIn.Index = screen.Row.PluggedIn.Options.ToList().FindIndex(o => o.Value == 900);
        page.TakePermissionsFromThisPc();

        var profile = page.BuildProfile();

        Assert.Equal([new ProfileTweak("explorer.hidden", true)], profile.Tweaks);
        Assert.Equal([new ProfilePower("screen.off", true, 900), new ProfilePower("screen.off", false, 180)], profile.Power);
        Assert.Equal("permission.microphone", Assert.Single(profile.Permissions).LeverId);
        Assert.Contains("1 tweak", page.EditorSummary);
    }

    [Fact]
    public async Task EditingAProfileShowsItsValuesNotThisPcs()
    {
        var page = Page();
        var profile = SettingsProfile.Empty("Laptops", "PC-9", When) with
        {
            Tweaks = [new ProfileTweak("taskbar.left", false)],
            Power = [new ProfilePower("screen.off", true, 420)],
        };

        await page.BeginEditAsync(profile, null);

        var left = page.Tweaks.Single(t => t.Tweak.Id == "taskbar.left");
        Assert.True(left.Include);
        Assert.False(left.On);

        var screen = page.Power.Single(p => p.Row.Setting.Id == "screen.off");
        Assert.True(screen.Include);
        Assert.Equal(420u, screen.Row.PluggedIn.Value);
        Assert.Contains(screen.Row.PluggedIn.Labels, l => l == "7 minutes");
        Assert.Equal("Editing “Laptops”", page.EditorTitle);
    }

    [Fact]
    public async Task AProfileFromSomeoneElseIsComparedLineByLineAndAppliedAsOneBatch()
    {
        var page = Page();
        var profile = SettingsProfile.Empty("From a colleague", "PC-2", When) with
        {
            Tweaks = [new ProfileTweak("explorer.extensions", true), new ProfileTweak("no.such.tweak", true)],
            Power = [new ProfilePower("screen.off", true, 600), new ProfilePower("screen.off", false, 300), new ProfilePower("lid.action", true, 1), new ProfilePower("sleep.after", true, 999_999)],
            FirewallPackages = ["no-such-package"],
        };

        await page.OpenAsync(profile, "colleague.winlevers");

        Assert.Equal(7, page.ReviewItems.Count);
        Assert.True(page.ReviewItems.Single(i => i.Title == "Show file extensions").IsTicked);
        Assert.Equal("Same here", page.ReviewItems.Single(i => i.Title == "Turn off the screen after (plugged in)").Verdict);
        Assert.Equal("Not known to this version", page.ReviewItems.Single(i => i.Title == "no.such.tweak").Verdict);
        Assert.Equal("Not on this PC", page.ReviewItems.Single(i => i.Title == "Closing the lid (plugged in)").Verdict);
        Assert.Equal("Not a value it takes", page.ReviewItems.Single(i => i.Title == "Sleep after (plugged in)").Verdict);
        Assert.Equal("Not a package this version has", page.ReviewItems.Single(i => i.Title == "no-such-package").Verdict);
        Assert.Equal("TWEAKS", page.ReviewItems[0].GroupTitle);
        Assert.StartsWith("2 of 7 would change here, 2 ticked", page.ReviewSummary);

        var plan = page.PlanReview();

        Assert.Equal(["tweak.explorer.extensions", "power.screen.off"], plan.Ops.Select(o => o.LeverId));
        Assert.Equal(RegistryValue.DWord(300), plan.Ops[1].NewValue);

        page.TickAll(false);
        Assert.False(page.CanApply);
        Assert.Empty(page.PlanReview().Ops);
    }

    [Fact]
    public async Task ReSavingAProfileKeepsWhatItCarriedAndAddsNothingOfThisPcs()
    {
        var page = Page();
        var profile = SettingsProfile.Empty("Laptops", "PC-9", When) with { Power = [new ProfilePower("screen.off", true, 420)] };

        await page.BeginEditAsync(profile, null);

        Assert.False(page.IsDirty);
        Assert.Equal([new ProfilePower("screen.off", true, 420)], page.BuildProfile().Power);

        // Choosing the battery side here adds it; it was not carried before.
        var screen = page.Power.Single(p => p.Row.Setting.Id == "screen.off");
        screen.Row.OnBattery.Index = screen.Row.OnBattery.Options.ToList().FindIndex(o => o.Value == 300);

        Assert.True(page.IsDirty);
        Assert.Equal([new ProfilePower("screen.off", true, 420), new ProfilePower("screen.off", false, 300)], page.BuildProfile().Power);
    }

    [Fact]
    public void APowerBoxClearedByItsListKeepsTheRowsValue()
    {
        var page = new PowerViewModel(Store);
        page.Refresh();
        var screen = page.Rows.Single(r => r.Setting.Id == "screen.off");

        screen.PluggedIn.Index = -1;

        Assert.Equal(600u, screen.PluggedIn.Value);
        Assert.False(page.HasChanges);
    }

    [Fact]
    public void ThePartsOfACombinedBatchDoNotWaitOnEachOther()
    {
        var machine = new Core.Apply.BatchPlan([], [], Core.Apply.BatchPreview.Empty) { MachineFirst = true };

        Assert.False(BatchPlans.Combine([machine, Core.Apply.BatchPlan.Empty]).MachineFirst);
    }

    [Fact]
    public void AHandWrittenAppWithoutItsOptionalPartsStillMatches()
    {
        var back = SettingsProfile.FromJson("{\"kind\":\"winlevers-profile\",\"format\":2,\"profile\":{\"name\":\"x\",\"permissions\":[{\"app\":{\"kind\":\"Desktop\"},\"leverId\":\"permission.microphone\",\"value\":\"Deny\"}]}}");

        var app = Assert.Single(back.Permissions).App;
        Assert.Equal((string.Empty, 0), (app.Key, app.ExecutableNames.Count));
    }

    [Fact]
    public void ThePowerPageOffersWhatIsSetHereAndPlansOnlyChoices()
    {
        var page = new PowerViewModel(Store);
        page.Refresh();

        var screen = page.Rows.Single(r => r.Setting.Id == "screen.off");
        Assert.Equal("10 minutes", screen.PluggedIn.NowText);
        Assert.False(page.Rows.Single(r => r.Setting.Id == "lid.action").IsAvailable);
        Assert.False(page.HasChanges);

        screen.OnBattery.Index = screen.OnBattery.Options.ToList().FindIndex(o => o.Value == 0);

        Assert.True(page.HasChanges);
        var op = Assert.Single(page.Plan().Ops);
        Assert.Equal(RegistryValue.DWord(0), op.NewValue);
        Assert.StartsWith("1 change chosen", page.Status);
    }

    private ProfilesViewModel Page()
    {
        var shell = new ShellViewModel(_registry, new ApplyService(_registry, _journal, new NoSnapshots()), isElevated: false);
        shell.Rescan();
        var firewall = new FirewallViewModel(new InMemoryFirewall(), new InMemoryBlockedPrograms());
        return new ProfilesViewModel(Store, shell, firewall, new ProfileLibrary(_folder), new FixedClock());
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => When;
    }

    private sealed class NoSnapshots : WinLevers.Core.Apply.ISnapshotStore
    {
        public string Save(WinLevers.Core.Apply.Snapshot snapshot) => "memory://snapshot";
    }
}
