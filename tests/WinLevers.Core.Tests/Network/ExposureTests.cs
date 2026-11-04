using System.Net;
using WinLevers.Core.Firewall;
using WinLevers.Core.Network;
using Xunit;

namespace WinLevers.Core.Tests.Network;

/// <summary>Address kinds, listeners, and whether the firewall lets other devices reach them.</summary>
public class ExposureTests
{
    private static readonly NetProcess Sshd = new(1200, "sshd.exe", @"C:\Windows\System32\OpenSSH\sshd.exe", ["sshd"]);
    private static readonly NetProcess Kernel = new(4, "System", null, []);
    private static readonly FirewallState Private = new(FirewallProfiles.All, FirewallProfiles.Private);

    [Theory]
    [InlineData("10.1.2.3", AddressKind.Local)]
    [InlineData("172.20.0.1", AddressKind.Local)]
    [InlineData("172.40.0.1", AddressKind.Internet)]
    [InlineData("192.168.1.5", AddressKind.Local)]
    [InlineData("169.254.10.10", AddressKind.Local)]
    [InlineData("100.70.0.1", AddressKind.Local)]
    [InlineData("8.8.8.8", AddressKind.Internet)]
    [InlineData("127.0.0.1", AddressKind.Loopback)]
    [InlineData("0.0.0.0", AddressKind.Any)]
    [InlineData("224.0.0.251", AddressKind.Multicast)]
    [InlineData("::1", AddressKind.Loopback)]
    [InlineData("::", AddressKind.Any)]
    [InlineData("fe80::1", AddressKind.Local)]
    [InlineData("fd12::1", AddressKind.Local)]
    [InlineData("2606:4700::1111", AddressKind.Internet)]
    [InlineData("::ffff:192.168.1.5", AddressKind.Local)]
    public void AddressesAreSortedByWhoCanBeThere(string address, AddressKind kind)
    {
        Assert.Equal(kind, Addresses.KindOf(IPAddress.Parse(address)));
    }

    [Fact]
    public void ListenersAreOnePerPortAndProgramAndSkipReplySockets()
    {
        var snapshot = Snapshot(
            Listen("0.0.0.0", 22, Sshd), Listen("::", 22, Sshd),
            Listen("127.0.0.1", 5000, Sshd),
            Udp("0.0.0.0", 5353, Kernel), Udp("0.0.0.0", 61000, Kernel));

        var listeners = Exposure.Listeners(snapshot);

        Assert.Equal([22, 5000, 5353], listeners.Select(l => l.Port));
        Assert.Equal(Binding.AllAddresses, listeners[0].Binding);
        Assert.Equal(Binding.ThisPcOnly, listeners[1].Binding);
    }

    [Fact]
    public void AListenerOnThisPcOnlyCannotBeReached()
    {
        var verdict = Verdict(new Listener(NetProtocol.Tcp, 5000, Sshd, Binding.ThisPcOnly, "127.0.0.1"), [AllowAll()]);

        Assert.Equal(Reach.ThisPcOnly, verdict.Reach);
    }

    [Fact]
    public void AnAllowRuleForTheProgramLetsItInFromWhoItSays()
    {
        var rule = AllowAll() with { Program = @"%SystemRoot%\System32\OpenSSH\sshd.exe", LocalPorts = "22", RemoteAddresses = "LocalSubnet" };

        var verdict = Verdict(Ssh(), [rule]);

        Assert.Equal(Reach.Reachable, verdict.Reach);
        Assert.Equal("devices on your local network", verdict.Who);
        Assert.Equal("Let in by the rule \"Allow everything in\".", verdict.Reason);
    }

    [Fact]
    public void ABlockRuleWinsOverAnAllowRule()
    {
        var block = AllowAll() with { Name = "No SSH", Action = FirewallAction.Block, LocalPorts = "22" };

        var verdict = Verdict(Ssh(), [AllowAll(), block]);

        Assert.Equal(Reach.Blocked, verdict.Reach);
        Assert.Contains("No SSH", verdict.Reason);
    }

