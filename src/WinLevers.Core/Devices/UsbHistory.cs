namespace WinLevers.Core.Devices;

/// <summary>What a device can do, as far as Windows has set it up.</summary>
[Flags]
public enum DeviceRole
{
    /// <summary>Nothing recognised.</summary>
    None = 0,

    /// <summary>Types: a keyboard, or anything that presents itself as one.</summary>
    Keyboard = 1,

    /// <summary>Points: a mouse, touchpad or pen.</summary>
    Pointer = 2,

    /// <summary>Stores files: a drive or card reader.</summary>
    Storage = 4,

    /// <summary>Connects to a network.</summary>
    Network = 8,

    /// <summary>Plays or records sound.</summary>
    Audio = 16,

    /// <summary>A camera.</summary>
    Camera = 32,

    /// <summary>A phone, printer, controller or anything else.</summary>
    Other = 64,
}

/// <summary>One physical gadget, with every interface Windows installed for it.</summary>
/// <param name="Key">The container id, or the instance id when Windows grouped it with nothing.</param>
/// <param name="Name">What to call it.</param>
/// <param name="Interfaces">Its device nodes.</param>
public sealed record UsbDevice(string Key, string Name, IReadOnlyList<DeviceRecord> Interfaces)
{
    /// <summary>Everything it can do.</summary>
    public DeviceRole Roles => Interfaces.Aggregate(DeviceRole.None, (roles, node) => roles | UsbHistory.RoleOf(node));

    /// <summary>Whether any part of it is connected now.</summary>
    public bool IsPresent => Interfaces.Any(i => i.IsPresent);

    /// <summary>When it was first plugged in.</summary>
    public DateTimeOffset? FirstConnectedUtc => Interfaces.Min(i => i.FirstInstalledUtc);

    /// <summary>When it was last plugged in.</summary>
    public DateTimeOffset? LastConnectedUtc => Interfaces.Max(i => i.LastArrivalUtc);

    /// <summary>When it was last unplugged.</summary>
    public DateTimeOffset? LastRemovedUtc => Interfaces.Max(i => i.LastRemovalUtc);

    /// <summary>The maker its own driver names, or null when it runs on Windows' standard drivers.</summary>
    /// <remarks>
    /// A keyboard on the standard driver lists "Microsoft" or "(Standard
    /// keyboards)" as its manufacturer, which says who wrote the driver, not
    /// who made the device. That would be worse than saying nothing.
    /// </remarks>
    public string? Manufacturer => Interfaces
        .Select(i => i.Manufacturer)
        .FirstOrDefault(m => m is not null
                             && !m.StartsWith('(')
                             && !m.Contains("Standard", StringComparison.OrdinalIgnoreCase)
                             && !m.Equals("Microsoft", StringComparison.OrdinalIgnoreCase));

    /// <summary>The USB vendor and product ids, such as 046D:C52B.</summary>
    public string? UsbId => Interfaces.FirstOrDefault(i => i.VendorId is not null && i.ProductId is not null) is { } node
        ? $"{node.VendorId}:{node.ProductId}"
        : null;

    /// <summary>It types, and it is also a drive or a network card.</summary>
    /// <remarks>
    /// A real keyboard has no reason to be a drive as well. A gadget that
    /// is both is what attack tools such as a rubber-ducky clone look like:
    /// a flash drive that also types commands.
    /// </remarks>
    public bool IsKeyboardInDisguise =>
        Roles.HasFlag(DeviceRole.Keyboard) && (Roles.HasFlag(DeviceRole.Storage) || Roles.HasFlag(DeviceRole.Network));
}

/// <summary>Every USB gadget this PC has seen, and which ones deserve a second look.</summary>
/// <remarks>
/// Read-only. Windows records when each device node was first installed,
/// last connected and last removed; this groups the nodes into the gadgets
/// a person plugged in and flags the two things that matter for BadUSB: a
/// new device that types, and a device that types and stores at once.
/// </remarks>
public static class UsbHistory
{
    /// <summary>The buses a USB gadget's nodes appear on.</summary>
    public static IReadOnlyList<string> Buses { get; } = ["USB", "USBSTOR", "HID", "SCSI"];

    // Hubs, host controllers and composite parents are plumbing, not gadgets.
    private static readonly string[] Plumbing = ["USB Root Hub", "Generic USB Hub", "USB Composite Device", "Host Controller", "Generic SuperSpeed USB Hub"];

