using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using WinRegistry = Microsoft.Win32.Registry;
using WinLevers.Core.SystemInfo;

namespace WinLevers.Windows.SystemInfo;

/// <summary>What Windows says about this PC: WMI, the registry, the network stack and two Win32 calls.</summary>
/// <remarks>
/// Every part is read on its own and a part that fails is reported, not
/// fatal: a PC without a battery, or a WMI class a driver left broken, still
/// shows everything else. Nothing here needs administrator rights.
/// </remarks>
public sealed partial class WindowsSystemInfo : ISystemInfoReader
{
    /// <inheritdoc/>
    public Task<SystemReport> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(Read, cancellationToken);

    private static SystemReport Read()
    {
        var sections = new List<InfoSection>();
        var problems = new List<string>();

        void Add(string title, Func<IEnumerable<InfoSection>> read)
        {
            try
            {
                sections.AddRange(read().Where(s => s.Items.Count > 0));
            }
            catch (Exception exception)
            {
                problems.Add($"{title}: {exception.Message.Trim()}");
            }
        }

        var cimv2 = new Lazy<object>(() => Connect(@"root\cimv2"));

        Add("Computer", () => [Computer(cimv2.Value)]);
        Add("Windows", () => [Windows(cimv2.Value)]);
        Add("Processor", () => Processors(cimv2.Value));
        Add("Memory", () => [Memory(cimv2.Value)]);
        Add("Graphics", () => Graphics(cimv2.Value));
        Add("Storage", () => [Volumes(), Disks()]);
        Add("Network", Network);
        Add("Battery", Battery);

        return new SystemReport(sections, problems);
    }

    private static InfoSection Computer(object wmi)
    {
        var items = new List<InfoItem>();
        var system = First(wmi, "Win32_ComputerSystem", "Domain, PartOfDomain, Workgroup, Manufacturer, Model, SystemType, HypervisorPresent");
        var bios = First(wmi, "Win32_BIOS", "Manufacturer, SMBIOSBIOSVersion, ReleaseDate, SerialNumber");
        var board = First(wmi, "Win32_BaseBoard", "Manufacturer, Product");

        items.Add(new("Name", Environment.MachineName));

        if (system is not null)
        {
            var domain = Text(system, "Domain");
            items.Add(Prop(system, "PartOfDomain") is true ? new("Domain", domain) : new("Workgroup", Text(system, "Workgroup") is { Length: > 0 } wg ? wg : domain));
            items.Add(new("Make", Text(system, "Manufacturer")));
            items.Add(new("Model", Text(system, "Model")));
            items.Add(new("System type", Text(system, "SystemType")));
            items.Add(new("Runs under a hypervisor", Prop(system, "HypervisorPresent") is true ? "Yes: a virtual machine, or Hyper-V or VBS is on" : "No"));
        }

        if (board is not null)
        {
            items.Add(new("Motherboard", $"{Text(board, "Manufacturer")} {Text(board, "Product")}".Trim()));
        }

        if (bios is not null)
        {
            var released = InfoFormat.WmiDate(Text(bios, "ReleaseDate"));
            items.Add(new("Firmware", $"{Text(bios, "Manufacturer")} {Text(bios, "SMBIOSBIOSVersion")}".Trim() + (released is { } d ? $", {d:yyyy-MM-dd}" : string.Empty)));
            items.Add(new("Serial number", Text(bios, "SerialNumber")));
        }

        items.Add(new("Boot mode", GetFirmwareType(out var firmware) ? firmware switch { 2 => "UEFI", 1 => "Legacy BIOS", _ => "Unknown" } : "Unknown"));

        var secureBoot = WinRegistry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", null) as int?;
        items.Add(new("Secure Boot", secureBoot switch { 1 => "On", 0 => "Off", _ => "Not supported or not reported" }));

        return new InfoSection("Computer", "", [.. items.Where(i => i.Value.Length > 0)]);
    }

