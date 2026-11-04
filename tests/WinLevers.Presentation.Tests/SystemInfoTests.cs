using WinLevers.Core.SystemInfo;
using WinLevers.Presentation.SystemInfo;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The System page: highlights, the search, and the one network request.</summary>
public class SystemInfoTests
{
    private static readonly SystemReport Report = new(
    [
        new InfoSection("Computer", "", [new("Name", "PC-1"), new("Model", "Surface Laptop")]),
        new InfoSection("Windows", "", [new("Edition", "Windows 11 Pro"), new("Version", "24H2"), new("Up for", "2 hours, 5 minutes")]),
        new InfoSection("Memory", "", [new("Installed", "16 GB"), new("Speed", "6400 MT/s")]),
        new InfoSection("Network: Wi-Fi", "", [new("IPv4 address", "192.168.1.20"), new("MAC address", "00-1A-7D-DA-71-13")]),
    ], ["Disks: access denied"]);

    [Fact]
    public async Task ItReadsOnceWhenFirstShown()
    {
        var reader = new Counting();
        var page = new SystemInfoViewModel(reader, new Answer("203.0.113.9"));

        await page.ShowAsync();
        await page.ShowAsync();

        Assert.Equal(1, reader.Reads);
        Assert.Equal(4, page.Sections.Count);
        Assert.Contains("Disks: access denied", page.Status);
    }

    [Fact]
    public async Task TheHighlightsAreTheFactsPeopleComeFor()
    {
        var page = new SystemInfoViewModel(new Counting(), new Answer(null));
        await page.ShowAsync();

        Assert.Equal(["Computer", "Windows", "Memory", "Up for", "Local address"], page.Highlights.Select(h => h.Label));
        Assert.Equal("Windows 11 Pro 24H2", page.Highlights[1].Value);
        Assert.Equal("192.168.1.20", page.Highlights[^1].Value);
    }

    [Fact]
    public async Task SearchKeepsMatchingFactsOrWholeSectionsByTitle()
    {
        var page = new SystemInfoViewModel(new Counting(), new Answer(null));
        await page.ShowAsync();

        page.Search = "192.168";
        var only = Assert.Single(page.Sections);
        Assert.Equal("IPv4 address", Assert.Single(only.Items).Label);

        page.Search = "memory";
        Assert.Equal(2, Assert.Single(page.Sections).Items.Count);

        page.Search = string.Empty;
        Assert.Equal(4, page.Sections.Count);
    }

    [Fact]
    public async Task ThePublicAddressIsLookedUpOnlyWhenAsked()
    {
        var lookup = new Answer("203.0.113.9");
        var page = new SystemInfoViewModel(new Counting(), lookup);
        await page.ShowAsync();

        Assert.Equal(0, lookup.Calls);
        Assert.Equal("Not looked up", page.PublicAddress);

        await page.LookUpPublicAddressAsync();

        Assert.Equal(1, lookup.Calls);
        Assert.Equal("203.0.113.9", page.PublicAddress);
        Assert.Contains("Public address: 203.0.113.9", page.AsText());
    }

    [Fact]
    public async Task AFailedLookUpSaysWhy()
    {
        var page = new SystemInfoViewModel(new Counting(), new Answer(null));

        await page.LookUpPublicAddressAsync();

        Assert.Equal("Offline", page.PublicAddress);
    }

    [Fact]
    public async Task TheExportHasARowPerFact()
    {
        var page = new SystemInfoViewModel(new Counting(), new Answer(null));
        await page.ShowAsync();

        var table = page.CsvTable();

        Assert.Equal(9, table.Rows.Count);
        Assert.Equal(["Memory", "Installed", "16 GB"], table.Rows[5]);
        Assert.Equal(4, page.ReportTables().Count);
    }

    [Fact]
    public void HardwareNamesGetASearchButtonAndBuildsSayWhatTheyAre()
    {
        Assert.True(new InfoItemRow(new("Model", "Surface Laptop")).HasSearch);
        Assert.False(new InfoItemRow(new("IPv4 address", "192.168.1.20")).HasSearch);
        Assert.Equal("Windows build 26100.2314", new InfoItemRow(new("Build", "26100.2314")).SearchQuery);
    }

    private sealed class Counting : ISystemInfoReader
    {
        public int Reads { get; private set; }

        public Task<SystemReport> ReadAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult(Report);
        }
    }

    private sealed class Answer(string? address) : IPublicAddress
    {
        public int Calls { get; private set; }

        public Task<(string? Address, string? Problem)> LookUpAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<(string?, string?)>(address is null ? (null, "Offline") : (address, null));
        }
    }
}
