using System.Globalization;
using WinLevers.Core.Firewall;

namespace WinLevers.Core.Network;

/// <summary>Which addresses a listening program waits on.</summary>
public enum Binding
{
    /// <summary>Every address this PC has: reachable from any network it is on, as far as the program goes.</summary>
    AllAddresses,

    /// <summary>Some addresses, but not loopback only.</summary>
    SomeAddresses,

    /// <summary>Only this PC itself: nothing on the network can connect.</summary>
    ThisPcOnly,
}

/// <summary>Whether something on the network could reach a listening program.</summary>
public enum Reach
{
    /// <summary>It listens on this PC only.</summary>
    ThisPcOnly,

    /// <summary>The firewall blocks it.</summary>
    Blocked,

    /// <summary>The firewall lets it in.</summary>
    Reachable,

    /// <summary>The firewall is off for this network, so nothing stops a connection.</summary>
    FirewallOff,
}

/// <summary>One program waiting for connections on one port.</summary>
/// <param name="Protocol">TCP or UDP.</param>
/// <param name="Port">The port.</param>
/// <param name="Process">The program.</param>
/// <param name="Binding">Which addresses it waits on.</param>
/// <param name="Addresses">Those addresses, as text.</param>
public sealed record Listener(NetProtocol Protocol, int Port, NetProcess Process, Binding Binding, string Addresses);

/// <summary>Whether a listener can be reached, and why.</summary>
/// <param name="Reach">The answer.</param>
/// <param name="Reason">In words, naming the rule that decided it.</param>
/// <param name="Who">Who could connect when it is reachable: "anyone", "devices on your local network", or some addresses.</param>
public sealed record Verdict(Reach Reach, string Reason, string Who);

/// <summary>A server program worth knowing about when it listens.</summary>
/// <param name="Name">What people call it.</param>
/// <param name="TcpPorts">Its usual TCP ports.</param>
/// <param name="UdpPorts">Its usual UDP ports.</param>
/// <param name="Why">What it means when other devices can reach it.</param>
public sealed record NotableService(string Name, IReadOnlyList<int> TcpPorts, IReadOnlyList<int> UdpPorts, string Why);

/// <summary>Works out who can reach what: the listeners, the firewall's verdict on each, and who is connected now.</summary>
/// <remarks>
/// The verdict reads the rules the way the firewall applies them, for the
/// networks this PC is on now: a block rule that matches wins; else an allow
/// rule that matches lets it in; else the profile's default for inbound
/// traffic decides. Rules for a Store app's package apply inside that app's
/// sandbox only and are left out, as are rules with a limit only the
/// registry holds, such as Wi-Fi Direct's. Ports, programs, protocols and services are compared;
/// interfaces and edge traversal are not, so a verdict is a good reading of
/// the rules rather than a promise.
/// </remarks>
public static class Exposure
{
    /// <summary>The servers the Firewall overview names, whether they listen or not.</summary>
    public static IReadOnlyList<NotableService> Notable { get; } =
    [
        new("SSH", [22], [], "A remote command line. Fine if you use it to reach this PC; if you do not, it is a door to close."),
        new("Remote Desktop", [3389], [3389], "The whole desktop over the network, and one of the most attacked doors into Windows."),
        new("File sharing (SMB)", [445, 139], [], "Shared folders and printers. Normal at home and work; on a public network nobody needs it."),
        new("PowerShell remoting (WinRM)", [5985, 5986], [], "Runs commands on this PC from another one. Usually only managed PCs need it."),
        new("Telnet", [23], [], "A remote command line that sends everything, passwords included, unencrypted."),
        new("FTP", [21], [], "File transfer that usually sends passwords unencrypted."),
        new("VNC", [5900, 5901], [], "Remote screen control, often with a weak or no password."),
        new("Web server", [80, 443, 8080, 8000, 8443], [], "A website or web app served from this PC, often a development server."),
        new("Database", [1433, 3306, 5432, 27017, 6379, 9200], [], "SQL Server, MySQL, PostgreSQL, MongoDB, Redis or Elasticsearch, which hold data and should rarely face a network."),
        new("Docker API", [2375], [], "Unencrypted control of Docker, which means control of this PC, for anyone who reaches it."),
    ];

