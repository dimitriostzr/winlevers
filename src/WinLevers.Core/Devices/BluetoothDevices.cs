using System.Text.RegularExpressions;
using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Devices;

/// <summary>One paired Bluetooth device, with every node Windows installed for it.</summary>
/// <param name="Key">The container id, or the device node's id.</param>
/// <param name="Name">What Windows calls it.</param>
/// <param name="Address">Its address as twelve hex digits.</param>
/// <param name="IsLowEnergy">Whether it is a Bluetooth Low Energy device rather than a classic one.</param>
/// <param name="Parts">Its device nodes: the device itself and each service it offers.</param>
public sealed record BluetoothDevice(string Key, string Name, string Address, bool IsLowEnergy, IReadOnlyList<DeviceRecord> Parts)
{
    /// <summary>The address as people write it, such as 00:1A:7D:DA:71:13.</summary>
    public string DisplayAddress => string.Join(':', Enumerable.Range(0, 6).Select(i => Address.Substring(i * 2, 2)));

    /// <summary>What it does: audio, keyboard, pointer and so on.</summary>
    public DeviceRole Roles => Parts.Aggregate(DeviceRole.None, (roles, node) => roles | BluetoothDevices.RoleOf(node));

    /// <summary>The battery level it last reported, or null when it reports none.</summary>
    public int? BatteryPercent => Parts.Max(p => p.BatteryPercent);

    /// <summary>When it was paired with this PC.</summary>
    public DateTimeOffset? PairedUtc => Parts.Min(p => p.FirstInstalledUtc);

    /// <summary>When it was last connected.</summary>
    public DateTimeOffset? LastConnectedUtc => Parts.Max(p => p.BluetoothLastConnectedUtc ?? p.LastArrivalUtc);
}

/// <summary>Turns Bluetooth device nodes into the devices a person paired, and plans a rename.</summary>
public static partial class BluetoothDevices
{
    /// <summary>The lever id a rename is journaled under.</summary>
    public const string RenameLeverId = "bluetooth.name";

    /// <summary>The buses a Bluetooth device's nodes appear on.</summary>
    public static IReadOnlyList<string> Buses { get; } = ["BTHENUM", "BTHLE", "BTHLEDEVICE"];

    // Bluetooth service ids that mean sound: A2DP, headset, hands-free and AVRCP.
    private static readonly string[] AudioServices = ["0000110b", "0000110a", "00001108", "0000111e", "0000110e", "0000110c"];

    /// <summary>The paired devices, most recently connected first.</summary>
    public static IReadOnlyList<BluetoothDevice> Group(IEnumerable<DeviceRecord> records)
    {
        var devices = new List<BluetoothDevice>();

        foreach (var group in records
                     .Where(r => Buses.Contains(r.Bus))
                     .GroupBy(r => r.ContainerId is { } id && id != Guid.Empty ? id.ToString("D") : AddressOf(r.InstanceId) ?? r.InstanceId,
                              StringComparer.OrdinalIgnoreCase))
        {
            var parts = group.OrderBy(r => r.InstanceId, StringComparer.OrdinalIgnoreCase).ToList();

            // The node for the device itself carries its address; groups
            // without one are the PC's own radio and its services.
            var device = parts.FirstOrDefault(p => DeviceNode().IsMatch(p.InstanceId));

            if (device is null || AddressOf(device.InstanceId) is not { } address)
            {
                continue;
            }

            devices.Add(new BluetoothDevice(group.Key, device.Name, address, device.Bus == "BTHLE", parts));
        }

        return [.. devices.OrderByDescending(d => d.LastConnectedUtc ?? d.PairedUtc ?? DateTimeOffset.MinValue)];
    }

    /// <summary>What one node lets its device do.</summary>
    public static DeviceRole RoleOf(DeviceRecord node)
    {
        var role = UsbHistory.RoleOf(node);

        if (role is DeviceRole.None or DeviceRole.Other
            && AudioServices.Any(s => node.InstanceId.Contains("{" + s, StringComparison.OrdinalIgnoreCase)))
        {
            return DeviceRole.Audio;
        }

        // A Bluetooth node with no class of its own is a service, not a gadget.
        return role == DeviceRole.Other && node.Class is "Bluetooth" ? DeviceRole.None : role;
    }

    /// <summary>The batch that renames a device: one write, guarded against a rename made meanwhile.</summary>
    /// <exception cref="ArgumentException">The name is empty or too long for Windows to keep.</exception>
    public static BatchPlan PlanRename(BluetoothDevice device, string newName)
    {
        var name = newName.Trim();

        if (name.Length is 0 or > 247)
        {
            throw new ArgumentException("A Bluetooth name has 1 to 247 characters.", nameof(newName));
        }

        if (name == device.Name)
        {
            return BatchPlan.Empty;
        }

        var op = new WriteOp(
            RenameLeverId,
            new AppKey($"bluetooth:{device.Address}"),
            device.Name,
            LeverScope.Machine,
            device.DisplayAddress,
            SettingAddress.BluetoothName(device.Address),
            RegistryValue.String(device.Name),
            RegistryValue.String(name))
        {
            RequireUnchanged = true,
        };

        return new BatchPlan([op], [], new BatchPreview(1, 1, 0, 0, 0, 0));
    }

    /// <summary>The twelve hex digits of the address in an instance id, or null.</summary>
    public static string? AddressOf(string instanceId)
    {
        var match = Address().Match(instanceId);
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    [GeneratedRegex(@"^BTH(ENUM|LE)\\DEV_[0-9A-F]{12}\\", RegexOptions.IgnoreCase)]
    private static partial Regex DeviceNode();

    // DEV_001A7DDA7113 in a device node, or &001A7DDA7113_ at the end of a service node.
    [GeneratedRegex(@"(?:DEV_|&)([0-9A-F]{12})(?:\\|_|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Address();
}
