using System.Net;
using System.Net.Sockets;

namespace WinLevers.Core.Network;

/// <summary>A local network this PC is on: an adapter's IPv4 address and its prefix.</summary>
/// <param name="Adapter">The adapter's name, such as "Wi-Fi".</param>
/// <param name="Address">This PC's address on it.</param>
/// <param name="PrefixLength">The subnet's prefix, such as 24.</param>
/// <param name="Gateway">The router, when the adapter has one.</param>
public sealed record LanNetwork(string Adapter, IPAddress Address, int PrefixLength, IPAddress? Gateway)
{
    /// <summary>The widest range a scan covers: a /22, 1,022 addresses. A wider subnet is scanned as the /24 around this PC.</summary>
    public const int WidestPrefix = 22;

    /// <summary>The prefix actually scanned.</summary>
    public int ScannedPrefix => PrefixLength < WidestPrefix ? 24 : Math.Min(PrefixLength, 30);

    /// <summary>"10.0.0.0/24".</summary>
    public string Range => $"{Network(ScannedPrefix)}/{ScannedPrefix}";

    /// <summary>"Wi-Fi · 192.168.1.0/24 · 254 addresses".</summary>
    public string Label => $"{Adapter} · {Range} · {HostCount} addresses";

    /// <summary>How many addresses a scan tries.</summary>
    public int HostCount => (1 << (32 - ScannedPrefix)) - 2;

    /// <summary>Every host address in the scanned range, without the network and broadcast addresses.</summary>
    public IEnumerable<IPAddress> Hosts()
    {
        var start = ToUInt(Network(ScannedPrefix));

        for (uint i = 1; i <= (uint)HostCount; i++)
        {
            yield return FromUInt(start + i);
        }
    }

    private IPAddress Network(int prefix) => FromUInt(ToUInt(Address) & (prefix == 0 ? 0 : uint.MaxValue << (32 - prefix)));