    private static InfoSection Windows(object wmi)
    {
        const string Key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        string Reg(string name) => WinRegistry.GetValue(Key, name, null)?.ToString() ?? string.Empty;

        var build = Reg("CurrentBuild");
        var product = Reg("ProductName");

        // Windows 11 still calls itself "Windows 10" here; the build says which.
        if (int.TryParse(build, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 22000)
        {
            product = product.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
        }

        var items = new List<InfoItem>
        {
            new("Edition", product),
            new("Version", Reg("DisplayVersion")),
            new("Build", Reg("UBR") is { Length: > 0 } ubr ? $"{build}.{ubr}" : build),
            new("Architecture", RuntimeInformation.OSArchitecture.ToString()),
        };

        if (WinRegistry.GetValue(Key, "InstallDate", null) is int installed)
        {
            items.Add(new("Installed", DateTimeOffset.FromUnixTimeSeconds((uint)installed).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)));
        }

        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        items.Add(new("Started", (DateTimeOffset.Now - uptime).ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture)));
        items.Add(new("Up for", InfoFormat.Duration(uptime)));
        items.Add(new("Signed in as", $@"{Environment.UserDomainName}\{Environment.UserName}"));
        items.Add(new("Registered to", string.Join(", ", new[] { Reg("RegisteredOwner"), Reg("RegisteredOrganization") }.Where(s => s.Length > 0))));
        items.Add(new("Display language", LanguageName(GetUserDefaultUILanguage())));
        items.Add(new("Regional format", LocaleName()));
        items.Add(new("Time zone", TimeZoneInfo.Local.DisplayName));