    [Fact]
    public void WithoutARuleTheNetworksDefaultDecides()
    {
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), []).Reach);
        Assert.Equal(Reach.Reachable, Exposure.VerdictFor(Ssh(), [], Private with { InboundBlockedByDefault = FirewallProfiles.Domain }, s => s).Reach);
    }

    [Fact]
    public void AFirewallOffForThisNetworkLetsEverythingIn()
    {
        var verdict = Exposure.VerdictFor(Ssh(), [], new FirewallState(FirewallProfiles.Domain, FirewallProfiles.Private), s => s);

        Assert.Equal(Reach.FirewallOff, verdict.Reach);
    }

    [Fact]
    public void RulesThatDoNotApplyHereAreLeftOut()
    {
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { Enabled = false }]).Reach);
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { Profiles = FirewallProfiles.Public }]).Reach);
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { Direction = FirewallDirection.Out }]).Reach);
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { Protocol = FirewallRules.Udp }]).Reach);
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { LocalPorts = "80,443" }]).Reach);
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { Program = @"C:\Other\app.exe" }]).Reach);
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { Service = "TermService" }]).Reach);
    }

    [Fact]
    public void StoreAppAndWiFiDirectRulesDoNotLetDesktopProgramsIn()
    {
        Assert.Equal(Reach.Blocked, Verdict(Ssh(), [AllowAll() with { IsForAppPackage = true }]).Reach);

        var smb = new Listener(NetProtocol.Tcp, 445, Kernel, Binding.AllAddresses, "0.0.0.0");
        var wfd = AllowAll() with { Name = "WFD Driver-only (TCP-In)", Program = "System", HiddenLimit = "Wi-Fi Direct connections only" };

        Assert.Equal(Reach.Blocked, Verdict(smb, [wfd]).Reach);
        Assert.Equal(Reach.Reachable, Verdict(smb, [wfd with { HiddenLimit = string.Empty }]).Reach);
    }

    [Theory]
    [InlineData("*", 22, true)]
    [InlineData("", 22, true)]
    [InlineData("22", 22, true)]
    [InlineData("21,22,23", 22, true)]
    [InlineData("5000-5010", 5005, true)]
    [InlineData("5000-5010", 5011, false)]
    [InlineData("RPC-EPMap", 135, true)]
    [InlineData("RPC", 49670, true)]
    [InlineData("RPC", 445, false)]
    [InlineData("IPHTTPSIn", 443, false)]
    public void LocalPortsAreReadAsTheFirewallWritesThem(string ports, int port, bool matches)
    {
        Assert.Equal(matches, Exposure.PortMatches(ports, port));
    }

    [Fact]
    public void OnlineAndIncomingAreToldApart()
    {
        var browser = new NetProcess(500, "msedge.exe", null, []);
        var snapshot = Snapshot(
            Listen("0.0.0.0", 22, Sshd),
            new NetEndpoint(NetProtocol.Tcp, IPAddress.Parse("192.168.1.10"), 22, IPAddress.Parse("192.168.1.20"), 50000, TcpState.Established, Sshd.Id),
            new NetEndpoint(NetProtocol.Tcp, IPAddress.Parse("192.168.1.10"), 51000, IPAddress.Parse("142.250.1.1"), 443, TcpState.Established, browser.Id),
            new NetEndpoint(NetProtocol.Tcp, IPAddress.Parse("192.168.1.10"), 51001, IPAddress.Parse("142.250.1.2"), 443, TcpState.Established, browser.Id),
            new NetEndpoint(NetProtocol.Tcp, IPAddress.Parse("127.0.0.1"), 51002, IPAddress.Parse("127.0.0.1"), 22, TcpState.Established, browser.Id));

        var online = Assert.Single(Exposure.OnlineNow(snapshot));
        Assert.Equal(("msedge.exe", 2), (online.Process.Name, online.Connections));

        var incoming = Assert.Single(Exposure.IncomingNow(snapshot));
        Assert.Equal(IPAddress.Parse("192.168.1.20"), incoming.RemoteAddress);
    }

    [Fact]
    public void NotableServicesFindTheirListeners()
    {
        var ssh = Exposure.Notable.Single(s => s.Name == "SSH");

        Assert.Single(Exposure.Of(ssh, [Ssh(), new Listener(NetProtocol.Tcp, 80, Sshd, Binding.AllAddresses, "0.0.0.0")]));
    }

    private static Verdict Verdict(Listener listener, IReadOnlyList<FirewallRule> rules) =>
        Exposure.VerdictFor(listener, rules, Private, s => s.Replace("%SystemRoot%", @"C:\Windows", StringComparison.OrdinalIgnoreCase));

    private static Listener Ssh() => new(NetProtocol.Tcp, 22, Sshd, Binding.AllAddresses, "0.0.0.0");

    private static FirewallRule AllowAll() =>
        new(FirewallRules.Key("allow"), "Allow everything in", "Test", FirewallDirection.In, FirewallAction.Allow, true,
            FirewallProfiles.All, string.Empty, string.Empty, FirewallRules.AnyProtocol, string.Empty, string.Empty, "*");

    private static NetworkSnapshot Snapshot(params (NetEndpoint Endpoint, NetProcess Process)[] items) =>
        new([.. items.Select(i => i.Endpoint)], items.Select(i => i.Process).DistinctBy(p => p.Id).ToDictionary(p => p.Id), DateTimeOffset.UtcNow);

    private static NetworkSnapshot Snapshot(params NetEndpoint[] endpoints) =>
        new(endpoints, new Dictionary<int, NetProcess> { [Sshd.Id] = Sshd, [Kernel.Id] = Kernel, [500] = new(500, "msedge.exe", null, []) }, DateTimeOffset.UtcNow);

    private static NetEndpoint Listen(string address, int port, NetProcess process) =>
        new(NetProtocol.Tcp, IPAddress.Parse(address), port, null, 0, TcpState.Listen, process.Id);

    private static NetEndpoint Udp(string address, int port, NetProcess process) =>
        new(NetProtocol.Udp, IPAddress.Parse(address), port, null, 0, TcpState.None, process.Id);
}