    /// <summary>An IPv4 address as a number, for sorting and arithmetic.</summary>
    public static uint ToUInt(IPAddress address)
    {
        var bytes = address.MapToIPv4().GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static IPAddress FromUInt(uint value) => new([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
}

/// <summary>One device found on the local network.</summary>
/// <param name="Address">Its IPv4 address.</param>
public sealed record LanDevice(IPAddress Address)
{
    /// <summary>Its hardware address, when ARP answered: "AA-BB-CC-DD-EE-FF".</summary>
    public string? Mac { get; init; }

    /// <summary>Its name, from reverse DNS, when the network's DNS knows it.</summary>
    public string? Name { get; init; }

    /// <summary>How long it took to answer a ping, or null when it did not answer ping.</summary>
    public long? RoundTripMs { get; init; }

    /// <summary>The TCP ports that accepted a connection, from <see cref="LanPorts.Probed"/>.</summary>
    public IReadOnlyList<int> OpenPorts { get; init; } = [];

    /// <summary>Whether it is this PC.</summary>
    public bool IsThisPc { get; init; }

    /// <summary>Whether it is the adapter's gateway.</summary>
    public bool IsGateway { get; init; }

    /// <summary>Whether the hardware address is a private, randomised one, as phones use per network.</summary>
    /// <remarks>The locally administered bit: the second-lowest bit of the first byte.</remarks>
    public bool IsRandomMac => Mac is { Length: >= 2 } mac
        && byte.TryParse(mac[..2], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var first)
        && (first & 0x02) != 0;

    /// <summary>The manufacturer's part of the hardware address, for a web search: "AA:BB:CC".</summary>
    public string? Oui => Mac is { Length: >= 8 } mac && !IsRandomMac ? mac[..8].Replace('-', ':') : null;

    /// <summary>A best guess at what it is, from what it is and which ports it answers on.</summary>
    public string Kind => LanPorts.Guess(this);
}

/// <summary>The TCP ports a scan tries, and what they say about a device.</summary>
public static class LanPorts
{
    /// <summary>Port and what usually listens there.</summary>
    public static IReadOnlyDictionary<int, string> Probed { get; } = new Dictionary<int, string>
    {
        [21] = "FTP",
        [22] = "SSH",
        [23] = "Telnet",
        [53] = "DNS",
        [80] = "Web (HTTP)",
        [139] = "NetBIOS",
        [443] = "Web (HTTPS)",
        [445] = "File sharing (SMB)",
        [548] = "Apple file sharing",
        [554] = "Video stream (RTSP)",
        [631] = "Printing (IPP)",
        [1883] = "MQTT (smart home)",
        [3389] = "Remote Desktop",
        [5000] = "Web (5000)",
        [5900] = "VNC",
        [8008] = "Chromecast",
        [8080] = "Web (8080)",
        [8443] = "Web (8443)",
        [9100] = "Printing (raw)",
        [62078] = "Apple device sync",
    };

    /// <summary>"SSH", or "port 1234".</summary>
    public static string Name(int port) => Probed.TryGetValue(port, out var name) ? name : $"port {port}";

    /// <summary>Whether a browser can open it.</summary>
    public static bool IsWeb(int port) => port is 80 or 443 or 5000 or 8080 or 8443;

    /// <summary>A best guess at what a device is. Ports are a hint, never proof.</summary>
    public static string Guess(LanDevice device)
    {
        var ports = device.OpenPorts.ToHashSet();

        return device.IsThisPc ? "This PC"
            : device.IsGateway ? "Router"
            : ports.Contains(9100) || ports.Contains(631) ? "Printer"
            : ports.Contains(62078) ? "iPhone or iPad"
            : ports.Contains(548) ? "Mac or Apple file server"
            : ports.Contains(8008) ? "Chromecast or Google speaker"
            : ports.Contains(554) ? "Camera or video device"
            : ports.Contains(3389) || (ports.Contains(445) && ports.Contains(139)) ? "Windows PC"
            : ports.Contains(445) ? "File server or NAS"
            : ports.Contains(1883) ? "Smart home hub"
            : ports.Contains(22) ? "Linux, Mac or server"
            : ports.Contains(53) ? "Network device"
            : ports.Any(IsWeb) ? "Device with a web page"
            : device.IsRandomMac ? "Phone or laptop (private address)"
            : "Unknown";
    }
}

/// <summary>Finds devices on a local network.</summary>
public interface ILanScanner
{
    /// <summary>The IPv4 networks this PC is on, gateway first. Never throws.</summary>
    IReadOnlyList<LanNetwork> Networks();

    /// <summary>Tries every address in the network, reporting each device as it is found and how many addresses have been tried.</summary>
    Task ScanAsync(LanNetwork network, IProgress<LanDevice> found, IProgress<int> tried, CancellationToken cancellationToken);

    /// <summary>Checks which of <see cref="LanPorts.Probed"/> one device accepts a connection on.</summary>
    Task<IReadOnlyList<int>> PortsAsync(IPAddress address, CancellationToken cancellationToken);
}

/// <summary>The single-target tools: ping, trace, look up, check a port.</summary>
public interface INetTools
{
    /// <summary>One ping: the round trip in milliseconds, or the reason it failed.</summary>
    Task<(long? Ms, string? Problem, IPAddress? Address)> PingAsync(string host, int ttl, int timeoutMs, CancellationToken cancellationToken);

    /// <summary>Every address a name resolves to, or the reason it failed.</summary>
    Task<(IReadOnlyList<IPAddress> Addresses, string? Problem)> LookUpAsync(string host, CancellationToken cancellationToken);

    /// <summary>The name an address resolves back to, or null.</summary>
    Task<string?> ReverseAsync(IPAddress address, CancellationToken cancellationToken);

    /// <summary>Whether a TCP port accepts a connection, and how long it took.</summary>
    Task<(bool Open, long Ms, string? Problem)> PortAsync(string host, int port, int timeoutMs, CancellationToken cancellationToken);
}

/// <summary>Parses what a user types into a tool.</summary>
public static class NetInput
{
    /// <summary>"host" or "host:port" from a box; the default port when none is given, or null when the port is not a number.</summary>
    public static (string Host, int? Port) HostAndPort(string text, int? defaultPort = null)
    {
        var trimmed = text.Trim();

        // "[::1]:80" and bare IPv6 addresses keep their colons.
        if (trimmed.StartsWith('[') && trimmed.IndexOf(']') is var close and > 0)
        {
            var rest = trimmed[(close + 1)..];
            return (trimmed[1..close], rest.StartsWith(':') && int.TryParse(rest[1..], out var p6) ? p6 : defaultPort);
        }

        if (IPAddress.TryParse(trimmed, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return (trimmed, defaultPort);
        }

        var colon = trimmed.LastIndexOf(':');

        return colon > 0 && int.TryParse(trimmed[(colon + 1)..], out var port) && port is > 0 and < 65536
            ? (trimmed[..colon], port)
            : (trimmed, colon > 0 ? null : defaultPort);
    }
}
