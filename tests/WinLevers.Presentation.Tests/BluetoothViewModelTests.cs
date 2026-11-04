using WinLevers.Core.Apply;
using WinLevers.Core.Devices;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Devices;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Bluetooth page: the list, the search, a rename undone from History, and forgetting.</summary>
public class BluetoothViewModelTests : IDisposable
{
    private const string Buds = "001A7DDA7113";
    private const string Mouse = "C0FFEE123456";

    private static readonly DateTimeOffset Paired = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly Devices _devices = new();
    private readonly Pairing _pairing;
    private readonly InMemoryBluetoothNames _names = new();
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();

    public BluetoothViewModelTests()
    {
        _pairing = new Pairing(_devices);
        _devices.Add(Buds, "Studio Buds", Paired.AddDays(5));
        _devices.Add(Mouse, "MX Anywhere", Paired);
        _names.Add(Buds, "Studio Buds");
        _names.Add(Mouse, "MX Anywhere");
    }

    [Fact]
    public async Task EveryPairedDeviceIsListedMostRecentFirst()
    {
        var page = await Page();

        Assert.Equal(["Studio Buds", "MX Anywhere"], page.Rows.Select(r => r.Name));
        Assert.Equal("2 paired devices", page.Status);
        Assert.False(page.IsEmpty);
    }

    [Fact]
    public async Task SearchMatchesNamesAndAddressesWrittenEitherWay()
    {
        var page = await Page();

        page.Search = "mx";
        Assert.Equal(["MX Anywhere"], page.Rows.Select(r => r.Name));

        page.Search = "00:1A:7D";
        Assert.Equal(["Studio Buds"], page.Rows.Select(r => r.Name));

        page.Search = "c0ffee";
        Assert.Equal(["MX Anywhere"], page.Rows.Select(r => r.Name));
    }

    [Fact]
    public async Task APCWithNothingPairedSaysSo()
    {
        _devices.Records.Clear();

        var page = await Page();

        Assert.True(page.IsEmpty);
        Assert.Equal("0 paired devices", page.Status);
    }

    [Fact]
    public async Task ARenameIsWrittenAndUndoneFromHistory()
    {
        var page = await Page();
        page.Selected = page.Rows[0];
        var service = Service();

        var applied = service.Apply(page.PlanRename("Gym buds"));

        Assert.Equal(1, applied.OkCount);
        Assert.Equal("Gym buds", _names.GetName(Buds));

        var undone = service.Revert(applied.BatchId, service.PlanRevert(applied.BatchId));

        Assert.Equal(1, undone.OkCount);
        Assert.Equal("Studio Buds", _names.GetName(Buds));
    }

    [Fact]
    public async Task ARenameIsRefusedWhenTheNameChangedSinceThePageRead()
    {
        var page = await Page();
        page.Selected = page.Rows[0];
        var plan = page.PlanRename("Gym buds");

        _names.SetName(Buds, "Renamed in Settings");
        var result = Service().Apply(plan);

        Assert.Equal(1, result.FailCount);
        Assert.Equal("Renamed in Settings", _names.GetName(Buds));
    }

    [Fact]
    public async Task ForgettingReadsAgainAndSaysItCannotBeUndone()
    {
        var page = await Page();
        page.Selected = page.Rows.Single(r => r.Name == "MX Anywhere");

        await page.ForgetSelectedAsync();

        Assert.Equal(Mouse, Assert.Single(_pairing.Forgotten));
        Assert.Equal(["Studio Buds"], page.Rows.Select(r => r.Name));
        Assert.Null(page.Selected);
        Assert.Contains("pair it from its own pairing mode", page.Status);
    }

    [Fact]
    public async Task AFailedForgetIsReportedAndTheDeviceStays()
    {
        _pairing.Problem = "Windows would not forget it (Failed).";
        var page = await Page();
        page.Selected = page.Rows[0];

        await page.ForgetSelectedAsync();

        Assert.Equal("Windows would not forget it (Failed).", page.Status);
        Assert.Equal(2, page.Rows.Count);
    }

    [Fact]
    public async Task TheReportListsDevicesAndTheirServices()
    {
        var page = await Page();

        var tables = page.ReportTables();

        Assert.Equal(["Studio Buds", "MX Anywhere"], tables[0].Rows.Select(r => r[0]));
        Assert.Contains("codec", tables[0].Intro);
        Assert.Equal(2, tables[1].Rows.Count);
    }

    public void Dispose() => _journal.Dispose();

    private async Task<BluetoothViewModel> Page()
    {
        var page = new BluetoothViewModel(_devices, _pairing);
        await page.ShowAsync();
        return page;
    }

    private ApplyService Service() =>
        new(new MachineSettings(new InMemoryRegistry(), bluetooth: _names), _journal, new NoSnapshots(), elevated: null);

    private sealed class Devices : IDeviceInventory
    {
        public List<DeviceRecord> Records { get; } = [];

        public void Add(string address, string name, DateTimeOffset lastConnected) =>
            Records.Add(new DeviceRecord($@"BTHENUM\DEV_{address}\7&1&0&BLUETOOTHDEVICE_{address}", name, "Bluetooth", null, null, null, null, Guid.NewGuid(), true, Paired, Paired, null)
            {
                BluetoothLastConnectedUtc = lastConnected,
            });

        public IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses) => Records;
    }

    private sealed class Pairing(Devices devices) : IBluetoothPairing
    {
        public List<string> Forgotten { get; } = [];

        public string? Problem { get; set; }

        public Task<string?> ForgetAsync(BluetoothDevice device)
        {
            if (Problem is null)
            {
                Forgotten.Add(device.Address);
                devices.Records.RemoveAll(r => r.InstanceId.Contains(device.Address, StringComparison.Ordinal));
            }

            return Task.FromResult(Problem);
        }
    }

    private sealed class NoSnapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "memory://snapshot";
    }
}
