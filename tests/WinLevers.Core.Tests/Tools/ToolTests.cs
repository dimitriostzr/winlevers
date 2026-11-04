using WinLevers.Core.Tools;
using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Tools;

/// <summary>What the administrator helper accepts from the small tools, and the hosts file and DNS formats.</summary>
public class ToolTests
{
    [Theory]
    [InlineData("update-cache", null)]
    [InlineData("windows-temp", null)]
    [InlineData("user-temp", "not a cleanup")]
    [InlineData(@"C:\Windows\System32", "not a cleanup")]
    public void TheHelperCleansOnlyTheSystemCategoriesByName(string key, string? refusal)
    {
        var reason = UpdateRun.Refusal(AdminJob.Cleanup(key, "x"));
        Assert.True(refusal is null ? reason is null : reason!.Contains(refusal, StringComparison.Ordinal), reason);
    }

    [Fact]
    public void DnsJobsCarryAddressesThatParseAndNothingElse()
    {
        Assert.Null(UpdateRun.Refusal(AdminJob.Dns(4, "Ethernet", new DnsServers(false, ["1.1.1.1", "1.0.0.1"], ["2606:4700:4700::1111"]))));
        Assert.Null(UpdateRun.Refusal(AdminJob.Dns(4, "Ethernet", DnsServers.Dhcp)));
        Assert.NotNull(UpdateRun.Refusal(AdminJob.Dns(4, "Ethernet", DnsServers.Dhcp) with { Payload = "v4=1.1.1.1 & calc;v6=" }));
        Assert.NotNull(UpdateRun.Refusal(AdminJob.Dns(4, "Ethernet", DnsServers.Dhcp) with { Id = "4; calc" }));
        Assert.NotNull(UpdateRun.Refusal(AdminJob.Dns(4, "Ethernet", DnsServers.Dhcp) with { Payload = "v4=::1;v6=" }));
    }

    [Fact]
    public void DnsServersRoundTrip()
    {
        var servers = new DnsServers(false, ["9.9.9.9", "149.112.112.112"], ["2620:fe::fe"]);

        Assert.Equal(servers.Encode(), DnsServers.Decode(servers.Encode())!.Encode());
        Assert.Same(DnsServers.Dhcp, DnsServers.Decode("dhcp"));
        Assert.Null(DnsServers.Decode("v4=1.1.1.1,1.1.1.2,1.1.1.3,1.1.1.4,1.1.1.5;v6="));
    }

    [Fact]
    public void AHostsFileIsReadAndWrittenBackUnchanged()
    {
        const string text = "# Copyright (c) Microsoft\r\n#\r\n#\t102.54.94.97\trhino.acme.com\r\n\r\n127.0.0.1 localhost # loopback\r\n0.0.0.0 ads.example.com tracker.example.com\r\n";
        var lines = HostsFile.Parse(text);

        Assert.Equal(text, HostsFile.Write(lines));
        Assert.Equal(3, lines.Count(l => l.IsEntry));
        Assert.False(lines.Single(l => l.Names.Contains("rhino.acme.com")).Enabled);
        Assert.Equal("loopback", lines.Single(l => l.Names.Contains("localhost")).Comment);
        Assert.True(lines.Single(l => l.Names.Contains("ads.example.com")).Blocks);
    }

    [Fact]
    public void APackageIsAddedBetweenMarkersAndRemovedCleanly()
    {
        var original = HostsFile.Parse("127.0.0.1 localhost\r\n");
        var package = HostsFile.Packages[0];

        var added = HostsFile.Add(original, package);
        Assert.Equal(package.Names.Count, added.Count(l => l.IsEntry && l.Package == package.Name));
        Assert.Same(added, HostsFile.Add(added, package));

        var reread = HostsFile.Parse(HostsFile.Write(added));
        Assert.Equal(package.Names.Count, reread.Count(l => l.IsEntry && l.Package == package.Name));

        Assert.Equal(HostsFile.Write(original), HostsFile.Write(HostsFile.Remove(reread, package.Name)));
    }

    [Fact]
    public void AnAddressWhereANameBelongsHasNoEffect()
    {
        var lines = HostsFile.Parse("0.0.0.0 34.215.42.13\n0.0.0.0 adobestats.io\n");

        Assert.True(lines[0].HasNoEffect);
        Assert.False(lines[1].HasNoEffect);
    }

    [Fact]
    public void BlockListsKeepOnlyTheirBlockingNames() =>
        Assert.Equal(["ads.example.com", "x.example.com"], HostsFile.NamesIn("127.0.0.1 localhost\n0.0.0.0 ads.example.com\n0.0.0.0 x.example.com\n# 0.0.0.0 off.example.com\n10.0.0.1 redirect.example.com"));

    [Theory]
    [InlineData("0.0.0.0 practivate.adobe.", true)]
    [InlineData("0.0.0.0\t.psf", true)]
    [InlineData("::1 localhost", true)]
    [InlineData("<script>", false)]
    [InlineData("0.0.0.0 bad name!", false)]
    [InlineData("not-an-ip example.com", false)]
    public void TheHelperWritesOnlyHostsFiles(string line, bool accepted) =>
        Assert.Equal(accepted, AdminJob.HostsProblem(line) is null);

    [Fact]
    public void RestorePointAndWifiJobsArePlainText()
    {
        Assert.Null(UpdateRun.Refusal(AdminJob.CreateRestorePoint("Before changes")));
        Assert.NotNull(UpdateRun.Refusal(AdminJob.CreateRestorePoint(new string('x', 65))));
        Assert.Null(UpdateRun.Refusal(AdminJob.ListRestorePoints()));
        Assert.Null(UpdateRun.Refusal(AdminJob.WifiKey("Home Wi-Fi")));
        Assert.NotNull(UpdateRun.Refusal(AdminJob.WifiForget("bad\nname")));
    }
}