    /// <summary>Every program waiting for connections, one entry per protocol, port and program.</summary>
    /// <remarks>
    /// UDP sockets on the dynamic range (49152 and up) are left out: they are
    /// the replies to a program's own queries, not servers.
    /// </remarks>
    public static IReadOnlyList<Listener> Listeners(NetworkSnapshot snapshot) =>
    [
        .. snapshot.Endpoints
            .Where(e => e.IsListening && !(e.Protocol == NetProtocol.Udp && e.LocalPort >= 49152))
            .GroupBy(e => (e.Protocol, e.LocalPort, e.ProcessId))
            .Select(g =>
            {
                var kinds = g.Select(e => Network.Addresses.KindOf(e.LocalAddress)).ToList();
                var binding = kinds.Contains(AddressKind.Any) ? Binding.AllAddresses
                    : kinds.All(k => k == AddressKind.Loopback) ? Binding.ThisPcOnly
                    : Binding.SomeAddresses;

                return new Listener(
                    g.Key.Protocol,
                    g.Key.LocalPort,
                    snapshot.ProcessOf(g.First()),
                    binding,
                    string.Join(", ", g.Select(e => e.LocalAddress.ToString()).Distinct()));
            })
            .OrderBy(l => l.Port)
            .ThenBy(l => l.Protocol),
    ];

    /// <summary>Whether the firewall lets connections reach a listener from the networks this PC is on now.</summary>
    /// <param name="listener">The listener.</param>
    /// <param name="rules">Every firewall rule.</param>
    /// <param name="state">The firewall's state.</param>
    /// <param name="expand">Expands %SystemRoot% and the like in rule program paths.</param>
    public static Verdict VerdictFor(Listener listener, IReadOnlyList<FirewallRule> rules, FirewallState state, Func<string, string> expand)
    {
        if (listener.Binding == Binding.ThisPcOnly)
        {
            return new Verdict(Reach.ThisPcOnly, "It listens on this PC only, so nothing on the network can connect.", string.Empty);
        }

        var current = state.Current == FirewallProfiles.None ? FirewallProfiles.All : state.Current;

        if ((current & ~state.On) != FirewallProfiles.None)
        {
            return new Verdict(Reach.FirewallOff, "The firewall is off for this network, so nothing stops a connection.", "anyone on this network");
        }

        var matching = rules
            .Where(r => r.Enabled
                        && r.Direction == FirewallDirection.In
                        && !r.IsForAppPackage
                        && r.HiddenLimit.Length == 0
                        && (r.Profiles & current) != FirewallProfiles.None
                        && ProtocolMatches(r.Protocol, listener.Protocol)
                        && PortMatches(r.LocalPorts, listener.Port)
                        && ProgramMatches(r.Program, listener.Process, expand)
                        && ServiceMatches(r.Service, listener.Process))
            .ToList();

        if (matching.FirstOrDefault(r => r.Action == FirewallAction.Block) is { } block)
        {
            return new Verdict(Reach.Blocked, $"Blocked by the rule \"{block.Name}\".", string.Empty);
        }

        if (matching.FirstOrDefault(r => r.Action == FirewallAction.Allow) is { } allow)
        {
            return new Verdict(Reach.Reachable, $"Let in by the rule \"{allow.Name}\".", WhoCanReach(allow.RemoteAddresses));
        }

        return (state.InboundBlockedByDefault & current) == current
            ? new Verdict(Reach.Blocked, "No rule lets it in, and the firewall blocks what no rule allows.", string.Empty)
            : new Verdict(Reach.Reachable, "No rule mentions it, and this network lets inbound connections in by default.", "anyone on this network");
    }

    /// <summary>The listeners of a notable service.</summary>
    public static IReadOnlyList<Listener> Of(NotableService service, IReadOnlyList<Listener> listeners) =>
    [
        .. listeners.Where(l => l.Protocol == NetProtocol.Tcp ? service.TcpPorts.Contains(l.Port) : service.UdpPorts.Contains(l.Port)),
    ];

