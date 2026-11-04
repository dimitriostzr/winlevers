using WinLevers.Core.Network;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Network;
using WinLevers.Presentation.Tweaks;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Notifications and Networks pages.</summary>
public sealed class NotificationsAndNetworksTests : IDisposable
{
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();
    private readonly InMemoryRegistry _registry = new();

    public void Dispose() => _journal.Dispose();

    [Fact]
    public void TheNotificationsPageListsAppsAndPlansOnlyWhatWasSwitched()
    {
        _registry.SetValue(RegistryHive.CurrentUser, $@"{AppNotifications.Key}\Microsoft.WindowsStore_8wekyb3d8bbwe!App", "LastNotificationAddedTime", RegistryValue.QWord(1));
        _registry.SetValue(RegistryHive.CurrentUser, $@"{AppNotifications.Key}\Windows.SystemToast.StartupApp", "Enabled", RegistryValue.DWord(0));
        var page = new AppNotificationsViewModel(_registry, new MachineSettings(_registry), Shell());

        page.Refresh();

        Assert.Equal(["Microsoft Store", "Windows: Startup app"], page.Rows.Select(r => r.Name));
        Assert.StartsWith("2 apps · 1 off", page.Status);
        Assert.False(page.HasChanges);

        page.Search = "store";
        page.SetAll(false);

        Assert.True(page.HasChanges);
        var op = Assert.Single(page.Plan().Ops);
        Assert.Equal(RegistryValue.DWord(0), op.NewValue);
        Assert.Empty(page.AllOffNote);

        _registry.SetValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", RegistryValue.DWord(0));
        page.Refresh();
        Assert.NotEmpty(page.AllOffNote);
    }

    [Fact]
    public async Task TheNetworksPageListsTheConnectedFirstAndPlansAChoice()
    {
        var networks = new InMemoryNetworks();
        networks.Add(new KnownNetwork(Guid.NewGuid(), "Café", "Café", NetworkCategory.Private, false, null, DateTimeOffset.UtcNow.AddDays(-30)));
        networks.Add(new KnownNetwork(Guid.NewGuid(), "Home", "Home", NetworkCategory.Private, true, null, DateTimeOffset.UtcNow));
        networks.Add(new KnownNetwork(Guid.NewGuid(), "Office", "Office", NetworkCategory.Domain, false, null, null));
        var page = new KnownNetworksViewModel(networks);

        await page.RefreshAsync();

        Assert.Equal(["Home", "Café", "Office"], page.Rows.Select(r => r.Network.Name));
        Assert.False(page.Rows[2].CanChange);

        page.Rows[1].ChoiceIndex = 0;

        Assert.True(page.HasChanges);
        var op = Assert.Single(page.Plan().Ops);
        Assert.Equal(RegistryValue.DWord((int)NetworkCategory.Public), op.NewValue);
        Assert.Contains("1 change chosen", page.Status);
    }

    private ShellViewModel Shell()
    {
        var shell = new ShellViewModel(_registry, new ApplyService(_registry, _journal, new NoSnapshots()), isElevated: false);
        shell.Rescan();
        return shell;
    }

    private sealed class NoSnapshots : WinLevers.Core.Apply.ISnapshotStore
    {
        public string Save(WinLevers.Core.Apply.Snapshot snapshot) => "memory://snapshot";
    }
}