    /// <summary>The gadgets, most recently connected first.</summary>
    public static IReadOnlyList<UsbDevice> Group(IEnumerable<DeviceRecord> records)
    {
        var nodes = records
            .Where(r => r.Bus != "SCSI" || r.InstanceId.Contains("USB", StringComparison.OrdinalIgnoreCase) || r.Class == "DiskDrive")
            .ToList();

        // The null container and the all-zero one mean "not grouped".
        static string KeyOf(DeviceRecord r) => r.ContainerId is { } id && id != Guid.Empty && id != RootContainer
            ? id.ToString("D")
            : r.InstanceId;

        static bool IsPlumbing(DeviceRecord r) => Plumbing.Any(p => r.Name.Contains(p, StringComparison.OrdinalIgnoreCase));

        var devices = new List<UsbDevice>();

        foreach (var group in nodes.GroupBy(KeyOf, StringComparer.OrdinalIgnoreCase))
        {
            var all = group.ToList();

            // Plugged in through USB, or a lone input device; a SCSI-only
            // group is a disk built into the machine.
            if (!all.Any(n => n.Bus is "USB" or "USBSTOR") && !all.All(n => n.Bus == "HID"))
            {
                continue;
            }

            var parts = all.Where(n => !IsPlumbing(n)).OrderBy(n => n.InstanceId, StringComparer.OrdinalIgnoreCase).ToList();

            if (parts.Count > 0)
            {
                // Named from every node: the composite parent, which is
                // plumbing, often carries the product name the gadget reports.
                devices.Add(new UsbDevice(group.Key, NameOf(all), parts));
            }
        }

        return [.. devices.OrderByDescending(d => d.LastConnectedUtc ?? d.FirstConnectedUtc ?? DateTimeOffset.MinValue)];
    }

    /// <summary>The gadgets that type and first appeared after the given time.</summary>
    public static IReadOnlyList<UsbDevice> NewKeyboards(IEnumerable<UsbDevice> devices, DateTimeOffset since) =>
        [.. devices.Where(d => d.Roles.HasFlag(DeviceRole.Keyboard) && d.FirstConnectedUtc > since)];

    /// <summary>What one node lets its gadget do.</summary>
    public static DeviceRole RoleOf(DeviceRecord node) => node.Class?.ToUpperInvariant() switch
    {
        "KEYBOARD" => DeviceRole.Keyboard,
        "MOUSE" => DeviceRole.Pointer,
        "DISKDRIVE" or "WPD" or "SCSIADAPTER" => DeviceRole.Storage,
        "NET" => DeviceRole.Network,
        "MEDIA" or "AUDIOENDPOINT" => DeviceRole.Audio,
        "CAMERA" or "IMAGE" => DeviceRole.Camera,
        "USB" or "USBDEVICE" or "HIDCLASS" or null => node.Service?.ToUpperInvariant() switch
        {
            "USBSTOR" or "UASPSTOR" => DeviceRole.Storage,
            "KBDHID" => DeviceRole.Keyboard,
            "MOUHID" => DeviceRole.Pointer,
            _ => DeviceRole.None,
        },
        _ => DeviceRole.Other,
    };

    // Windows gives devices built into the machine this container.
    private static readonly Guid RootContainer = new("00000000-0000-0000-ffff-ffffffffffff");

    // The most telling name among the nodes: a drive's model, else the
    // product name the device reports, else the node with the most specific
    // name, else whatever there is.
    private static string NameOf(IReadOnlyList<DeviceRecord> nodes)
    {
        string[] generic = ["USB Input Device", "HID-compliant", "USB Mass Storage Device", "HID Keyboard Device", "USB Attached SCSI", "USB Composite Device"];

        bool Specific(string? name) => name is { Length: > 0 } && !generic.Any(g => name.StartsWith(g, StringComparison.OrdinalIgnoreCase));

        return nodes.FirstOrDefault(n => n.Class == "DiskDrive")?.Name
               ?? nodes.Where(n => n.Bus == "USB" && n.Class is "USB" or "USBDevice").Select(n => n.ReportedName).FirstOrDefault(Specific)
               ?? nodes.Select(n => n.ReportedName).FirstOrDefault(Specific)
               ?? nodes.Select(n => n.Name).FirstOrDefault(Specific)
               ?? nodes[0].Name;
    }
}