    /// <summary>The programs connected to internet addresses now, with how many connections each.</summary>
    public static IReadOnlyList<(NetProcess Process, int Connections)> OnlineNow(NetworkSnapshot snapshot) =>
    [
        .. snapshot.Endpoints
            .Where(e => e.Protocol == NetProtocol.Tcp && e.State == TcpState.Established && e.RemoteKind == AddressKind.Internet)
            .GroupBy(e => e.ProcessId)
            .Select(g => (snapshot.ProcessOf(g.First()), g.Count()))
            .OrderByDescending(p => p.Item2)
            .ThenBy(p => p.Item1.Name, StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Connections other devices have made to this PC's servers, now.</summary>
    public static IReadOnlyList<NetEndpoint> IncomingNow(NetworkSnapshot snapshot)
    {
        var listening = snapshot.Endpoints
            .Where(e => e.Protocol == NetProtocol.Tcp && e.State == TcpState.Listen)
            .Select(e => (e.LocalPort, e.ProcessId))
            .ToHashSet();

        return
        [
            .. snapshot.Endpoints.Where(e => e.Protocol == NetProtocol.Tcp
                                             && e.State == TcpState.Established
                                             && e.RemoteKind is AddressKind.Local or AddressKind.Internet
                                             && listening.Contains((e.LocalPort, e.ProcessId))),
        ];
    }

    /// <summary>Who a rule's remote addresses let in, in words.</summary>
    public static string WhoCanReach(string remoteAddresses) => remoteAddresses.Trim() switch
    {
        "" or "*" => "anyone who can reach this PC",
        var text when text.Contains("LocalSubnet", StringComparison.OrdinalIgnoreCase) && !text.Contains(',') => "devices on your local network",
        var text => $"these addresses only: {text}",
    };

    /// <summary>Whether a rule's local ports include a port: numbers, ranges, "*" and the RPC keywords.</summary>
    public static bool PortMatches(string ports, int port)
    {
        if (string.IsNullOrWhiteSpace(ports) || ports.Trim() == "*")
        {
            return true;
        }

        foreach (var raw in ports.Split(','))
        {
            var part = raw.Trim();

            if (part.Equals("RPC-EPMap", StringComparison.OrdinalIgnoreCase) && port == 135)
            {
                return true;
            }

            if (part.Equals("RPC", StringComparison.OrdinalIgnoreCase) && port >= 49152)
            {
                return true;
            }

            var dash = part.IndexOf('-');

            if (dash > 0
                && int.TryParse(part[..dash], NumberStyles.None, CultureInfo.InvariantCulture, out var low)
                && int.TryParse(part[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var high)
                && port >= low && port <= high)
            {
                return true;
            }

            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var single) && single == port)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ProtocolMatches(int ruleProtocol, NetProtocol protocol) =>
        ruleProtocol == FirewallRules.AnyProtocol
        || (protocol == NetProtocol.Tcp ? ruleProtocol == FirewallRules.Tcp : ruleProtocol == FirewallRules.Udp);

    private static bool ProgramMatches(string ruleProgram, NetProcess process, Func<string, string> expand)
    {
        if (string.IsNullOrWhiteSpace(ruleProgram) || ruleProgram == "*")
        {
            return true;
        }

        // The kernel's own listeners, such as file sharing, belong to "System".
        if (ruleProgram.Equals("System", StringComparison.OrdinalIgnoreCase))
        {
            return process.Id == 4;
        }

        var path = expand(ruleProgram);

        return process.Path is { } actual
            ? string.Equals(path, actual, StringComparison.OrdinalIgnoreCase)
            : string.Equals(Path.GetFileName(path), process.Name, StringComparison.OrdinalIgnoreCase);
    }

    private static bool ServiceMatches(string ruleService, NetProcess process) =>
        string.IsNullOrWhiteSpace(ruleService)
        || ruleService == "*"
        || process.Services.Contains(ruleService, StringComparer.OrdinalIgnoreCase);
}
