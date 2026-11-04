using System.Net;
using WinLevers.Core.Network;
using Xunit;

namespace WinLevers.Core.Tests.Network;

/// <summary>Which addresses a scan tries, what a device is guessed to be, and what the tools accept.</summary>
public class LanScanTests
{
    [Fact]
    public void AHomeNetworkIsItsWholeSlashTwentyFour()
    {
        var network = new LanNetwork("Wi-Fi", IPAddress.Parse("192.168.1.37"), 24, IPAddress.Parse("192.168.1.1"));

        Assert.Equal("192.168.1.0/24", network.Range);
        Assert.Equal(254, network.HostCount);
        Assert.Equal("192.168.1.1", network.Hosts().First().ToString());
        Assert.Equal("192.168.1.254", network.Hosts().Last().ToString());
        Assert.Equal(254, network.Hosts().Count());
    }

    [Fact]
    public void AVeryWideSubnetIsScannedAsTheSlashTwentyFourAroundThisPc()
    {
        var network = new LanNetwork("Ethernet", IPAddress.Parse("10.4.200.9"), 16, null);

        Assert.Equal("10.4.200.0/24", network.Range);
        Assert.Equal(254, network.HostCount);
    }

    [Fact]
    public void ASlashTwentyTwoIsScannedWhole() =>
        Assert.Equal(1022, new LanNetwork("Ethernet", IPAddress.Parse("10.0.5.9"), 22, null).Hosts().Count());

    [Theory]
    [InlineData(new[] { 9100 }, false, false, "Printer")]
    [InlineData(new[] { 62078 }, false, false, "iPhone or iPad")]
    [InlineData(new[] { 139, 445 }, false, false, "Windows PC")]
    [InlineData(new[] { 80 }, true, false, "Router")]
    [InlineData(new[] { 22 }, false, false, "Linux, Mac or server")]
    [InlineData(new int[0], false, true, "This PC")]
    public void TheKindIsGuessedFromPortsAndRole(int[] ports, bool gateway, bool self, string kind) =>
        Assert.Equal(kind, new LanDevice(IPAddress.Loopback) { OpenPorts = ports, IsGateway = gateway, IsThisPc = self }.Kind);

    [Fact]
    public void APrivateMacAddressIsRecognisedAndHasNoMaker()
    {
        var phone = new LanDevice(IPAddress.Loopback) { Mac = "86-2F-57-D5-A0-64" };
        var router = new LanDevice(IPAddress.Loopback) { Mac = "00-1C-42-00-00-18" };

        Assert.True(phone.IsRandomMac);
        Assert.Null(phone.Oui);
        Assert.Equal("Phone or laptop (private address)", phone.Kind);
        Assert.False(router.IsRandomMac);
        Assert.Equal("00:1C:42", router.Oui);
    }

    [Theory]
    [InlineData("example.com", 443, "example.com", 443)]
    [InlineData("example.com:8080", 443, "example.com", 8080)]
    [InlineData("[::1]:22", 443, "::1", 22)]
    [InlineData("fe80::1", 443, "fe80::1", 443)]
    public void HostsAndPortsAreReadFromWhatIsTyped(string text, int fallback, string host, int port) =>
        Assert.Equal((host, (int?)port), NetInput.HostAndPort(text, fallback));
}
