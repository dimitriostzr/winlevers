using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using WinLevers.Core.Network;

namespace WinLevers.Windows.Network;

/// <summary>Finds devices with a ping and an ARP request to every address, then asks DNS for names and tries a few ports.</summary>
/// <remarks>
/// ARP answers even when a device's firewall drops pings, as Windows' own
/// does by default, so a device counts as found when either answers. It all
/// stays on the local network, and runs only when the user presses Scan.
/// </remarks>
public sealed partial class WindowsLanScanner : ILanScanner, INetTools
{
    // SendARP blocks for about three seconds on an address nobody has, so
    // enough run at once that a /24 takes two rounds.
    private const int Parallel = 128;
    private const int PingTimeoutMs = 700;
    private const int PortTimeoutMs = 600;
    private static readonly TimeSpan NameTimeout = TimeSpan.FromSeconds(2);

    /// <inheritdoc/>
    public IReadOnlyList<LanNetwork> Networks()
    {
        var networks = new List<LanNetwork>();

        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var properties = adapter.GetIPProperties();
                var gateway = properties.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));

                foreach (var unicast in properties.UnicastAddresses)
                {
                    // Link-local (169.254) addresses mean DHCP failed: nothing to scan there.
                    if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && unicast.PrefixLength is > 0 and < 31
                        && !unicast.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    {
                        networks.Add(new LanNetwork(adapter.Name, unicast.Address, unicast.PrefixLength, gateway));
                    }
                }
            }
        }
        catch (NetworkInformationException)
        {
            // No adapters listed; the page says there is nothing to scan.
        }

        return [.. networks.OrderBy(n => n.Gateway is null)];
    }

    /// <inheritdoc/>
    public async Task ScanAsync(LanNetwork network, IProgress<LanDevice> found, IProgress<int> tried, CancellationToken cancellationToken)
    {
        var count = 0;

        await System.Threading.Tasks.Parallel.ForEachAsync(
            network.Hosts(),
            new ParallelOptions { MaxDegreeOfParallelism = Parallel, CancellationToken = cancellationToken },
            async (address, token) =>
            {
                var device = await ProbeAsync(network, address, token);
                tried.Report(Interlocked.Increment(ref count));

                if (device is not null)
                {
                    found.Report(device);
                }
            });
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<int>> PortsAsync(IPAddress address, CancellationToken cancellationToken)
    {
        var open = await Task.WhenAll(LanPorts.Probed.Keys.Select(async port =>
            (await PortAsync(address.ToString(), port, PortTimeoutMs, cancellationToken)).Open ? port : 0));

        return [.. open.Where(p => p > 0).Order()];
    }

    /// <inheritdoc/>
    public async Task<(long? Ms, string? Problem, IPAddress? Address)> PingAsync(string host, int ttl, int timeoutMs, CancellationToken cancellationToken)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, TimeSpan.FromMilliseconds(timeoutMs), new byte[32], new PingOptions(ttl, true), cancellationToken);

            return reply.Status switch
            {
                IPStatus.Success => (reply.RoundtripTime, null, reply.Address),
                IPStatus.TtlExpired or IPStatus.TimeExceeded => (reply.RoundtripTime, "hop", reply.Address),
                IPStatus.TimedOut => (null, "No answer in time", null),
                IPStatus.DestinationHostUnreachable => (null, "Host unreachable", reply.Address),
                IPStatus.DestinationNetworkUnreachable => (null, "Network unreachable", reply.Address),
                var status => (null, status.ToString(), reply.Address),
            };
        }
        catch (PingException exception)
        {
            return (null, exception.InnerException?.Message ?? exception.Message, null);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return (null, exception.Message, null);
        }
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<IPAddress> Addresses, string? Problem)> LookUpAsync(string host, CancellationToken cancellationToken)
    {
        try
        {
            return (await Dns.GetHostAddressesAsync(host, cancellationToken), null);
        }
        catch (SocketException exception)
        {
            return ([], exception.SocketErrorCode == SocketError.HostNotFound ? "No such name" : exception.Message);
        }
        catch (ArgumentException exception)
        {
            return ([], exception.Message);
        }
    }

    /// <inheritdoc/>
    public async Task<string?> ReverseAsync(IPAddress address, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(NameTimeout);
            var entry = await Dns.GetHostEntryAsync(address.ToString(), timeout.Token);
            return string.IsNullOrWhiteSpace(entry.HostName) || entry.HostName == address.ToString() ? null : entry.HostName;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<(bool Open, long Ms, string? Problem)> PortAsync(string host, int port, int timeoutMs, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();

        try
        {
            using var client = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(timeoutMs);
            await client.ConnectAsync(host, port, timeout.Token);
            return (true, watch.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (false, watch.ElapsedMilliseconds, "No answer in time: closed, or filtered by a firewall");
        }
        catch (SocketException exception)
        {
            return (false, watch.ElapsedMilliseconds, exception.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => "Refused: nothing is listening",
                SocketError.HostNotFound => "No such name",
                _ => exception.Message,
            });
        }
    }

    private async Task<LanDevice?> ProbeAsync(LanNetwork network, IPAddress address, CancellationToken token)
    {
        var ping = PingAsync(address.ToString(), 128, PingTimeoutMs, token);
        // Its own thread: blocking calls on pool threads starve the pool,
        // which then grows by a thread or two a second.
        var mac = Task.Factory.StartNew(() => Arp(address, network.Address), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        var (ms, _, _) = await ping;
        var hardware = await mac;
        var isThisPc = address.Equals(network.Address);

        if (ms is null && hardware is null && !isThisPc)
        {
            return null;
        }

        var name = ReverseAsync(address, token);
        var ports = PortsAsync(address, token);

        return new LanDevice(address)
        {
            Mac = hardware,
            RoundTripMs = ms,
            Name = await name,
            OpenPorts = await ports,
            IsThisPc = isThisPc,
            IsGateway = address.Equals(network.Gateway),
        };
    }

    // An ARP request for one address, from this PC's address on that network.
    private static string? Arp(IPAddress target, IPAddress source)
    {
        var mac = new byte[6];
        var length = mac.Length;

        var result = SendARP(BitConverter.ToUInt32(target.GetAddressBytes()), BitConverter.ToUInt32(source.GetAddressBytes()), mac, ref length);

        return result == 0 && length == 6 && mac.Any(b => b != 0) ? string.Join('-', mac.Select(b => b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture))) : null;
    }

    [LibraryImport("iphlpapi.dll")]
    private static partial int SendARP(uint destination, uint source, [Out] byte[] macAddress, ref int length);
}
