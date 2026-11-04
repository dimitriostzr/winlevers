namespace WinLevers.Core.Devices;

/// <summary>One device node Windows has installed, present now or not.</summary>
/// <param name="InstanceId">Windows' id for it, such as <c>USB\VID_046D&amp;PID_C52B\5&amp;1A2B3C4D&amp;0&amp;2</c>.</param>
/// <param name="Name">Its friendly name, or else its description.</param>
/// <param name="Class">Its setup class, such as Keyboard, Mouse, DiskDrive or HIDClass.</param>
/// <param name="Manufacturer">The manufacturer its driver names.</param>
/// <param name="Service">The driver service that runs it.</param>
/// <param name="DriverProvider">Who published its driver.</param>
/// <param name="DriverVersion">Its driver's version.</param>
/// <param name="ContainerId">The physical device it is part of; the interfaces of one gadget share it.</param>
/// <param name="IsPresent">Whether it is connected now.</param>
/// <param name="FirstInstalledUtc">When Windows first installed it: the first time it was plugged in.</param>
/// <param name="LastArrivalUtc">When it was last connected.</param>
/// <param name="LastRemovalUtc">When it was last disconnected.</param>
public sealed record DeviceRecord(
    string InstanceId,
    string Name,
    string? Class,
    string? Manufacturer,
    string? Service,
    string? DriverProvider,
    string? DriverVersion,
    Guid? ContainerId,
    bool IsPresent,
    DateTimeOffset? FirstInstalledUtc,
    DateTimeOffset? LastArrivalUtc,
    DateTimeOffset? LastRemovalUtc)
{
    /// <summary>The product name the device reports about itself, which can differ from the driver's name for it.</summary>
    public string? ReportedName { get; init; }

    /// <summary>The battery level a Bluetooth device last reported, 0 to 100, or null when it reports none.</summary>
    public int? BatteryPercent { get; init; }

    /// <summary>When a Bluetooth device was last connected, as Windows' Bluetooth stack records it.</summary>
    public DateTimeOffset? BluetoothLastConnectedUtc { get; init; }

    /// <summary>Windows' problem code for it (Device Manager's yellow mark), or null when it is fine.</summary>
    public int? ProblemCode { get; init; }

    /// <summary>The date its driver gives.</summary>
    public DateTimeOffset? DriverDateUtc { get; init; }

    /// <summary>The setup file its driver came from, such as oem12.inf.</summary>
    public string? DriverInf { get; init; }

    /// <summary>Where it sits, as the bus describes it: "PCI bus 0, device 2, function 0".</summary>
    public string? Location { get; init; }

    /// <summary>The ids the hardware reports, most specific first; the first is what to search for a driver.</summary>
    public IReadOnlyList<string> HardwareIds { get; init; } = [];

    /// <summary>The bus it was found on: the part of the instance id before the first backslash.</summary>
    public string Bus => InstanceId.Split('\\')[0].ToUpperInvariant();

    /// <summary>The USB vendor id in the instance id, such as 046D, or null.</summary>
    public string? VendorId => Part("VID_");

    /// <summary>The USB product id in the instance id, or null.</summary>
    public string? ProductId => Part("PID_");

    private string? Part(string prefix)
    {
        var at = InstanceId.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        return at < 0 || at + prefix.Length + 4 > InstanceId.Length ? null : InstanceId.Substring(at + prefix.Length, 4).ToUpperInvariant();
    }
}

/// <summary>Every device node Windows has installed, including ones not connected now.</summary>
public interface IDeviceInventory
{
    /// <summary>The devices on the given buses, such as USB, USBSTOR and HID. Never throws.</summary>
    IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses);

    /// <summary>Every device node, on every bus, connected or not. Never throws.</summary>
    IReadOnlyList<DeviceRecord> ListAll() => [];
}

/// <summary>Device Manager's words for setup classes and problem codes.</summary>
public static class DeviceWords
{
    private static readonly Dictionary<string, string> Classes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AudioEndpoint"] = "Audio inputs and outputs",
        ["AudioProcessingObject"] = "Audio effects",
        ["Extension"] = "Driver extensions",
        ["SmartCard"] = "Smart cards",
        ["Infrared"] = "Infrared devices",
        ["MTD"] = "Memory technology devices",
        ["Modem"] = "Modems",
        ["NetService"] = "Network services",
        ["NetClient"] = "Network clients",
        ["NetTrans"] = "Network protocols",
        ["UCM"] = "USB connector managers",
        ["Battery"] = "Batteries",
        ["Biometric"] = "Biometric devices",
        ["Bluetooth"] = "Bluetooth",
        ["Camera"] = "Cameras",
        ["CDROM"] = "DVD and CD drives",
        ["Computer"] = "Computer",
        ["DiskDrive"] = "Disk drives",
        ["Display"] = "Display adapters",
        ["Firmware"] = "Firmware",
        ["HDC"] = "Storage controllers",
        ["HIDClass"] = "Human interface devices",
        ["Image"] = "Imaging devices",
        ["Keyboard"] = "Keyboards",
        ["MEDIA"] = "Sound, video and game controllers",
        ["Monitor"] = "Monitors",
        ["Mouse"] = "Mice and other pointing devices",
        ["Net"] = "Network adapters",
        ["Ports"] = "Ports (COM and LPT)",
        ["Printer"] = "Printers",
        ["PrintQueue"] = "Print queues",
        ["Processor"] = "Processors",
        ["SCSIAdapter"] = "Storage controllers",
        ["SecurityDevices"] = "Security devices",
        ["Sensor"] = "Sensors",
        ["SmartCardReader"] = "Smart card readers",
        ["SoftwareComponent"] = "Software components",
        ["SoftwareDevice"] = "Software devices",
        ["System"] = "System devices",
        ["USB"] = "Universal Serial Bus controllers",
        ["USBDevice"] = "Universal Serial Bus devices",
        ["Volume"] = "Storage volumes",
        ["VolumeSnapshot"] = "Storage volume shadow copies",
        ["WPD"] = "Portable devices",
    };

    /// <summary>"Network adapters" for "Net"; the class itself when it is not a well-known one; "Other devices" for none.</summary>
    public static string ClassName(string? setupClass) =>
        setupClass is null or "" ? "Other devices" : Classes.TryGetValue(setupClass, out var name) ? name : setupClass;

    /// <summary>What a problem code means, in Device Manager's words, shortened.</summary>
    public static string Problem(int code) => code switch
    {
        1 => "Not configured correctly",
        3 => "Driver may be corrupted, or Windows is low on memory",
        10 => "Cannot start",
        12 => "Not enough free resources",
        14 => "Needs a restart to work",
        18 => "Drivers need reinstalling",
        19 => "Its registry settings are damaged",
        21 => "Being removed",
        22 => "Disabled",
        24 => "Not present, not working, or missing drivers",
        28 => "No driver installed",
        29 => "Disabled by the firmware",
        31 => "Not working properly",
        32 => "Its driver service is disabled",
        37 => "Its driver failed to start",
        39 => "Driver is corrupted or missing",
        43 => "Stopped after reporting problems",
        45 => "Not connected",
        48 => "Driver blocked for known problems",
        52 => "Driver signature cannot be verified",
        _ => $"Problem code {code}",
    };
}
