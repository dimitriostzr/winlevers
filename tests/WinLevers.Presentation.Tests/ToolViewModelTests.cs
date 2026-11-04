using WinLevers.Core.Tools;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Tools;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>Cleanup, DNS and hosts pages: what runs where, and what can be put back.</summary>
public class ToolViewModelTests
{
    private readonly Recording _admin = new();

    [Fact]
    public async Task YourOwnFoldersAreCleanedHereAndWindowsFoldersByTheHelper()
    {
        var cleaner = new FakeCleaner();
        var page = new CleanupViewModel(cleaner, _admin);
        await page.ShowAsync();

        page.Rows.Single(r => r.Category.Key == "user-temp").IsTicked = true;
        page.Rows.Single(r => r.Category.Key == "update-cache").IsTicked = true;
        await page.CleanAsync(page.Ticked);

        Assert.Equal(["user-temp"], cleaner.Cleaned);
        Assert.Equal(["update-cache"], _admin.Jobs.Select(j => j.Id));
        Assert.All(page.Rows, r => Assert.False(r.IsTicked));
    }

    [Fact]
    public async Task ABrowserThatIsOpenBlocksItsCache()
    {
        var page = new CleanupViewModel(new FakeCleaner { Open = "msedge" }, _admin);
        await page.ShowAsync();

        var edge = page.Rows.Single(r => r.Category.Key == "edge-cache");
        Assert.False(edge.CanTick);
        Assert.Equal("Close Edge first", edge.Blocked);
    }

    [Fact]
    public async Task ADnsSwitchCanBePutBack()
    {
        var page = new DnsViewModel(new FakeDns(), new MemoryPresets(), _admin);
        page.Refresh();
        page.Selected = page.Presets.Single(p => p.Preset.Name == "Quad9");

        await page.ApplyAsync();
        Assert.Equal("v4=9.9.9.9,149.112.112.112;v6=2620:fe::fe,2620:fe::9", _admin.Jobs.Single().Payload);
        Assert.True(page.CanUndo);
        Assert.Equal("Ethernet goes back to automatic DNS.", page.UndoDescription);

        await page.UndoAsync();
        Assert.Equal("dhcp", _admin.Jobs[^1].Payload);
        Assert.False(page.CanUndo);
    }

    [Fact]
    public void YourOwnDnsConfigurationsAreSavedExportedAndImported()
    {
        var store = new MemoryPresets();
        var page = new DnsViewModel(new FakeDns(), store, _admin);
        page.Refresh();

        page.NewName = "Home Pi-hole";
        page.NewServers = "192.168.1.2, 1.1.1.1";
        page.AddCustom();
        Assert.Contains(page.Presets, p => p.Preset is { Name: "Home Pi-hole", IsCustom: true });

        var json = page.Export();
        var other = new DnsViewModel(new FakeDns(), new MemoryPresets(), _admin);
        other.Refresh();
        Assert.Empty(other.NamesReplacedBy(json));
        Assert.Equal(1, other.Import(json));
        Assert.Contains(other.Presets, p => p.Preset.Name == "Home Pi-hole");

        // Importing it again would replace the one now saved, and says so first.
        Assert.Equal(["Home Pi-hole"], other.NamesReplacedBy(json));
        Assert.Empty(other.NamesReplacedBy("not json"));
    }

    [Fact]
    public async Task HostsChangesCollectUntilSavedAndAreBackedUpFirst()
    {
        var store = new FakeHosts("127.0.0.1 localhost\r\n0.0.0.0 ads.example.com\r\n");
        var page = new HostsViewModel(store, _admin);
        page.Load();

        page.Entries.Single(e => e.NamesText == "ads.example.com").Enabled = false;
        page.Toggle(page.Packages[0]);
        Assert.True(page.IsDirty);

        await page.SaveAsync();

        var written = _admin.Jobs.Single().Payload!;
        Assert.Contains("# 0.0.0.0\tads.example.com", written);
        Assert.Contains(HostsFile.BeginMarker + page.Packages[0].Package.Name, written);
        Assert.Equal("127.0.0.1 localhost\r\n0.0.0.0 ads.example.com\r\n", store.BackedUp);
    }

    private sealed class Recording : IUpdateInstaller
    {
        public List<UpdateJob> Jobs { get; } = [];

        public Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop)
        {
            Jobs.AddRange(jobs);
            return Task.FromResult<IReadOnlyList<UpdateOutcome>>([.. jobs.Select(j => new UpdateOutcome(j.Id, UpdateStatus.Updated, "Done."))]);
        }
    }

    private sealed class FakeCleaner : ICleaner
    {
        public List<string> Cleaned { get; } = [];

        public string? Open { get; init; }

        public Task<(long Bytes, int Files)?> MeasureAsync(CleanupCategory category, CancellationToken cancellationToken) =>
            Task.FromResult<(long, int)?>((1024, 1));

        public Task<CleanupResult> CleanAsync(CleanupCategory category, CancellationToken cancellationToken)
        {
            Cleaned.Add(category.Key);
            return Task.FromResult(new CleanupResult(1024, 1, 0));
        }

        public bool IsBlocked(CleanupCategory category) => Open is not null && category.MustBeClosed == Open;
    }

    private sealed class FakeDns : IDnsTools
    {
        public IReadOnlyList<DnsAdapter> Adapters() => [new DnsAdapter(4, "Ethernet", "Virtual adapter", ["10.0.0.1"], IsAutomatic: true)];

        public bool Flush() => true;

        public Task<long?> TimeAsync(string server, string name, CancellationToken cancellationToken) => Task.FromResult<long?>(10);
    }

    private sealed class MemoryPresets : IDnsPresetStore
    {
        private IReadOnlyList<DnsPreset> _saved = [];

        public IReadOnlyList<DnsPreset> Load() => _saved;

        public void Save(IReadOnlyList<DnsPreset> presets) => _saved = presets;
    }

    private sealed class FakeHosts(string text) : IHostsStore
    {
        public string? BackedUp { get; private set; }

        public string Path => @"C:\Windows\System32\drivers\etc\hosts";

        public (string Text, string? Problem) Read() => (text, null);

        public string? Backup(string current)
        {
            BackedUp = current;
            return "backup";
        }

        public IReadOnlyList<(string Path, DateTimeOffset When)> Backups() => [];
    }
}
