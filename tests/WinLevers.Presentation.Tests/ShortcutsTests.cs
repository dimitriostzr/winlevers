using WinLevers.Core.Network;
using WinLevers.Core.Permissions;
using WinLevers.Core.Registry;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Home;
using WinLevers.Presentation.Network;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>Home's shortcuts, the Tasks area, the sampler's rate, and the green tick for servers that are fine.</summary>
public sealed class ShortcutsTests : IDisposable
{
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();
    private readonly List<string> _keys = [];
    private int _saves;

    public void Dispose() => _journal.Dispose();

    [Fact]
    public void APinnedPageIsSavedOpenedAndRemoved()
    {
        var shell = Shell();
        var shortcuts = new Shortcuts(shell, () => _keys, () => _saves++);

        shortcuts.Add("page:FirewallConnections");

        var pinned = Assert.Single(shortcuts.Pinned);
        Assert.Equal(("Connections", "Firewall"), (pinned.Title, pinned.Area));
        Assert.Equal(["page:FirewallConnections"], _keys);
        Assert.Equal(1, _saves);

        shortcuts.Open(pinned.Key);
        Assert.Equal(LensKind.FirewallConnections, shell.SelectedLens?.Kind);
        Assert.Equal(AppSection.Firewall, shell.SelectedSection.Kind);

        shortcuts.Remove(pinned.Key);
        Assert.True(shortcuts.IsEmpty);
        Assert.Empty(_keys);
    }

    [Fact]
    public void ALeverCanBePinnedOnceAndTheMenuShowsItTicked()
    {
        var shortcuts = new Shortcuts(Shell(), () => _keys, () => _saves++);

        shortcuts.Add("lever:permission.microphone");
        shortcuts.Add("lever:permission.microphone");

        var menu = shortcuts.All().SelectMany(g => g).ToList();

        Assert.Single(shortcuts.Pinned);
        Assert.True(Assert.Single(menu, i => i.Item.Key == "lever:permission.microphone").Pinned);
        Assert.False(menu.Single(i => i.Item.Key == "page:FirewallConnections").Pinned);
        Assert.DoesNotContain(menu, i => i.Item.Key == "page:Home");
        Assert.Contains(shortcuts.All(), g => g.Key == "Scheduled tasks");
    }

    [Fact]
    public void AKeyWhosePageIsGoneIsSkippedAndAnUnknownOneIsNotAdded()
    {
        _keys.Add("page:SomethingRemoved");
        var shortcuts = new Shortcuts(Shell(), () => _keys, () => _saves++);

        shortcuts.Add("page:NotAPage");

        Assert.True(shortcuts.IsEmpty);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public void SavedShortcutsShowOnceTheShellHasItsPages()
    {
        // As at startup: Home and its shortcuts exist before the first scan builds the pages.
        _keys.AddRange(["page:FirewallConnections", "lever:permission.microphone"]);
        var shell = Shell(scan: false);
        var shortcuts = new Shortcuts(shell, () => _keys, () => _saves++);
        var changes = 0;
        shortcuts.Pinned.CollectionChanged += (_, _) => changes++;

        shell.Rescan();

        Assert.Equal(["page:FirewallConnections", "lever:permission.microphone"], shortcuts.Pinned.Select(p => p.Key));
        Assert.False(shortcuts.IsEmpty);
        Assert.Equal(0, _saves);

        // A rescan that builds the same pages leaves the list alone.
        changes = 0;
        shell.Rescan();
        Assert.Equal(0, changes);
        Assert.Equal(2, shortcuts.Pinned.Count);
    }

    [Fact]
    public void ScheduledTasksHaveAnAreaOfTheirOwn()
    {
        var shell = Shell();

        shell.ShowSection(shell.MainSections.Single(s => s.Kind == AppSection.Tasks));

        Assert.Equal([LensKind.StartupTasks], shell.VisibleLenses.Select(l => l.Kind));
        Assert.False(shell.SelectedSection.HasPages);

        shell.ShowSection(shell.MainSections.Single(s => s.Kind == AppSection.Startup));
        Assert.Equal([LensKind.StartupSignIn, LensKind.StartupServices, LensKind.StartupShell], shell.VisibleLenses.Select(l => l.Kind));
    }

    [Fact]
    public void TheSamplersRateIsChosenFromTheOffer()
    {
        var page = new ConnectionsViewModel(new NoReader(), new NoNames()) { IntervalSeconds = 10 };

        Assert.Equal(3, page.RateIndex);

        page.RateIndex = 0;
        Assert.Equal(1, page.IntervalSeconds);

        page.RateIndex = 99;
        Assert.Equal(30, page.IntervalSeconds);
    }

    [Fact]
    public void AServerThatIsNotRunningIsFineAndGetsTheGreenTick()
    {
        var card = new ServiceCard(Exposure.Notable[0], []);

        Assert.True(card.IsOk);
        Assert.Equal(StateTone.Positive, card.Tone);
        Assert.Equal("", card.Glyph);
        Assert.Equal("Not running", card.StateText);
    }

    private ShellViewModel Shell(bool scan = true)
    {
        // One app with a microphone setting, so the microphone lever has a page.
        var registry = new InMemoryRegistry();
        registry.SetValue(RegistryHive.CurrentUser, ConsentStorePath.ForDesktop("microphone", @"C:\Apps\a.exe"), "Value", RegistryValue.String(ConsentStoreLever.Allow));
        var shell = new ShellViewModel(registry, new ApplyService(registry, _journal, new NoSnapshots()), isElevated: false);
        if (scan)
        {
            shell.Rescan();
        }

        return shell;
    }

    private sealed class NoSnapshots : WinLevers.Core.Apply.ISnapshotStore
    {
        public string Save(WinLevers.Core.Apply.Snapshot snapshot) => "memory://snapshot";
    }

    private sealed class NoReader : INetworkReader
    {
        public NetworkSnapshot Read() => new([], new Dictionary<int, NetProcess>(), DateTimeOffset.UtcNow);
    }

    private sealed class NoNames : IHostNames
    {
        public Task<string?> NameOfAsync(System.Net.IPAddress address) => Task.FromResult<string?>(null);
    }
}
