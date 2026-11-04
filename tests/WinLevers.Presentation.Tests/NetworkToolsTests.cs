using System.Net;
using WinLevers.Core.Network;
using WinLevers.Presentation.Network;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The scanner's list and the single-host tools.</summary>
public class NetworkToolsTests
{
    private static readonly LanNetwork Home = new("Wi-Fi", IPAddress.Parse("192.168.1.37"), 24, IPAddress.Parse("192.168.1.1"));

    [Fact]
    public async Task DevicesAreListedInAddressOrderAsTheyAreFound()
    {
        // Built outside xUnit's context, which runs posts out of order; the
        // UI's dispatcher runs them in order, as reports arrive.
        SynchronizationContext.SetSynchronizationContext(null);
        var page = new ScannerViewModel(new FakeLan());
        page.Show();

        await page.ScanAsync();

        Assert.Equal(["192.168.1.1", "192.168.1.9", "192.168.1.37"], page.Devices.Select(d => d.AddressText));
        Assert.Equal("Router", page.Devices[0].Badge);
        Assert.Contains("3 devices on 192.168.1.0/24, 1 of them not answering ping", page.Status);
        Assert.Equal("http://192.168.1.9/", page.Devices[1].WebAddress);
    }

    [Fact]
    public async Task ACheckedPortSaysOpenOrWhyNot()
    {
        var tools = new NetToolsViewModel(new FakeLan()) { Target = "example.com:22" };

        await tools.CheckPortAsync();

        Assert.Equal("Port 22 on example.com", tools.Heading);
        Assert.StartsWith("Open", Assert.Single(tools.Lines));
    }

    [Fact]
    public async Task ALookUpListsEveryAddressAndItsName()
    {
        var tools = new NetToolsViewModel(new FakeLan()) { Target = "example.com" };

        await tools.LookUpAsync();

        Assert.Equal(["IPv4  93.184.215.14  ←  example.com"], tools.Lines);
        Assert.Equal("1 address.", tools.Summary);
    }

    [Fact]
    public async Task ATraceStopsAtTheHost()
    {
        var tools = new NetToolsViewModel(new FakeLan()) { Target = "example.com" };

        await tools.TraceAsync();

        Assert.Equal(3, tools.Lines.Count);
        Assert.Equal("Reached example.com in 3 hops.", tools.Summary);
    }

    private sealed class FakeLan : ILanScanner, INetTools
    {
        public IReadOnlyList<LanNetwork> Networks() => [Home];

        public Task ScanAsync(LanNetwork network, IProgress<LanDevice> found, IProgress<int> tried, CancellationToken cancellationToken)
        {
            found.Report(new LanDevice(IPAddress.Parse("192.168.1.37")) { IsThisPc = true });
            found.Report(new LanDevice(IPAddress.Parse("192.168.1.1")) { IsGateway = true, RoundTripMs = 1, OpenPorts = [53, 80] });
            found.Report(new LanDevice(IPAddress.Parse("192.168.1.9")) { Mac = "00-11-22-33-44-55", OpenPorts = [80] });
            tried.Report(network.HostCount);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<int>> PortsAsync(IPAddress address, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<int>>([80]);

        public Task<(long? Ms, string? Problem, IPAddress? Address)> PingAsync(string host, int ttl, int timeoutMs, CancellationToken cancellationToken) =>
            Task.FromResult<(long?, string?, IPAddress?)>(ttl < 3 ? (5, "hop", IPAddress.Parse($"10.0.0.{ttl}")) : (20, null, IPAddress.Parse("93.184.215.14")));

        public Task<(IReadOnlyList<IPAddress> Addresses, string? Problem)> LookUpAsync(string host, CancellationToken cancellationToken) =>
            Task.FromResult<(IReadOnlyList<IPAddress>, string?)>(([IPAddress.Parse("93.184.215.14")], null));

        public Task<string?> ReverseAsync(IPAddress address, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(address.ToString() == "93.184.215.14" ? "example.com" : null);

        public Task<(bool Open, long Ms, string? Problem)> PortAsync(string host, int port, int timeoutMs, CancellationToken cancellationToken) =>
            Task.FromResult((true, 12L, (string?)null));
    }
}
