using WinLevers.Core.Devices;
using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Devices;

/// <summary>Which device actions are offered, and what the administrator helper will run.</summary>
public class DeviceActionsTests
{
    private static DeviceRecord Device(string id, string cls, bool present = true, int? problem = null) =>
        new(id, "Device", cls, "Maker", null, null, null, null, present, null, null, null) { ProblemCode = problem };

    [Fact]
    public void AWorkingDeviceCanBeRestartedDisabledAndRemovedButNotEnabled()
    {
        var camera = Device(@"USB\VID_046D&PID_085E\1234", "Camera");

        Assert.Null(DeviceActions.Refusal(camera, DeviceAction.Restart));
        Assert.Null(DeviceActions.Refusal(camera, DeviceAction.Disable));
        Assert.Null(DeviceActions.Refusal(camera, DeviceAction.Remove));
        Assert.Equal("It is not disabled.", DeviceActions.Refusal(camera, DeviceAction.Enable));
    }

    [Fact]
    public void ADisabledDeviceIsEnabledNotRestarted()
    {
        var disabled = Device(@"USB\VID_046D&PID_085E\1234", "Camera", problem: 22);

        Assert.Null(DeviceActions.Refusal(disabled, DeviceAction.Enable));
        Assert.NotNull(DeviceActions.Refusal(disabled, DeviceAction.Restart));
        Assert.NotNull(DeviceActions.Refusal(disabled, DeviceAction.Disable));
    }

    [Fact]
    public void WhatWindowsNeedsToStartIsNeverDisabledOrRemovedWhileConnected()
    {
        foreach (var cls in new[] { "System", "Computer", "Processor", "DiskDrive", "Volume", "SCSIAdapter", "HDC" })
        {
            var device = Device(@"PCI\VEN_8086&DEV_A0D3\3", cls);
            Assert.NotNull(DeviceActions.Refusal(device, DeviceAction.Disable));
            Assert.NotNull(DeviceActions.Refusal(device, DeviceAction.Remove));
            Assert.Null(DeviceActions.Refusal(device, DeviceAction.Restart));
        }
    }

    [Theory]
    [InlineData(@"HID\VID_046D&PID_C52B&MI_00\7&1", "Keyboard")]
    [InlineData(@"HID\VID_046D&PID_C52B&MI_01\7&2", "Mouse")]
    [InlineData(@"USB\VID_046D&PID_C52B&MI_00\6&1", "HIDClass")]
    [InlineData(@"USB\ROOT_HUB30\4&1", "USB")]
    [InlineData(@"PCI\VEN_8086&DEV_A0ED\3", "USB")]
    public void WhatYouTypeAndPointWithIsNeverDisabledOrRemovedWhileConnected(string id, string cls)
    {
        var device = Device(id, cls);

        Assert.NotNull(DeviceActions.Refusal(device, DeviceAction.Disable));
        Assert.NotNull(DeviceActions.Refusal(device, DeviceAction.Remove));
        Assert.Null(DeviceActions.Refusal(device, DeviceAction.Restart));
    }

    [Fact]
    public void ARememberedKeyboardCanStillBeCleared()
    {
        var gone = Device(@"HID\VID_046D&PID_C52B&MI_00\7&1", "Keyboard", present: false);

        Assert.Null(DeviceActions.Refusal(gone, DeviceAction.Remove));
    }

    [Fact]
    public void TheBluetoothRadioIsLeftOnButDevicesPairedThroughItAreNot()
    {
        var radio = Device(@"USB\VID_8087&PID_0026\5&1", "Bluetooth");
        var paired = Device(@"BTHENUM\{0000110B-0000-1000-8000-00805F9B34FB}_VID&0002004C\8&1", "Bluetooth");

        Assert.Contains("Settings", DeviceActions.Refusal(radio, DeviceAction.Disable), StringComparison.Ordinal);
        Assert.NotNull(DeviceActions.Refusal(radio, DeviceAction.Remove));
        Assert.Null(DeviceActions.Refusal(radio, DeviceAction.Restart));
        Assert.Null(DeviceActions.Refusal(paired, DeviceAction.Disable));
    }

    [Fact]
    public void LeftoversAreRememberedDevicesOnBusesWindowsSetsUpAgain()
    {
        Assert.True(DeviceActions.IsLeftover(Device(@"USBSTOR\DISK&VEN_SANDISK\1", "DiskDrive", present: false)));
        Assert.True(DeviceActions.IsLeftover(Device(@"BTHENUM\{0000110B}\1", "Bluetooth", present: false)));
        Assert.True(DeviceActions.IsLeftover(Device(@"DISPLAY\DELA0B1\5", "Monitor", present: false)));

        // Connected, or on a bus that is not set up again by itself.
        Assert.False(DeviceActions.IsLeftover(Device(@"USB\VID_046D&PID_C52B\1", "HIDClass")));
        Assert.False(DeviceActions.IsLeftover(Device(@"ROOT\LEGACY_BEEP\0000", "LegacyDriver", present: false)));
        Assert.False(DeviceActions.IsLeftover(Device(@"SWD\MMDEVAPI\{0.0.0}", "AudioEndpoint", present: false)));
    }

    [Fact]
    public void JobsAreKeyedByDeviceAndBecomePnputilArguments()
    {
        var device = Device(@"USB\VID_046D&PID_085E\1234", "Camera");
        var job = DeviceActions.Job(device, DeviceAction.Disable);

        Assert.Equal((UpdateJobKind.Device, device.InstanceId, "disable"), (job.Kind, job.Id, job.Payload));
        Assert.Null(UpdateRun.Refusal(job));
        Assert.Equal(["/disable-device", device.InstanceId], DeviceActions.Arguments(job));
        Assert.Equal(["/scan-devices"], DeviceActions.Arguments(DeviceActions.ScanJob()));
        Assert.Null(UpdateRun.Refusal(DeviceActions.ScanJob()));
    }

    [Theory]
    [InlineData("/delete-driver", "remove")]
    [InlineData("USB\\VID_1\"; calc", "remove")]
    [InlineData("NOBACKSLASH", "disable")]
    [InlineData(@"USB\VID_046D&PID_085E\1234", "format")]
    [InlineData(@"USB\VID_046D&PID_085E\1234", "scan")]
    [InlineData("-f\\x", "enable")]
    [InlineData("USB\\VID_046D&PID_085E\\1234\n", "disable")]
    [InlineData("USB\\VID_046D&PID_085E\\1234\\", "disable")]
    public void TheHelperRefusesWhatWinLeversWouldNotHaveAsked(string id, string verb)
    {
        var job = new UpdateJob(UpdateJobKind.Device, id, null, "Device") { Payload = verb };

        Assert.NotNull(UpdateRun.Refusal(job));
    }
}
