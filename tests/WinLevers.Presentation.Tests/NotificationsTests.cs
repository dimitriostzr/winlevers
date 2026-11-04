using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Devices;
using WinLevers.Core.Firewall;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Updates;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Devices;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Home;
using WinLevers.Presentation.Notifications;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.Updates;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>Which events notify, the batch event they hang on, and the Home page's summaries.</summary>
public sealed class NotificationsTests : IDisposable
{
    private readonly Sink _sink = new();
    private readonly NotificationSettings _settings = new() { OnlyInBackground = false };
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();
    private bool _inFront;

    public void Dispose() => _journal.Dispose();

    [Fact]
    public void ATopicThatIsOffIsNotShown()
    {
        _settings.ChangesApplied = false;

        Assert.False(Notifier().Notify(NotifyTopic.ChangesApplied, "Changes applied", "3 settings written."));
        Assert.Empty(_sink.Shown);
    }

    [Fact]
    public void WhileTheWindowIsInFrontNothingIsShownIfAskedSo()
    {
        _settings.OnlyInBackground = true;
        _inFront = true;

        Assert.False(Notifier().Notify(NotifyTopic.UpdateRun, "Updates finished", "2 updated."));

        _inFront = false;
        Assert.True(Notifier().Notify(NotifyTopic.UpdateRun, "Updates finished", "2 updated."));
        Assert.Single(_sink.Shown);
    }

    [Fact]
    public void TheDefaultsAreQuietForEveryUpdateAndEveryBatchButSpeakForFailuresAndRunEnds()
    {
        var defaults = new NotificationSettings();

        Assert.False(defaults.IsOn(NotifyTopic.UpdateEach));
        Assert.False(defaults.IsOn(NotifyTopic.ChangesApplied));
        Assert.True(defaults.IsOn(NotifyTopic.UpdateRun));
        Assert.True(defaults.IsOn(NotifyTopic.UpdateFailed));
        Assert.True(defaults.IsOn(NotifyTopic.ChangesFailed));
        Assert.True(defaults.IsOn(NotifyTopic.FirewallOff));
        Assert.True(defaults.OnlyInBackground);
    }

    [Fact]
    public void EveryBatchIsAnnouncedWithItsResult()
    {
        var registry = new InMemoryRegistry();
        var service = new ApplyService(registry, _journal, new NoSnapshots());
        BatchResult? finished = null;
        service.BatchFinished += (_, result) => finished = result;

        var op = new WriteOp("test.lever", new AppKey("app:a"), "A", LeverScope.User, "A", SettingAddress.Registry(RegistryHive.CurrentUser, @"Software\Test", "v"), null, RegistryValue.DWord(1));
        service.Apply(new BatchPlan([op], [], new BatchPreview(1, 1, 0, 0, 0, 0)));

        Assert.Equal(1, finished?.OkCount);
    }

    [Fact]
    public async Task AFirewallOffIsNotifiedOnceNotAtEveryRead()
    {
        var firewall = new InMemoryFirewall { State = new FirewallState(FirewallProfiles.Domain | FirewallProfiles.Private, FirewallProfiles.Public) };
        var page = new FirewallViewModel(firewall, new InMemoryBlockedPrograms(), Notifier());

        await page.RefreshAsync();
        await page.RefreshAsync();

        var shown = Assert.Single(_sink.Shown);
        Assert.Equal("Windows Firewall is off", shown.Title);
        Assert.Contains("Public", shown.Body);

        firewall.State = new FirewallState(FirewallProfiles.All, FirewallProfiles.Public);
        await page.RefreshAsync();
        firewall.State = new FirewallState(FirewallProfiles.Domain, FirewallProfiles.Public);
        await page.RefreshAsync();

        Assert.Equal(2, _sink.Shown.Count);
    }

