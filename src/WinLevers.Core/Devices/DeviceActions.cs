using System.Text.RegularExpressions;
using WinLevers.Core.Updates;

namespace WinLevers.Core.Devices;

/// <summary>What can be done to a device, each the same as Device Manager's own command.</summary>
public enum DeviceAction
{
    /// <summary>Turn a disabled device back on.</summary>
    Enable,

    /// <summary>Turn a device off; Windows keeps it, and its driver, until it is enabled.</summary>
    Disable,

    /// <summary>Stop and start the device again, as unplugging and plugging it back would.</summary>
    Restart,

    /// <summary>Uninstall the device; Windows sets it up again the next time it is found.</summary>
    Remove,

    /// <summary>Look for hardware that has been added or changed.</summary>
    Scan,
}

/// <summary>Which device actions make sense for which devices, and the administrator helper's jobs for them.</summary>
/// <remarks>
/// Every action but opening a device's properties needs administrator rights,
/// so they go through the same one-prompt helper as updates and the small
/// tools. The helper is handed an action and an instance id and runs
/// <c>pnputil</c>, Windows' own tool, with them; it checks both first, as it
/// checks everything it is handed.
/// </remarks>
public static partial class DeviceActions
{
    // Classes Windows needs to start and run. Disabling or removing one can
    // leave the PC unable to boot, so WinLevers does not offer it.
    private static readonly HashSet<string> Essential = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Computer", "Processor", "Volume", "VolumeSnapshot", "SCSIAdapter", "HDC", "DiskDrive", "Firmware", "SecurityDevices",
    };

    // How you type, point and click, and the USB controllers and hubs they
    // plug into. Windows keeps a disabled device disabled after a restart,
    // so switching off the only keyboard and mouse can leave no way to type
    // or click to switch them back on. Touch screens and game controllers
    // are HID devices too, and are left to Device Manager with the rest.
    private static readonly HashSet<string> Input = new(StringComparer.OrdinalIgnoreCase)
    {
        "Keyboard", "Mouse", "HIDClass", "USB",
    };

    // Buses whose devices Windows sets up again by itself when they come
    // back, so removing a disconnected one only clears what it remembered.
    private static readonly HashSet<string> Removable = new(StringComparer.OrdinalIgnoreCase)
    {
        "USB", "USBSTOR", "HID", "BTHENUM", "BTHLE", "BTHLEDEVICE", "SCSI", "STORAGE", "DISPLAY", "MONITOR", "USBPRINT",
    };

    /// <summary>The id of the scan job, which names no device.</summary>
    public const string ScanId = "scan";

    /// <summary>Why an action is not offered for this device, or null when it is.</summary>
    public static string? Refusal(DeviceRecord device, DeviceAction action)
    {
        var disabled = device.ProblemCode == 22;

        // Only while connected: a disk that is not there cannot be the one
        // Windows starts from, and a remembered USB stick is a disk drive.
        if (action is DeviceAction.Disable or DeviceAction.Remove && device.IsPresent && Essential.Contains(device.Class ?? string.Empty))
        {
            return "Windows needs this device to start and run, so WinLevers does not disable or remove it. Device Manager can, if you are sure.";
        }

        if (action is DeviceAction.Disable or DeviceAction.Remove && device.IsPresent && Input.Contains(device.Class ?? string.Empty))
        {
            return "Keyboards, mice, other input devices and the USB controllers they plug into are left alone: one switched off stays off after a restart, which can leave no way to type or click to switch it back on. Device Manager can, if you are sure.";
        }

        // The radio itself, not a device paired through it: a Bluetooth
        // keyboard or mouse goes with it.
        if (action is DeviceAction.Disable or DeviceAction.Remove && device.IsPresent
            && string.Equals(device.Class, "Bluetooth", StringComparison.OrdinalIgnoreCase)
            && !BluetoothDevices.Buses.Contains(device.Bus, StringComparer.OrdinalIgnoreCase))
        {
            return "This is the Bluetooth radio, and a Bluetooth keyboard or mouse stops with it, after a restart too. To turn Bluetooth off, use the switch in Settings → Bluetooth & devices.";
        }

        return action switch
        {
            DeviceAction.Enable when !device.IsPresent => "It is not connected.",
            DeviceAction.Enable when !disabled => "It is not disabled.",
            DeviceAction.Disable when !device.IsPresent => "It is not connected.",
            DeviceAction.Disable when disabled => "It is disabled already.",
            DeviceAction.Restart when !device.IsPresent => "It is not connected.",
            DeviceAction.Restart when disabled => "It is disabled: enable it instead.",
            _ => IsInstanceId(device.InstanceId) ? null : "Its id is not one WinLevers can hand to Windows.",
        };
    }

    /// <summary>Whether a device is one Windows only remembers and would set up again by itself, so clearing it loses nothing.</summary>
    public static bool IsLeftover(DeviceRecord device) =>
        !device.IsPresent && Removable.Contains(device.Bus) && Refusal(device, DeviceAction.Remove) is null;

    /// <summary>The helper's job for an action on one device.</summary>
    /// <remarks>Keyed by instance id, so several jobs in one run never share an id.</remarks>
    public static UpdateJob Job(DeviceRecord device, DeviceAction action) =>
        new(UpdateJobKind.Device, device.InstanceId, null, device.Name) { Payload = Verb(action) };

    /// <summary>The helper's job that scans for hardware changes.</summary>
    public static UpdateJob ScanJob() => new(UpdateJobKind.Device, ScanId, null, "Scan for hardware changes") { Payload = Verb(DeviceAction.Scan) };

    /// <summary>The <c>pnputil</c> verb for an action.</summary>
    public static string Verb(DeviceAction action) => action switch
    {
        DeviceAction.Enable => "enable",
        DeviceAction.Disable => "disable",
        DeviceAction.Restart => "restart",
        DeviceAction.Remove => "remove",
        _ => "scan",
    };

    /// <summary>The <c>pnputil</c> arguments for a job that passed <see cref="JobRefusal"/>.</summary>
    public static IReadOnlyList<string> Arguments(UpdateJob job) => job.Payload == "scan"
        ? ["/scan-devices"]
        : [$"/{job.Payload}-device", job.Id];

    /// <summary>Why the helper will not run a device job, or null when it will.</summary>
    public static string? JobRefusal(UpdateJob job) => job.Payload switch
    {
        "scan" when job.Id == ScanId => null,
        "scan" => "A scan names no device.",
        "enable" or "disable" or "restart" or "remove" when IsInstanceId(job.Id) => null,
        "enable" or "disable" or "restart" or "remove" => $"\"{job.Id}\" is not a device instance id.",
        _ => "Unknown device job.",
    };

    /// <summary>Whether text looks like a device instance id: bus, a backslash, then id characters, with nothing that could read as an option.</summary>
    public static bool IsInstanceId(string? id) => id is { Length: >= 3 and <= 400 } && InstanceId().IsMatch(id);

    // \z, not $: $ also matches before a final line break. Nor may it end
    // in a backslash, which would escape the quote after it in rundll32's
    // command line.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_&.\-{}#$+:@ ]*\\[A-Za-z0-9_&.\-{}#$+:@ \\]+(?<!\\)\z")]
    private static partial Regex InstanceId();
}
