using WinLevers.Core.Devices;
using Xunit;

namespace WinLevers.Core.Tests.Devices;

/// <summary>Grouping device nodes into gadgets, and the two BadUSB signals.</summary>
public class UsbHistoryTests
{
    private static readonly DateTimeOffset LastVisit = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Before = LastVisit.AddDays(-30);
    private static readonly DateTimeOffset After = LastVisit.AddDays(3);

    private static readonly Guid Keyboard = Guid.NewGuid();
    private static readonly Guid Ducky = Guid.NewGuid();
    private static readonly Guid Stick = Guid.NewGuid();
    private static readonly Guid Mouse = Guid.NewGuid();

    private static readonly DeviceRecord[] Records =
    [
        // A real keyboard, from before the last visit.
        Node(@"USB\VID_046D&PID_C31C\5&1", "USB Composite Device", "USB", "usbccgp", Keyboard, Before, reported: "Logitech USB Keyboard"),
        Node(@"HID\VID_046D&PID_C31C&MI_00\7&1", "HID Keyboard Device", "Keyboard", "kbdhid", Keyboard, Before),

        // A "flash drive" that also types, first plugged in after the last visit.
        Node(@"USB\VID_1234&PID_5678\ABC", "USB Composite Device", "USB", "usbccgp", Ducky, After),
        Node(@"USBSTOR\Disk&Ven_Generic&Prod_Flash\ABC", "Generic Flash Disk USB Device", "DiskDrive", "disk", Ducky, After),
        Node(@"HID\VID_1234&PID_5678&MI_01\8&2", "HID Keyboard Device", "Keyboard", "kbdhid", Ducky, After),

        // A plain flash drive, not connected now.
        Node(@"USBSTOR\Disk&Ven_SanDisk&Prod_Ultra\XYZ", "SanDisk Ultra USB Device", "DiskDrive", "disk", Stick, Before, present: false),
        Node(@"USB\VID_0781&PID_5581\XYZ", "USB Mass Storage Device", "USB", "USBSTOR", Stick, Before, present: false),

        // A mouse.
        Node(@"HID\VID_046D&PID_C077\7&3", "HID-compliant mouse", "Mouse", "mouhid", Mouse, Before),
        Node(@"USB\VID_046D&PID_C077\5&3", "USB Input Device", "HIDClass", "HidUsb", Mouse, Before),

        // Plumbing and a built-in disk, which are not gadgets.
        Node(@"USB\ROOT_HUB30\4&1", "USB Root Hub (USB 3.0)", "USB", "USBHUB3", null, Before),
        Node(@"SCSI\Disk&Ven_NVMe&Prod_Samsung\4&2", "Samsung SSD", "DiskDrive", "disk", null, Before),
    ];

    [Fact]
    public void NodesAreGroupedIntoTheGadgetsAPersonPluggedIn()
    {
        var devices = UsbHistory.Group(Records);

        Assert.Equal(4, devices.Count);
        Assert.Equal("Logitech USB Keyboard", devices.Single(d => d.Key == Keyboard.ToString("D")).Name);
        Assert.Equal("SanDisk Ultra USB Device", devices.Single(d => d.Key == Stick.ToString("D")).Name);
        Assert.DoesNotContain(devices, d => d.Name.Contains("Root Hub", StringComparison.Ordinal));
        Assert.DoesNotContain(devices, d => d.Name.Contains("Samsung", StringComparison.Ordinal));
    }

    [Fact]
    public void ADeviceThatTypesAndStoresIsFlagged()
    {
        var devices = UsbHistory.Group(Records);

        var ducky = Assert.Single(devices, d => d.IsKeyboardInDisguise);
        Assert.Equal(Ducky.ToString("D"), ducky.Key);
        Assert.Equal(DeviceRole.Keyboard | DeviceRole.Storage, ducky.Roles);
        Assert.Equal("1234:5678", ducky.UsbId);
    }

    [Fact]
    public void OnlyKeyboardsFirstPluggedInSinceTheLastVisitAreNew()
    {
        var fresh = UsbHistory.NewKeyboards(UsbHistory.Group(Records), LastVisit);

        Assert.Equal(Ducky.ToString("D"), Assert.Single(fresh).Key);
    }

    [Fact]
    public void TheMostRecentlyConnectedComeFirstAndPresenceIsPerGadget()
    {
        var devices = UsbHistory.Group(Records);

        Assert.Equal(Ducky.ToString("D"), devices[0].Key);
        Assert.False(devices.Single(d => d.Key == Stick.ToString("D")).IsPresent);
    }

    [Fact]
    public void TheStandardDriversMakerIsNotTakenForTheDevicesMaker()
    {
        var devices = UsbHistory.Group(Records);

        Assert.Null(devices.Single(d => d.Key == Keyboard.ToString("D")).Manufacturer);
    }

    private static DeviceRecord Node(
        string id, string name, string cls, string service, Guid? container, DateTimeOffset first,
        bool present = true, string? reported = null) =>
        new(id, name, cls, "Microsoft", service, "Microsoft", "10.0", container, present, first, first, null)
        {
            ReportedName = reported,
        };
}
