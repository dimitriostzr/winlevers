using WinLevers.Core.Devices;
using WinLevers.Presentation.Devices;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The USB history page: the alert, the new marks and the filters.</summary>
public class UsbHistoryViewModelTests
{
    private static readonly DateTimeOffset Monday = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Friday = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    private readonly Checks _checks = new();
    private readonly Devices _devices = new();

    [Fact]
    public void TheFirstVisitMarksNothingNewAndRemembersWhenItLooked()
    {
        _devices.Records.Add(Keyboard("Old keyboard", Monday));

        var page = Page(Friday);

        Assert.False(page.HasAlert);
        Assert.DoesNotContain(page.Rows, r => r.IsNew);
        Assert.StartsWith("First visit", page.SinceText);
        Assert.Equal(Friday, _checks.Get(UsbHistoryViewModel.Area));
    }

    [Fact]
    public void AKeyboardFirstPluggedInSinceTheLastVisitRaisesTheAlert()
    {
        _checks.Set(UsbHistoryViewModel.Area, Monday.AddDays(1));
        _devices.Records.Add(Keyboard("Old keyboard", Monday));
        _devices.Records.Add(Keyboard("Mystery stick", Friday));

        var page = Page(Friday.AddHours(1));

        Assert.True(page.HasAlert);
        Assert.Contains("Mystery stick", page.Alert);
        Assert.DoesNotContain("Old keyboard", page.Alert);
        Assert.True(page.Rows.Single(r => r.Name == "Mystery stick").NeedsLook);
    }

    [Fact]
    public void TheFiltersNarrowToConnectedAndToInputDevices()
    {
        _devices.Records.Add(Keyboard("Keyboard", Monday));
        _devices.Records.Add(new DeviceRecord(@"USBSTOR\Disk\1", "Stick", "DiskDrive", null, "disk", null, null, Guid.NewGuid(), false, Monday, Monday, Monday));

        var page = Page(Friday);
        Assert.Equal(2, page.Rows.Count);

        page.OnlyConnected = true;
        Assert.Equal(["Keyboard"], page.Rows.Select(r => r.Name));

        page.OnlyConnected = false;
        page.OnlyInput = true;
        Assert.Equal(["Keyboard"], page.Rows.Select(r => r.Name));
    }

    private UsbHistoryViewModel Page(DateTimeOffset now)
    {
        var page = new UsbHistoryViewModel(_devices, _checks, new FixedClock(now));
        page.ShowAsync().GetAwaiter().GetResult();
        return page;
    }

    private static DeviceRecord Keyboard(string name, DateTimeOffset first) =>
        new($@"HID\VID_1111&PID_{name.Length:0000}\1", name, "Keyboard", null, "kbdhid", null, null, Guid.NewGuid(), true, first, first, null);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Devices : IDeviceInventory
    {
        public List<DeviceRecord> Records { get; } = [];

        public IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses) => Records;
    }

    private sealed class Checks : ILastCheckStore
    {
        private readonly Dictionary<string, DateTimeOffset> _times = [];

        public DateTimeOffset? Get(string area) => _times.TryGetValue(area, out var at) ? at : null;

        public void Set(string area, DateTimeOffset at) => _times[area] = at;
    }
}
