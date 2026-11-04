using System.Text.Json;
using WinLevers.Core.Permissions;
using WinLevers.Core.Registry;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Home;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>Turning areas and pages off in Settings, and what the shell and Home's shortcuts make of it.</summary>
public sealed class FeaturesTests : IDisposable
{
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();
    private readonly FeatureSettings _saved = new();
    private int _saves;

    public void Dispose() => _journal.Dispose();

    [Fact]
    public void EverythingIsOnUntilTurnedOff()
    {
        var features = Features();

        Assert.All(Enum.GetValues<AppSection>(), area => Assert.True(features.IsOn(area)));
        Assert.All(Enum.GetValues<LensKind>(), page => Assert.True(features.IsOn(page)));
        Assert.Equal(0, features.OffCount);
    }

    [Fact]
    public void AnAreaThatIsOffTakesItsPagesWithItAndKeepsTheirOwnSwitches()
    {
        var features = Features();
        features.Set(LensKind.NetworkScanner, false);
        features.Set(AppSection.Network, false);

        Assert.False(features.IsOn(AppSection.Network));
        Assert.False(features.IsOn(LensKind.NetworkDns));
        Assert.True(features.IsPageSwitchOn(LensKind.NetworkDns));
        Assert.Equal(["Network"], _saved.OffAreas);
        Assert.Equal(["NetworkScanner"], _saved.OffPages);

        features.Set(AppSection.Network, true);

        Assert.True(features.IsOn(LensKind.NetworkDns));
        Assert.False(features.IsOn(LensKind.NetworkScanner));
    }

    [Fact]
    public void TheWayBackAndTheWayToUndoCannotBeTurnedOff()
    {
        var features = Features();

        foreach (var area in new[] { AppSection.Home, AppSection.History, AppSection.Settings, AppSection.About })
        {
            features.Set(area, false);
            Assert.True(features.IsOn(area));
        }

        features.Set(LensKind.History, false);
        features.Set(LensKind.AllApps, false);
        features.Set(LensKind.Journal, false);

        Assert.True(features.IsOn(LensKind.History));
        Assert.True(features.IsOn(LensKind.AllApps));
        Assert.False(features.IsOn(LensKind.Journal));
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void ARepeatedSwitchSavesOnceAndEverythingComesBackAtOnce()
    {
        var features = Features();
        var changes = 0;
        features.Changed += (_, _) => changes++;

        features.Set(AppSection.Defender, false);
        features.Set(AppSection.Defender, false);
        features.Set(LensKind.Tweaks, false);

        Assert.Equal((2, 2, 2), (_saves, changes, features.OffCount));

        features.TurnAllOn();
        features.TurnAllOn();

        Assert.Equal((3, 0), (_saves, features.OffCount));
    }

    [Fact]
    public void ANameThisVersionDoesNotKnowIsIgnoredNotFatal()
    {
        var settings = JsonSerializer.Deserialize<UiSettings>("""{ "Features": { "OffAreas": ["Gone", "Logs"], "OffPages": ["AlsoGone"] } }""")!;
        var features = new Features(() => settings.Features, () => { });

        Assert.False(features.IsOn(AppSection.Logs));
        Assert.True(features.IsOn(AppSection.Firewall));
        Assert.True(features.IsOn(LensKind.Tweaks));
    }

    [Fact]
    public void TheShellLeavesOutAnAreaThatIsOffAndBringsItBack()
    {
        var features = Features();
        var shell = Shell(features);
        var rebuilt = 0;
        shell.PagesChanged += (_, _) => rebuilt++;
        shell.Show(LensKind.FirewallRules);

        features.Set(AppSection.Firewall, false);

        Assert.Equal(1, rebuilt);
        Assert.DoesNotContain(shell.Lenses, l => l.Section == AppSection.Firewall);
        Assert.DoesNotContain(shell.VisibleMainSections, s => s.Kind == AppSection.Firewall);

        // The open page went with its area, so the app is back on Home.
        Assert.Equal(LensKind.Home, shell.SelectedLens?.Kind);

        // Nothing can open a page that is off.
        shell.Show(LensKind.FirewallConnections);
        Assert.Equal(LensKind.Home, shell.SelectedLens?.Kind);

        features.Set(AppSection.Firewall, true);

        Assert.Contains(shell.VisibleMainSections, s => s.Kind == AppSection.Firewall);
        shell.Show(LensKind.FirewallConnections);
        Assert.Equal(LensKind.FirewallConnections, shell.SelectedLens?.Kind);
    }

    [Fact]
    public void AnAreaWithEveryPageOffLeavesTheColumnAndThePerAppAreaTakesItsLevers()
    {
        var features = Features();
        var shell = Shell(features);

        features.Set(LensKind.StorageSpace, false);
        features.Set(LensKind.StorageCleanup, false);
        features.Set(AppSection.Permissions, false);

        Assert.DoesNotContain(shell.VisibleMainSections, s => s.Kind is AppSection.Storage or AppSection.Permissions);
        Assert.DoesNotContain(shell.Lenses, l => l.Kind is LensKind.Lever or LensKind.AllApps or LensKind.Dashboard);
        Assert.Equal(shell.MainSections.Count - 2, shell.VisibleMainSections.Count);
        Assert.Equal(shell.FooterSections, shell.VisibleFooterSections);
    }

    [Fact]
    public void AShortcutToAPageThatIsOffIsHiddenNotForgotten()
    {
        var features = Features();
        var shell = Shell(features);
        List<string> keys = ["page:FirewallConnections", "lever:permission.microphone"];
        var shortcuts = new Shortcuts(shell, () => keys, () => { });

        features.Set(AppSection.Firewall, false);

        Assert.Equal(["lever:permission.microphone"], shortcuts.Pinned.Select(p => p.Key));
        Assert.DoesNotContain(shortcuts.All(), g => g.Key == "Firewall");
        Assert.Equal(2, keys.Count);

        features.Set(AppSection.Firewall, true);

        Assert.Equal(2, shortcuts.Pinned.Count);
    }

    [Fact]
    public void EveryPageIsListedOnceForSettingsToName()
    {
        var listed = ShellViewModel.FixedPages.Select(p => p.Kind).ToList();

        Assert.Equal(listed.Distinct(), listed);
        Assert.Equal(Enum.GetValues<LensKind>().Where(k => k != LensKind.Lever).Order(), listed.Order());
    }

    private Features Features() => new(() => _saved, () => _saves++);

    private ShellViewModel Shell(Features features)
    {
        // One app with a microphone setting, so the microphone lever has a page.
        var registry = new InMemoryRegistry();
        registry.SetValue(RegistryHive.CurrentUser, ConsentStorePath.ForDesktop("microphone", @"C:\Apps.exe"), "Value", RegistryValue.String(ConsentStoreLever.Allow));
        var shell = new ShellViewModel(registry, new ApplyService(registry, _journal, new NoSnapshots()), isElevated: false, features: features);
        shell.Rescan();
        return shell;
    }

    private sealed class NoSnapshots : WinLevers.Core.Apply.ISnapshotStore
    {
        public string Save(WinLevers.Core.Apply.Snapshot snapshot) => "memory://snapshot";
    }
}
