using WinLevers.Core.Devices;
using WinLevers.Core.Settings;
using Xunit;

namespace WinLevers.Core.Tests.Devices;

/// <summary>Grouping Bluetooth nodes into paired devices, and planning a rename.</summary>
public class BluetoothDevicesTests
{
    private static readonly DateTimeOffset Paired = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Yesterday = new(2026, 11, 2, 18, 0, 0, TimeSpan.Zero);

    private static readonly Guid Headphones = Guid.NewGuid();
    private static readonly Guid Mouse = Guid.NewGuid();

    private static readonly DeviceRecord[] Records =
    [
        // Classic headphones: the device node and its A2DP and hands-free services.
        Node(@"BTHENUM\DEV_001A7DDA7113\7&1A&0&BLUETOOTHDEVICE_001A7DDA7113", "Studio Buds", "Bluetooth", null, Headphones, Paired)
            with { BatteryPercent = 60, BluetoothLastConnectedUtc = Yesterday },
        Node(@"BTHENUM\{0000110b-0000-1000-8000-00805f9b34fb}_LOCALMFG&0002\7&2&0&001A7DDA7113_C00000000", "Studio Buds Stereo", null, "BthA2dp", Headphones, Paired),
        Node(@"BTHENUM\{0000111e-0000-1000-8000-00805f9b34fb}_LOCALMFG&0002\7&3&0&001A7DDA7113_C00000000", "Studio Buds Hands-Free", null, "BthHFEnum", Headphones, Paired),

        // A Low Energy mouse, paired before and last seen a month ago.
        Node(@"BTHLE\DEV_C0FFEE123456\7&4&0&C0FFEE123456", "MX Anywhere", "Bluetooth", null, Mouse, Paired.AddDays(-30))
            with { BatteryPercent = 10, BluetoothLastConnectedUtc = Paired.AddDays(10) },
        Node(@"BTHLEDEVICE\{00001812-0000-1000-8000-00805f9b34fb}_DEV_VID&02046D_PID&B025\8&5&0&0001", "Bluetooth LE HID", "HIDClass", "HidBth", Mouse, Paired.AddDays(-30)),

        // The PC's own radio: services with no device node behind them.
        Node(@"BTHENUM\{00001105-0000-1000-8000-00805f9b34fb}_LOCALMFG&0000\7&6&0&000000000000_00000000", "Object push", null, null, null, Paired),
    ];

    [Fact]
    public void NodesAreGroupedIntoPairedDevicesAndTheRadioIsLeftOut()
    {
        var devices = BluetoothDevices.Group(Records);

        Assert.Equal(["Studio Buds", "MX Anywhere"], devices.Select(d => d.Name));
        Assert.Equal(3, devices[0].Parts.Count);
        Assert.False(devices[0].IsLowEnergy);
        Assert.True(devices[1].IsLowEnergy);
    }

    [Fact]
    public void ADeviceTakesItsBatteryAndDatesFromItsNodes()
    {
        var buds = BluetoothDevices.Group(Records)[0];

        Assert.Equal(60, buds.BatteryPercent);
        Assert.Equal(Paired, buds.PairedUtc);
        Assert.Equal(Yesterday, buds.LastConnectedUtc);
        Assert.Equal("00:1A:7D:DA:71:13", buds.DisplayAddress);
    }

    [Fact]
    public void AudioServicesMakeAnAudioDevice()
    {
        var devices = BluetoothDevices.Group(Records);

        Assert.Equal(DeviceRole.Audio, devices[0].Roles);
        Assert.Equal(DeviceRole.None, devices[1].Roles);
    }

    [Theory]
    [InlineData(@"BTHENUM\DEV_001a7dda7113\7&1", "001A7DDA7113")]
    [InlineData(@"BTHENUM\{0000110b-0000-1000-8000-00805f9b34fb}_LOCALMFG&0002\7&2&0&001A7DDA7113_C00000000", "001A7DDA7113")]
    [InlineData(@"BTHLE\DEV_C0FFEE123456\7&4&0&C0FFEE123456", "C0FFEE123456")]
    [InlineData(@"USB\VID_046D&PID_C52B\5&1", null)]
    public void TheAddressIsFoundInDeviceAndServiceIds(string instanceId, string? address)
    {
        Assert.Equal(address, BluetoothDevices.AddressOf(instanceId));
    }

    [Fact]
    public void ARenameIsOneGuardedMachineWrite()
    {
        var buds = BluetoothDevices.Group(Records)[0];

        var op = Assert.Single(BluetoothDevices.PlanRename(buds, "  Gym buds ").Ops);

        Assert.Equal(SettingAddress.BluetoothName("001A7DDA7113"), op.Address);
        Assert.Equal("Studio Buds", op.OldValue?.AsString());
        Assert.Equal("Gym buds", op.NewValue?.AsString());
        Assert.True(op.RequireUnchanged);
    }

    [Fact]
    public void RenamingToTheSameNameDoesNothing()
    {
        Assert.Empty(BluetoothDevices.PlanRename(BluetoothDevices.Group(Records)[0], "Studio Buds").Ops);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public void AnEmptyOrOverlongNameIsRefused(string? name)
    {
        var buds = BluetoothDevices.Group(Records)[0];

        Assert.Throws<ArgumentException>(() => BluetoothDevices.PlanRename(buds, name ?? new string('x', 248)));
    }

    private static DeviceRecord Node(string id, string name, string? @class, string? service, Guid? container, DateTimeOffset first) =>
        new(id, name, @class, null, service, null, null, container, true, first, first, null);
}