    [Fact]
    public async Task HomeSummarisesUpdatesTheFirewallChangesAndBatteries()
    {
        var log = new InMemoryUpdateLog();
        log.Append(new UpdateLogEntry(DateTimeOffset.UtcNow.AddHours(-1), "VLC media player", "VideoLAN.VLC", UpdateKind.App, "winget", "3.0.23", "3.0.24", UpdateStatus.Updated, "Updated."));
        log.Append(new UpdateLogEntry(DateTimeOffset.UtcNow, "Notepad++", "Notepad++.Notepad++", UpdateKind.App, "winget", "8.8.8", "8.9.8.1", UpdateStatus.Failed, "The app is running."));

        var updates = new UpdatesViewModel(new NoUpdates(), new NoUpdates(), new LocalUpdateInstaller(() => null!), new InMemoryUpdateHolds(), log);
        var firewall = new FirewallViewModel(new InMemoryFirewall(), new InMemoryBlockedPrograms());
        var history = new HistoryViewModel(new ApplyService(new InMemoryRegistry(), _journal, new NoSnapshots()));
        var bluetooth = new BluetoothViewModel(new LowMouse(), new NoPairing());
        var home = new HomeViewModel(updates, log, firewall, history, bluetooth);

        await home.RefreshAsync();

        Assert.Equal("Not checked since WinLevers opened.", home.UpdatesText);
        Assert.StartsWith("Last: Notepad++, failed (8.8.8 → 8.9.8.1)", home.LastUpdateText);
        Assert.Equal("Last 7 days: 1 updated, 1 failed.", home.WeekText);
        Assert.StartsWith("Windows Firewall is on for every kind of network", home.FirewallText);
        Assert.Equal($"0 of {FirewallPackages.BuiltIn.Count} firewall packages applied.", home.PackagesText);
        Assert.Equal("Low on battery: MX Anywhere 10%.", home.DevicesText);
        Assert.True(home.DevicesWarning);
        Assert.True(home.NoChanges);
        Assert.Equal("Nothing is running.", home.ActivityText);
        Assert.True(home.CanCheck);

        await home.CheckForUpdatesAsync();
        Assert.Equal("Everything listed is up to date", home.UpdatesText);
    }

    [Fact]
    public async Task HomeLeavesOutAndDoesNotReadTheAreasThatAreOff()
    {
        var log = new InMemoryUpdateLog();
        log.Append(new UpdateLogEntry(DateTimeOffset.UtcNow, "Notepad++", "Notepad++.Notepad++", UpdateKind.App, "winget", "8.8.8", "8.9.8.1", UpdateStatus.Failed, "The app is running."));

        var updates = new UpdatesViewModel(new NoUpdates(), new NoUpdates(), new LocalUpdateInstaller(() => null!), new InMemoryUpdateHolds(), log);
        var firewall = new FirewallViewModel(new InMemoryFirewall { State = new FirewallState(FirewallProfiles.Domain | FirewallProfiles.Private, FirewallProfiles.Public) }, new InMemoryBlockedPrograms());
        var history = new HistoryViewModel(new ApplyService(new InMemoryRegistry(), _journal, new NoSnapshots()));
        var bluetooth = new BluetoothViewModel(new LowMouse(), new NoPairing());
        var features = new Features();
        features.Set(AppSection.Firewall, false);
        features.Set(AppSection.Updates, false);
        features.Set(LensKind.Bluetooth, false);
        features.Set(AppSection.SystemInfo, false);
        var home = new HomeViewModel(updates, log, firewall, history, bluetooth, features: features);

        await home.RefreshAsync();

        // The firewall is off for Public, but its area is off, so it was
        // never read and nothing about it is shown.
        Assert.False(firewall.IsPartlyOff);
        Assert.Equal([LensKind.History], home.Tiles.Select(t => t.Target));
        Assert.True(home.AllClear);
        Assert.True(home.NoActivity);
        Assert.Equal("Nothing needs a look.", home.Summary);
        Assert.Empty(bluetooth.Rows);
        Assert.False(home.DevicesWarning);
        Assert.False(home.ShowUpdates);
        Assert.False(home.ShowUpdateLog);
        Assert.False(home.ShowSystem);
    }

    private AppNotifier Notifier() => new(_sink, () => _settings, () => _inFront);

    private sealed class Sink : INotificationSink
    {
        public List<(string Title, string Body)> Shown { get; } = [];

        public void Show(string title, string body) => Shown.Add((title, body));
    }

    private sealed class NoSnapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "memory://snapshot";
    }

    private sealed class NoUpdates : IAppUpdateFinder, IWindowsUpdateFinder
    {
        public Task<UpdateScan> FindAsync(CancellationToken cancellationToken = default) => Task.FromResult(new UpdateScan([]));
    }

    private sealed class LowMouse : IDeviceInventory
    {
        public IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses) =>
        [
            new(@"BTHLE\DEV_C0FFEE123456\7&4&0&C0FFEE123456", "MX Anywhere", "Bluetooth", null, null, null, null, Guid.NewGuid(), true, null, null, null)
            {
                BatteryPercent = 10,
            },
        ];
    }

    private sealed class NoPairing : IBluetoothPairing
    {
        public Task<string?> ForgetAsync(BluetoothDevice device) => Task.FromResult<string?>(null);
    }
}
