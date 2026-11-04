using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using WinLevers.Core.Tools;

namespace WinLevers.Windows.Tools;

/// <summary>Adapters' DNS settings from the IP helper and the registry; the cache flushed through dnsapi; resolvers timed with one raw query.</summary>
public sealed partial class WindowsDnsTools : IDnsTools
{
    private const string Interfaces = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";

    /// <inheritdoc/>
    public IReadOnlyList<DnsAdapter> Adapters()
    {
        var adapters = new List<DnsAdapter>();

        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var properties = adapter.GetIPProperties();
                var index = properties.GetIPv4Properties()?.Index ?? 0;

                if (index == 0)
                {
                    continue;
                }

                // A NameServer value is what "set by hand" leaves; DHCP fills DhcpNameServer instead.
                var manual = Microsoft.Win32.Registry.GetValue(Interfaces + adapter.Id, "NameServer", null) as string;

                adapters.Add(new DnsAdapter(
                    index,
                    adapter.Name,
                    adapter.Description,
                    [.. properties.DnsAddresses.Select(a => a.ToString())],
                    string.IsNullOrWhiteSpace(manual)));
            }
        }
        catch (NetworkInformationException)
        {
            // Nothing listed; the page says so.
        }

        return adapters;
    }

    /// <inheritdoc/>
    public bool Flush() => DnsFlushResolverCache();

    /// <inheritdoc/>
    public async Task<long?> TimeAsync(string server, string name, CancellationToken cancellationToken)
    {
        if (!IPAddress.TryParse(server, out var address))
        {
            return null;
        }

        try
        {
            using var udp = new UdpClient(address.AddressFamily);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(2000);

            var query = Query(name);
            var watch = Stopwatch.StartNew();
            await udp.SendAsync(query, new IPEndPoint(address, 53), timeout.Token);
            var reply = await udp.ReceiveAsync(timeout.Token);

            // The reply carries our id and the response bit.
            return reply.Buffer.Length >= 12 && reply.Buffer[0] == query[0] && reply.Buffer[1] == query[1] && (reply.Buffer[2] & 0x80) != 0
                ? watch.ElapsedMilliseconds
                : null;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Sets one adapter's DNS servers with netsh, as Settings does; runs in the administrator helper.</summary>
    public static string? Apply(int index, DnsServers servers)
    {
        var i = index.ToString(CultureInfo.InvariantCulture);
        var commands = new List<string[]>();

        if (servers.Automatic)
        {
            commands.Add(["interface", "ipv4", "set", "dnsservers", $"name={i}", "source=dhcp"]);
            commands.Add(["interface", "ipv6", "set", "dnsservers", $"name={i}", "source=dhcp"]);
        }
        else
        {
            Add("ipv4", servers.V4);
            Add("ipv6", servers.V6);
        }

        void Add(string family, IReadOnlyList<string> list)
        {
            if (list.Count == 0)
            {
                commands.Add(["interface", family, "set", "dnsservers", $"name={i}", "source=dhcp"]);
                return;
            }

            commands.Add(["interface", family, "set", "dnsservers", $"name={i}", "source=static", $"address={list[0]}", "register=primary", "validate=no"]);

            for (var n = 1; n < list.Count; n++)
            {
                commands.Add(["interface", family, "add", "dnsservers", $"name={i}", $"address={list[n]}", $"index={n + 1}", "validate=no"]);
            }
        }

        foreach (var arguments in commands)
        {
            var start = new ProcessStartInfo(TrustedPaths.System("netsh.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };

            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start)!;
            var said = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                return said.Length > 0 ? said : $"netsh stopped with code {process.ExitCode}.";
            }
        }

        DnsFlushResolverCache();
        return null;
    }

    // A standard query for one A record, recursion desired.
    private static byte[] Query(string name)
    {
        var id = (ushort)Random.Shared.Next(ushort.MaxValue);
        var bytes = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };

        foreach (var label in name.TrimEnd('.').Split('.'))
        {
            var ascii = Encoding.ASCII.GetBytes(label);
            bytes.Add((byte)ascii.Length);
            bytes.AddRange(ascii);
        }

        bytes.AddRange([0, 0, 1, 0, 1]);
        return [.. bytes];
    }

    [LibraryImport("dnsapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DnsFlushResolverCache();
}

/// <summary>The hosts file, read directly; copies kept in WinLevers' own folder before every save.</summary>
public sealed class WindowsHostsStore : IHostsStore
{
    private static readonly string Folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinLevers", "hosts-backups");

    /// <inheritdoc/>
    public string Path { get; } = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

    /// <inheritdoc/>
    public (string Text, string? Problem) Read()
    {
        try
        {
            return (File.ReadAllText(Path), null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (string.Empty, $"The hosts file could not be read: {exception.Message}");
        }
    }

    /// <inheritdoc/>
    public string? Backup(string text)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var file = System.IO.Path.Combine(Folder, $"hosts-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            File.WriteAllText(file, text);
            return file;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<(string Path, DateTimeOffset When)> Backups()
    {
        try
        {
            return Directory.Exists(Folder)
                ? [.. new DirectoryInfo(Folder).EnumerateFiles("hosts-*.txt").OrderByDescending(f => f.LastWriteTimeUtc).Select(f => (f.FullName, new DateTimeOffset(f.LastWriteTime)))]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Writes the hosts file and flushes the DNS cache; runs in the administrator helper.</summary>
    public static string? Write(string text)
    {
        try
        {
            var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
            File.WriteAllText(path, text, new UTF8Encoding(false));
            new WindowsDnsTools().Flush();
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }
}

/// <summary>Saved Wi-Fi networks through the WLAN API, whose answers are not translated, unlike netsh's.</summary>
public sealed partial class WindowsWifi : IWifi
{
    private const int ServiceNotActive = 1062;
    private const int AccessDenied = 5;
    private const uint PlainTextKey = 0x4;

    /// <inheritdoc/>
    public (IReadOnlyList<WifiProfile> Profiles, WifiConnection? Current, string? Problem) Read()
    {
        var result = WlanOpenHandle(2, IntPtr.Zero, out _, out var handle);

        if (result != 0)
        {
            return ([], null, result == ServiceNotActive
                ? "Wi-Fi is not available on this PC: it has no wireless adapter, or the WLAN AutoConfig service is off."
                : $"Wi-Fi could not be read (error {result}).");
        }

        try
        {
            var profiles = new List<WifiProfile>();
            WifiConnection? current = null;

            foreach (var iface in Interfaces(handle))
            {
                var connected = Connection(handle, iface);
                current ??= connected;

                if (WlanGetProfileList(handle, iface, IntPtr.Zero, out var list) != 0)
                {
                    continue;
                }

                try
                {
                    var count = Marshal.ReadInt32(list);

                    for (var i = 0; i < count; i++)
                    {
                        // WLAN_PROFILE_INFO: 256 wide chars of name, then flags.
                        var name = Marshal.PtrToStringUni(list + 8 + (i * 516)) ?? string.Empty;
                        var (security, auto) = Details(handle, iface, name);
                        profiles.Add(new WifiProfile(name, security, auto, connected?.Ssid == name));
                    }
                }
                finally
                {
                    WlanFreeMemory(list);
                }
            }

            return (profiles.DistinctBy(p => p.Name).ToList(), current, null);
        }
        finally
        {
            WlanCloseHandle(handle, IntPtr.Zero);
        }
    }

    /// <inheritdoc/>
    public string? Forget(string profile) => WithHandle(handle =>
    {
        foreach (var iface in Interfaces(handle))
        {
            var result = WlanDeleteProfile(handle, iface, profile, IntPtr.Zero);

            if (result == 0)
            {
                return null;
            }

            if (result == AccessDenied)
            {
                return "needs administrator rights";
            }
        }

        return "The network was not found.";
    });

    /// <inheritdoc/>
    public string? Key(string profile) => WithHandle(handle =>
    {
        foreach (var iface in Interfaces(handle))
        {
            var flags = PlainTextKey;

            if (WlanGetProfile(handle, iface, profile, IntPtr.Zero, out var xml, ref flags, out _) != 0)
            {
                continue;
            }

            try
            {
                var document = XDocument.Parse(Marshal.PtrToStringUni(xml) ?? string.Empty);
                return document.Descendants().FirstOrDefault(e => e.Name.LocalName == "keyMaterial")?.Value;
            }
            finally
            {
                WlanFreeMemory(xml);
            }
        }

        return null;
    });

    private static string? WithHandle(Func<IntPtr, string?> work)
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var handle) != 0)
        {
            return "Wi-Fi is not available on this PC.";
        }

        try
        {
            return work(handle);
        }
        finally
        {
            WlanCloseHandle(handle, IntPtr.Zero);
        }
    }

    // WLAN_INTERFACE_INFO_LIST: count, index, then entries of a GUID, 256 wide chars and a state.
    private static List<Guid> Interfaces(IntPtr handle)
    {
        var ids = new List<Guid>();

        if (WlanEnumInterfaces(handle, IntPtr.Zero, out var list) != 0)
        {
            return ids;
        }

        try
        {
            var count = Marshal.ReadInt32(list);

            for (var i = 0; i < count; i++)
            {
                ids.Add(Marshal.PtrToStructure<Guid>(list + 8 + (i * 532)));
            }
        }
        finally
        {
            WlanFreeMemory(list);
        }

        return ids;
    }

    private static (string Security, bool Auto) Details(IntPtr handle, Guid iface, string name)
    {
        uint flags = 0;

        if (WlanGetProfile(handle, iface, name, IntPtr.Zero, out var xml, ref flags, out _) != 0)
        {
            return ("Unknown", false);
        }

        try
        {
            var document = XDocument.Parse(Marshal.PtrToStringUni(xml) ?? string.Empty);
            string? Value(string local) => document.Descendants().FirstOrDefault(e => e.Name.LocalName == local)?.Value;

            var security = Value("authentication") switch
            {
                "open" => "Open",
                "WPA2PSK" => "WPA2-Personal",
                "WPA3SAE" => "WPA3-Personal",
                "WPA2" => "WPA2-Enterprise",
                "WPA3ENT192" or "WPA3ENT" => "WPA3-Enterprise",
                "WPAPSK" => "WPA-Personal",
                var other => other ?? "Unknown",
            };

            return (security, Value("connectionMode") == "auto");
        }
        catch (System.Xml.XmlException)
        {
            return ("Unknown", false);
        }
        finally
        {
            WlanFreeMemory(xml);
        }
    }

    // wlan_intf_opcode_current_connection = 7: WLAN_CONNECTION_ATTRIBUTES.
    private static WifiConnection? Connection(IntPtr handle, Guid iface)
    {
        if (WlanQueryInterface(handle, iface, 7, IntPtr.Zero, out _, out var data, out _) != 0)
        {
            return null;
        }

        try
        {
            // isState (4), mode (4), profile name (512); then the association: SSID length (4) and 32 bytes, BSS type at 36, BSSID at 40, PHY type at 48, PHY index at 52, signal quality at 56.
            var state = Marshal.ReadInt32(data);

            if (state != 1)
            {
                return null;
            }

            var association = data + 520;
            var length = Marshal.ReadInt32(association);
            var ssid = Encoding.UTF8.GetString(Enumerable.Range(0, Math.Clamp(length, 0, 32)).Select(i => Marshal.ReadByte(association + 4 + i)).ToArray());
            var bssid = string.Join(':', Enumerable.Range(0, 6).Select(i => Marshal.ReadByte(association + 40 + i).ToString("X2", CultureInfo.InvariantCulture)));
            var signal = Marshal.ReadInt32(association + 56);

            return new WifiConnection(ssid, signal, bssid, string.Empty);
        }
        finally
        {
            WlanFreeMemory(data);
        }
    }

    [LibraryImport("wlanapi.dll")]
    private static partial int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

    [LibraryImport("wlanapi.dll")]
    private static partial int WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [LibraryImport("wlanapi.dll")]
    private static partial int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

    [LibraryImport("wlanapi.dll")]
    private static partial int WlanGetProfileList(IntPtr handle, in Guid iface, IntPtr reserved, out IntPtr list);

    [LibraryImport("wlanapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WlanGetProfile(IntPtr handle, in Guid iface, string name, IntPtr reserved, out IntPtr xml, ref uint flags, out uint access);

    [LibraryImport("wlanapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WlanDeleteProfile(IntPtr handle, in Guid iface, string name, IntPtr reserved);

    [LibraryImport("wlanapi.dll")]
    private static partial int WlanQueryInterface(IntPtr handle, in Guid iface, int opCode, IntPtr reserved, out int size, out IntPtr data, out int valueType);

    [LibraryImport("wlanapi.dll")]
    private static partial void WlanFreeMemory(IntPtr memory);
}

/// <summary>Restore points through WMI's SystemRestore class, which needs administrator rights both to list and to make them.</summary>
public sealed class WindowsRestorePoints : IRestorePoints
{
    private const string FrequencyKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";

    /// <inheritdoc/>
    public (IReadOnlyList<RestorePoint> Points, string? Problem) List()
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
            dynamic services = locator.ConnectServer(".", @"root\default");
            dynamic set = services.ExecQuery("SELECT SequenceNumber, Description, CreationTime, RestorePointType FROM SystemRestore");
            var points = new List<RestorePoint>();

            for (var i = 0; i < (int)set.Count; i++)
            {
                dynamic item = set.ItemIndex(i);
                string created = item.CreationTime;
                var when = DateTime.TryParseExact(created[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc)
                    ? new DateTimeOffset(utc, TimeSpan.Zero)
                    : DateTimeOffset.MinValue;

                points.Add(new RestorePoint((int)item.SequenceNumber, (string)item.Description, when, RestorePoint.KindName((int)item.RestorePointType)));
            }

            return ([.. points.OrderByDescending(p => p.Created)], null);
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return ([], exception.HResult == unchecked((int)0x80041003) ? "Listing restore points needs administrator rights." : exception.Message.Trim());
        }
    }

    /// <inheritdoc/>
    public string? Create(string description)
    {
        // Windows makes at most one a day unless told otherwise; the value is
        // set for this one call and removed again.
        using var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(FrequencyKey, writable: true);
        var had = key.GetValue("SystemRestorePointCreationFrequency");
        key.SetValue("SystemRestorePointCreationFrequency", 0, Microsoft.Win32.RegistryValueKind.DWord);

        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
            dynamic services = locator.ConnectServer(".", @"root\default");
            dynamic restore = services.Get("SystemRestore");
            dynamic input = restore.Methods_.Item("CreateRestorePoint").InParameters.SpawnInstance_();
            input.Description = description;
            input.RestorePointType = 12;
            input.EventType = 100;
            dynamic output = restore.ExecMethod_("CreateRestorePoint", input);
            int code = output.ReturnValue;

            return code switch
            {
                0 => null,
                1058 => "System Protection is off for the system drive. Turn it on in System Protection first.",
                _ => $"Windows did not make the restore point (code {code}).",
            };
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return exception.Message.Trim();
        }
        finally
        {
            if (had is null)
            {
                key.DeleteValue("SystemRestorePointCreationFrequency", throwOnMissingValue: false);
            }
            else
            {
                key.SetValue("SystemRestorePointCreationFrequency", had, Microsoft.Win32.RegistryValueKind.DWord);
            }
        }
    }

    /// <inheritdoc/>
    public bool? IsProtectionOn() =>
        Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + FrequencyKey, "RPSessionInterval", null) is int interval ? interval != 0 : null;

    /// <summary>Restore points as one line of JSON, for the helper's outcome message.</summary>
    public static string ToJson(IReadOnlyList<RestorePoint> points) => JsonSerializer.Serialize(points);

    /// <summary>Reads <see cref="ToJson"/> back.</summary>
    public static IReadOnlyList<RestorePoint> FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<RestorePoint>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
