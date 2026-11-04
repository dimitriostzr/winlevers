using WinLevers.Core.Devices;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Devices;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The All devices page: grouping, filters and Device Manager's words.</summary>
public class AllDevicesTests
{
    private static DeviceRecord Device(string id, string name, string cls, string maker, bool present = true, int? problem = null) =>
        new(id, name, cls, maker, null, maker, "1.0", null, present, null, null, null) { ProblemCode = problem };

    private static readonly DeviceRecord[] Devices =
    [
        Device(@"PCI\VEN_8086&DEV_1234\3", "Ethernet adapter", "Net", "Intel"),
        Device(@"PCI\VEN_8086&DEV_9999\3", "Wi-Fi adapter", "Net", "Intel", problem: 28),
        Device(@"HID\VID_046D&PID_C52B\1", "USB keyboard", "Keyboard", "Logitech"),
        Device(@"USBSTOR\DISK\1", "USB stick", "DiskDrive", "SanDisk", present: false),
    ];

    [Fact]
    public async Task ItSaysWhileItReadsSoThePageCanShowPlaceholderRows()
    {
        var page = new AllDevicesViewModel(new Fixed());
        var seen = new List<bool>();
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AllDevicesViewModel.IsLoading))
            {
                seen.Add(page.IsLoading);
            }
        };

        await page.RefreshAsync();

        Assert.Equal([true, false], seen);
        Assert.NotEmpty(page.Groups);
    }

    [Fact]
    public async Task DevicesAreGroupedByKindInDeviceManagersWords()
    {
        var page = new AllDevicesViewModel(new Fixed());
        await page.RefreshAsync();

        Assert.Equal(["Keyboards · 1", "Network adapters · 2"], page.Groups.Select(g => g.Header));
        Assert.Contains("3 devices connected · 1 with a problem · 1 remembered but not connected", page.Summary);
    }

    [Fact]
    public async Task ProblemsAreSaidInWordsAndCanBeShownAlone()
    {
        var page = new AllDevicesViewModel(new Fixed());
        await page.RefreshAsync();

        page.ProblemsOnly = true;
        var wifi = Assert.Single(page.Groups.SelectMany(g => g));
        Assert.Equal("No driver installed", wifi.Status);
        Assert.Contains("driver", wifi.SearchQuery);
    }

    [Fact]
    public async Task DisconnectedDevicesAndOtherGroupingsAreOneSwitchAway()
    {
        var page = new AllDevicesViewModel(new Fixed());
        await page.RefreshAsync();

        page.ShowDisconnected = true;
        page.GroupIndex = 1;

        Assert.Equal(["Intel", "Logitech", "SanDisk"], page.Groups.Select(g => g.Key));
        Assert.Equal("Not connected", page.Groups.Single(g => g.Key == "SanDisk")[0].Status);
    }

    [Fact]
    public async Task TheSelectedDeviceOffersWhatFitsItAndAnActionGoesThroughOnePrompt()
    {
        var admin = new Recording();
        var page = new AllDevicesViewModel(new Fixed(), admin);
        await page.RefreshAsync();

        page.Selected = page.Groups.SelectMany(g => g).Single(r => r.Name == "USB keyboard");
        // A keyboard restarts, but is never switched off or removed while connected.
        Assert.True(page.CanRestart);
        Assert.False(page.CanDisable || page.CanRemove || page.CanEnable);
        Assert.False(page.IsSelectedDisabled);

        Assert.True(await page.RunAsync(DeviceAction.Restart, [page.Selected]));

        var job = Assert.Single(admin.Jobs);
        Assert.Equal((UpdateJobKind.Device, @"HID\VID_046D&PID_C52B\1", "restart"), (job.Kind, job.Id, job.Payload));
        Assert.Equal("USB keyboard: Done.", page.ActionStatus);
        Assert.False(page.ActionFailed);

        // Read again afterwards, and the same device stays selected.
        Assert.Equal("USB keyboard", page.Selected?.Name);
    }

    [Fact]
    public async Task LeftoversAreClearedTogetherAndAFailureIsSaid()
    {
        var admin = new Recording { Fail = true };
        var page = new AllDevicesViewModel(new Fixed(), admin);
        await page.RefreshAsync();

        Assert.Equal(["USB stick"], page.Leftovers.Select(r => r.Name));
        Assert.Equal("Clear 1 left-over device…", page.LeftoversText);
        Assert.True(page.CanClearLeftovers);

        await page.RunAsync(DeviceAction.Remove, page.Leftovers);

        Assert.Equal("remove", Assert.Single(admin.Jobs).Payload);
        Assert.True(page.ActionFailed);
        Assert.Equal("USB stick: Access is denied.", page.ActionStatus);
    }

    [Fact]
    public async Task WithoutTheHelperThePageOnlyReads()
    {
        var page = new AllDevicesViewModel(new Fixed());
        await page.RefreshAsync();
        page.Selected = page.Groups.SelectMany(g => g).First();

        Assert.False(page.CanAct || page.CanRestart || page.CanRemove || page.CanClearLeftovers);
        Assert.False(await page.RunAsync(DeviceAction.Scan, []));
    }

    private sealed class Recording : IUpdateInstaller
    {
        public List<UpdateJob> Jobs { get; } = [];

        public bool Fail { get; init; }

        public Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop)
        {
            Jobs.AddRange(jobs);
            return Task.FromResult<IReadOnlyList<UpdateOutcome>>([.. jobs.Select(j => Fail
                ? new UpdateOutcome(j.Id, UpdateStatus.Failed, "Access is denied.")
                : new UpdateOutcome(j.Id, UpdateStatus.Updated, "Done."))]);
        }
    }

    private sealed class Fixed : IDeviceInventory
    {
        public IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses) => [];

        public IReadOnlyList<DeviceRecord> ListAll() => Devices;
    }
}