        return new InfoSection("Windows", "", [.. items.Where(i => i.Value.Length > 0)]);
    }

    private static IEnumerable<InfoSection> Processors(object wmi)
    {
        var all = All(wmi, "Win32_Processor", "Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, VirtualizationFirmwareEnabled");

        foreach (var group in all.GroupBy(c => Text(c, "Name").Trim()))
        {
            var first = group.First();
            var count = group.Count();
            var cores = group.Sum(c => Number(c, "NumberOfCores"));
            var threads = group.Sum(c => Number(c, "NumberOfLogicalProcessors"));

            var items = new List<InfoItem>
            {
                new("Model", count > 1 ? $"{count} × {group.Key}" : group.Key),
                new("Made by", Text(first, "Manufacturer")),
                new("Cores", $"{Plural(cores, "core")}, {Plural(threads, "thread")}"),
                new("Top speed", Number(first, "MaxClockSpeed") is var mhz and > 0 ? string.Create(CultureInfo.CurrentCulture, $"{mhz / 1000.0:0.00} GHz") : string.Empty),
                new("Caches", string.Join(", ", new[] { ("L2", Number(first, "L2CacheSize")), ("L3", Number(first, "L3CacheSize")) }
                    .Where(c => c.Item2 > 0).Select(c => $"{c.Item1} {InfoFormat.Bytes(c.Item2 * 1024.0)}" + (count > 1 ? " each" : string.Empty)))),
                new("Virtualization in firmware", Prop(first, "VirtualizationFirmwareEnabled") switch { true => "On", false => "Off", _ => string.Empty }),
            };

            yield return new InfoSection("Processor", "\uE950", [.. items.Where(i => i.Value.Length > 0)]);
        }
    }

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    private static InfoSection Memory(object wmi)
    {
        var items = new List<InfoItem>();
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };

        if (GlobalMemoryStatusEx(ref status))
        {
            items.Add(new("Installed", InfoFormat.Bytes(status.TotalPhys)));
            items.Add(new("Available now", $"{InfoFormat.Bytes(status.AvailPhys)} ({100 - status.MemoryLoad}% free)"));
        }

        var unnamed = 0;

        foreach (var module in All(wmi, "Win32_PhysicalMemory", "SMBIOSMemoryType, ConfiguredClockSpeed, Speed, Capacity, Manufacturer, PartNumber, DeviceLocator"))
        {
            var kind = Number(module, "SMBIOSMemoryType") switch
            {
                20 => "DDR",
                21 => "DDR2",
                24 => "DDR3",
                26 => "DDR4",
                34 => "DDR5",
                35 => "LPDDR5",
                _ => string.Empty,
            };

            var speed = Number(module, "ConfiguredClockSpeed") is var clock and > 0 ? clock : Number(module, "Speed");
            var parts = new[]
            {
                InfoFormat.Bytes(Long(module, "Capacity")),
                kind,
                speed > 0 ? $"{speed} MT/s" : string.Empty,
                Text(module, "Manufacturer"),
                Text(module, "PartNumber").Trim(),
            };

            items.Add(new(Text(module, "DeviceLocator") is { Length: > 0 } slot ? slot : $"Module {++unnamed}", string.Join(" · ", parts.Where(p => p.Length > 0))));
        }

        return new InfoSection("Memory", "", items);
    }

    private static IEnumerable<InfoSection> Graphics(object wmi)
    {
        foreach (var card in All(wmi, "Win32_VideoController", "Name, DriverVersion, AdapterRAM, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate"))
        {
            var width = Number(card, "CurrentHorizontalResolution");
            var height = Number(card, "CurrentVerticalResolution");
            var refresh = Number(card, "CurrentRefreshRate");
            var memory = Long(card, "AdapterRAM");

            yield return new InfoSection("Graphics", "",
            [
                .. new InfoItem[]
                {
                    new("Card", Text(card, "Name")),
                    new("Driver", Text(card, "DriverVersion")),
                    new("Video memory", memory > 0 ? InfoFormat.Bytes(memory) + (memory >= uint.MaxValue - 1 ? " or more" : string.Empty) : string.Empty),
                    new("Display", width > 0 ? $"{width} × {height}" + (refresh > 1 ? $" at {refresh} Hz" : string.Empty) : string.Empty),
                }.Where(i => i.Value.Length > 0),
            ]);
        }
    }

    private static InfoSection Volumes()
    {
        var items = new List<InfoItem>();

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
        {
            var label = drive.VolumeLabel is { Length: > 0 } name ? $" ({name})" : string.Empty;
            var free = (double)drive.AvailableFreeSpace / Math.Max(1, drive.TotalSize);

            items.Add(new($"{drive.Name.TrimEnd('\\')}{label}",
                $"{InfoFormat.Bytes(drive.AvailableFreeSpace)} free of {InfoFormat.Bytes(drive.TotalSize)} ({free * 100:0}%) · {drive.DriveFormat} · {drive.DriveType}"));
        }

        return new InfoSection("Drives", "", items);
    }

    private static InfoSection Disks()
    {
        var items = new List<InfoItem>();
        var storage = Connect(@"root\Microsoft\Windows\Storage");

        foreach (var disk in All(storage, "MSFT_PhysicalDisk", "FriendlyName, MediaType, BusType, HealthStatus, Size"))
        {
            var media = Number(disk, "MediaType") switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => string.Empty };
            var bus = Number(disk, "BusType") switch
            {
                17 => "NVMe",
                11 => "SATA",
                7 => "USB",
                10 => "SAS",
                8 => "RAID",
                15 => "Virtual",
                12 => "SD",
                _ => string.Empty,
            };
            var health = Number(disk, "HealthStatus") switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => string.Empty };

            items.Add(new(Text(disk, "FriendlyName"), string.Join(" · ", new[] { InfoFormat.Bytes(Long(disk, "Size")), media, bus, health }.Where(p => p.Length > 0))));
        }

        return new InfoSection("Disks", "", items);
    }

    private static IEnumerable<InfoSection> Network()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(a => a.OperationalStatus == OperationalStatus.Up && a.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                     // Packet filters and miniports show up as adapters of
                     // their own, copies of the real one with no address.
                     .Where(a => a.GetIPProperties().UnicastAddresses.Count > 0)
                     .OrderBy(a => a.GetIPProperties().GatewayAddresses.Count == 0))
        {
            var ip = adapter.GetIPProperties();
            var items = new List<InfoItem>
            {
                new("Adapter", adapter.Description),
                new("Kind", adapter.NetworkInterfaceType switch
                {
                    NetworkInterfaceType.Wireless80211 => "Wi-Fi",
                    NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT => "Ethernet",
                    NetworkInterfaceType.Tunnel => "Tunnel",
                    NetworkInterfaceType.Ppp => "Dial-up or VPN",
                    var other => other.ToString(),
                }),
                new("Speed", InfoFormat.Speed(adapter.Speed)),
                new("MAC address", InfoFormat.Mac(adapter.GetPhysicalAddress().GetAddressBytes())),
            };

            foreach (var unicast in ip.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork))
            {
                items.Add(new("IPv4 address", $"{unicast.Address}/{unicast.PrefixLength}"));
            }

            foreach (var unicast in ip.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6))
            {
                items.Add(new(unicast.Address.IsIPv6LinkLocal ? "IPv6 link-local" : "IPv6 address", $"{unicast.Address}/{unicast.PrefixLength}"));
            }

            var gateways = string.Join(", ", ip.GatewayAddresses.Select(g => g.Address.ToString()));
            items.Add(new("Gateway", gateways));
            items.Add(new("DNS servers", string.Join(", ", ip.DnsAddresses.Select(d => d.ToString()))));

            try
            {
                items.Add(new("Address from DHCP", ip.GetIPv4Properties().IsDhcpEnabled
                    ? "Yes" + (ip.DhcpServerAddresses.Count > 0 ? $", server {string.Join(", ", ip.DhcpServerAddresses)}" : string.Empty)
                    : "No, set by hand"));
            }
            catch (NetworkInformationException)
            {
                // No IPv4 on this adapter.
            }

            if (ip.DnsSuffix is { Length: > 0 } suffix)
            {
                items.Add(new("DNS suffix", suffix));
            }

            yield return new InfoSection($"Network: {adapter.Name}", "", [.. items.Where(i => i.Value.Length > 0)]);
        }
    }

    private static IEnumerable<InfoSection> Battery()
    {
        if (!GetSystemPowerStatus(out var power) || (power.BatteryFlag & 128) != 0 || power.BatteryFlag == 255)
        {
            yield break;
        }

        yield return new InfoSection("Battery", "",
        [
            new("Charge", power.BatteryLifePercent <= 100 ? $"{power.BatteryLifePercent}%" : "Unknown"),
            new("Power", power.ACLineStatus switch { 1 => "Plugged in", 0 => "On battery", _ => "Unknown" }),
            new("Charging", (power.BatteryFlag & 8) != 0 ? "Yes" : "No"),
            new("Time left", power.BatteryLifeTime is > 0 and < int.MaxValue ? InfoFormat.Duration(TimeSpan.FromSeconds(power.BatteryLifeTime)) : "Not estimated while plugged in"),
        ]);
    }

    private static object Connect(string ns)
    {
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
        return (object)locator.ConnectServer(".", ns);
    }

    private static List<object> All(object services, string wmiClass, string properties)
    {
        dynamic set = ((dynamic)services).ExecQuery($"SELECT {properties} FROM {wmiClass}");
        var list = new List<object>();

        for (var i = 0; i < (int)set.Count; i++)
        {
            list.Add((object)set.ItemIndex(i));
        }

        return list;
    }

    private static object? First(object services, string wmiClass, string properties)
    {
        var all = All(services, wmiClass, properties);
        return all.Count > 0 ? all[0] : null;
    }

    private static object? Prop(object item, string name)
    {
        try
        {
            return (object?)((dynamic)item).Properties_.Item(name).Value;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static string Text(object item, string name) => Prop(item, name)?.ToString()?.Trim() ?? string.Empty;

    private static int Number(object item, string name) =>
        int.TryParse(Prop(item, name)?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static long Long(object item, string name) =>
        long.TryParse(Prop(item, name)?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFirmwareType(out int type);

    [LibraryImport("kernel32.dll")]
    private static partial ushort GetUserDefaultUILanguage();

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int LCIDToLocaleName(uint locale, [Out] char[] name, int size, uint flags);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetUserDefaultLocaleName([Out] char[] name, int size);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetLocaleInfoEx(string name, uint type, [Out] char[] data, int size);

    private const uint LocaleEnglishDisplayName = 0x72;

    // "Greek (Greece)", from Windows' own tables.
    private static string LanguageName(uint lcid)
    {
        var name = new char[85];
        var length = LCIDToLocaleName(lcid, name, name.Length, 0);
        return length > 1 ? DisplayName(new string(name, 0, length - 1)) : string.Empty;
    }

    private static string LocaleName()
    {
        var name = new char[85];
        var length = GetUserDefaultLocaleName(name, name.Length);
        return length > 1 ? DisplayName(new string(name, 0, length - 1)) : string.Empty;
    }

    private static string DisplayName(string tag)
    {
        var text = new char[256];
        var length = GetLocaleInfoEx(tag, LocaleEnglishDisplayName, text, text.Length);
        return length > 1 ? $"{new string(text, 0, length - 1)} · {tag}" : tag;
    }
}

/// <summary>The public IP address, from ipify's plain-text endpoint, only when asked.</summary>
public sealed class IpifyPublicAddress : IPublicAddress
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <inheritdoc/>
    public async Task<(string? Address, string? Problem)> LookUpAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var text = (await Http.GetStringAsync(new Uri("https://api.ipify.org"), cancellationToken)).Trim();
            return System.Net.IPAddress.TryParse(text, out _) ? (text, null) : (null, "The answer was not an address.");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return (null, $"Could not reach api.ipify.org: {exception.Message}");
        }
    }
}
