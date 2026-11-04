using System.Net;
using System.Net.Sockets;

namespace WinLevers.Core.Network;

/// <summary>TCP or UDP.</summary>
public enum NetProtocol
{
    /// <summary>TCP: connections, with a state.</summary>
    Tcp,

    /// <summary>UDP: no connections, only sockets bound to a port.</summary>
    Udp,
}

/// <summary>A TCP connection's state, numbered as Windows numbers it (MIB_TCP_STATE).</summary>
public enum TcpState
{
    /// <summary>Not a TCP endpoint, or a state Windows did not name.</summary>
    None = 0,

    /// <summary>Closed.</summary>
    Closed = 1,

    /// <summary>Waiting for connections: a server.</summary>
    Listen = 2,

    /// <summary>Connecting out.</summary>
    SynSent = 3,

    /// <summary>Being connected to.</summary>
    SynReceived = 4,

    /// <summary>Connected.</summary>
    Established = 5,

    /// <summary>Closing.</summary>
    FinWait1 = 6,

    /// <summary>Closing.</summary>
    FinWait2 = 7,

    /// <summary>The other side closed.</summary>
    CloseWait = 8,

    /// <summary>Closing.</summary>
    Closing = 9,

    /// <summary>Closing.</summary>
    LastAck = 10,

    /// <summary>Closed, waiting out late packets.</summary>
    TimeWait = 11,

    /// <summary>Being deleted.</summary>
    DeleteTcb = 12,
}

/// <summary>What kind of address it is, which says who could be at the other end.</summary>
public enum AddressKind
{
    /// <summary>0.0.0.0 or ::, meaning every address this PC has.</summary>
    Any,

    /// <summary>This PC itself.</summary>
    Loopback,

    /// <summary>The local network: private ranges, link-local, unique-local IPv6.</summary>
    Local,

    /// <summary>Multicast or broadcast.</summary>
    Multicast,

    /// <summary>Anywhere else: the internet.</summary>
    Internet,
}

/// <summary>One socket in Windows' TCP or UDP table.</summary>
/// <param name="Protocol">TCP or UDP.</param>
/// <param name="LocalAddress">The address on this PC.</param>
/// <param name="LocalPort">The port on this PC.</param>
/// <param name="RemoteAddress">The other end, or null for a listening TCP socket or any UDP socket.</param>
/// <param name="RemotePort">The other end's port, or 0.</param>
/// <param name="State">The TCP state; None for UDP.</param>
/// <param name="ProcessId">The process that owns it.</param>
public sealed record NetEndpoint(
    NetProtocol Protocol,
    IPAddress LocalAddress,
    int LocalPort,
    IPAddress? RemoteAddress,
    int RemotePort,
    TcpState State,
    int ProcessId)
{
    /// <summary>Whether it waits for connections rather than being one.</summary>
    public bool IsListening => Protocol == NetProtocol.Udp || State == TcpState.Listen;

    /// <summary>What sits at the other end.</summary>
    public AddressKind RemoteKind => RemoteAddress is null ? AddressKind.Any : Addresses.KindOf(RemoteAddress);
}

/// <summary>A process that owns sockets.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">Its executable's file name, such as sshd.exe.</param>
/// <param name="Path">Its full path, or null when Windows will not say (a protected process).</param>
/// <param name="Services">The Windows services running inside it, for svchost.exe and the like.</param>
public sealed record NetProcess(int Id, string Name, string? Path, IReadOnlyList<string> Services)
{
    /// <summary>"sshd.exe", or "svchost.exe (TermService)" when it hosts services.</summary>
    public string DisplayName => Services.Count == 0 ? Name : $"{Name} ({string.Join(", ", Services)})";

    /// <summary>A process whose name and path could not be read.</summary>
    public static NetProcess Unknown(int id) => new(id, id == 4 ? "System" : $"Process {id}", null, []);
}

/// <summary>Every socket and its process, read at one moment.</summary>
/// <param name="Endpoints">Every TCP and UDP socket.</param>
/// <param name="Processes">The processes that own them, by id.</param>
/// <param name="ReadUtc">When.</param>
/// <param name="Problem">Why the tables could not be read, or null.</param>
public sealed record NetworkSnapshot(
    IReadOnlyList<NetEndpoint> Endpoints,
    IReadOnlyDictionary<int, NetProcess> Processes,
    DateTimeOffset ReadUtc,
    string? Problem = null)
{
    /// <summary>The process that owns a socket.</summary>
    public NetProcess ProcessOf(NetEndpoint endpoint) =>
        Processes.TryGetValue(endpoint.ProcessId, out var process) ? process : NetProcess.Unknown(endpoint.ProcessId);
}

/// <summary>Reads Windows' TCP and UDP tables and the processes behind them. No administrator rights needed.</summary>
public interface INetworkReader
{
    /// <summary>Every socket now. Never throws: a failure is in <see cref="NetworkSnapshot.Problem"/>.</summary>
    NetworkSnapshot Read();
}

/// <summary>Looks up the name behind an address.</summary>
public interface IHostNames
{
    /// <summary>The address's host name, or null. Never throws.</summary>
    Task<string?> NameOfAsync(IPAddress address);
}

/// <summary>Classifying addresses.</summary>
public static class Addresses
{
    /// <summary>What kind of address it is.</summary>
    public static AddressKind KindOf(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return AddressKind.Any;
        }

        if (IPAddress.IsLoopback(address))
        {
            return AddressKind.Loopback;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();

            return b[0] switch
            {
                10 => AddressKind.Local,
                172 when b[1] is >= 16 and <= 31 => AddressKind.Local,
                192 when b[1] == 168 => AddressKind.Local,
                169 when b[1] == 254 => AddressKind.Local,
                100 when b[1] is >= 64 and <= 127 => AddressKind.Local,
                >= 224 => AddressKind.Multicast,
                _ => AddressKind.Internet,
            };
        }

        if (address.IsIPv6Multicast)
        {
            return AddressKind.Multicast;
        }

        var first = address.GetAddressBytes()[0];

        return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || (first & 0xFE) == 0xFC
            ? AddressKind.Local
            : AddressKind.Internet;
    }

    /// <summary>"192.168.1.5:445" or "[fe80::1]:445".</summary>
    public static string WithPort(IPAddress address, int port)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]:{port}" : $"{address}:{port}";
    }

    /// <summary>"Internet", "Local network", "This PC" and so on.</summary>
    public static string KindText(AddressKind kind) => kind switch
    {
        AddressKind.Internet => "Internet",
        AddressKind.Local => "Local network",
        AddressKind.Loopback => "This PC",
        AddressKind.Multicast => "Multicast",
        _ => "Any",
    };
}
