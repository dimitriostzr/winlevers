using WinLevers.Core.Logs;
using Xunit;

namespace WinLevers.Core.Tests.Logs;

/// <summary>The filter Windows reads with, the ids people type, and the statistics.</summary>
public class LogQueryTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EverythingAndNothingFilteredIsEveryEvent()
    {
        var all = new LogQuery(["System"], [LogLevel.Critical, LogLevel.Error, LogLevel.Warning, LogLevel.Information, LogLevel.Verbose], null, null, [], [], 100);

        Assert.Equal("*", all.XPath());
    }

    [Fact]
    public void LevelsTimesIdsAndSourcesAreAllInTheFilter()
    {
        var query = new LogQuery(["System"], [LogLevel.Error, LogLevel.Critical], Noon.AddDays(-1), Noon, [41, 6008], ["Microsoft-Windows-Kernel-Power", "EventLog"], 100);

        Assert.Equal(
            "*[System[(Level=1 or Level=2) and TimeCreated[@SystemTime>='2026-11-02T12:00:00.000Z'] and TimeCreated[@SystemTime<='2026-11-03T12:00:00.000Z']"
            + " and (EventID=41 or EventID=6008) and Provider[@Name='Microsoft-Windows-Kernel-Power' or @Name='EventLog']]]",
            query.XPath());
    }

    [Fact]
    public void InformationAlsoKeepsLevelZeroWhichSomeProvidersWrite()
    {
        var query = new LogQuery(["Application"], [LogLevel.Information], null, null, [], [], 100);

        Assert.Equal("*[System[(Level=4 or Level=0)]]", query.XPath());
    }

    [Fact]
    public void AQuoteInASourceCannotBreakTheFilter()
    {
        var query = new LogQuery(["System"], [], null, null, [], ["it's"], 100);

        Assert.Equal("*[System[Provider[@Name='its']]]", query.XPath());
    }

    [Theory]
    [InlineData("41, 6008", new[] { 41, 6008 })]
    [InlineData("7000-7002;7031", new[] { 7000, 7001, 7002, 7031 })]
    [InlineData("41 abc -5 6008", new[] { 41, 6008 })]
    [InlineData("", new int[0])]
    public void EventIdsAreReadAsPeopleTypeThem(string text, int[] ids)
    {
        Assert.Equal(ids, LogQuery.ParseIds(text));
    }

    [Fact]
    public void EveryPresetReadsAKnownLogAtSomeLevel()
    {
        Assert.All(LogPreset.Highlights, p =>
        {
            Assert.NotEmpty(p.Logs);
            Assert.NotEmpty(p.Levels);
            Assert.False(string.IsNullOrWhiteSpace(p.Why));
        });
        Assert.Contains(LogPreset.Highlights, p => p.Name == "Unexpected shutdowns" && p.EventIds.Contains(41));
    }

    [Fact]
    public void TheHistogramCountsEventsAndProblemsIntoEqualSlices()
    {
        var entries = new[]
        {
            Entry(Noon.AddMinutes(-50), LogLevel.Error),
            Entry(Noon.AddMinutes(-49), LogLevel.Information),
            Entry(Noon.AddMinutes(-5), LogLevel.Warning),
        };

        var buckets = LogStats.Histogram(entries, Noon.AddHours(-1), Noon, 6);

        Assert.Equal(6, buckets.Count);
        Assert.Equal([0, 2, 0, 0, 0, 1], buckets.Select(b => b.Count));
        Assert.Equal([0, 1, 0, 0, 0, 1], buckets.Select(b => b.Problems));
        Assert.Equal(Noon.AddMinutes(-50), buckets[1].StartUtc);
    }

    [Fact]
    public void TopSourcesAndEventsAreCountedWithTheirShare()
    {
        var entries = new[]
        {
            Entry(Noon, LogLevel.Warning, "DistributedCOM", 10016),
            Entry(Noon, LogLevel.Warning, "DistributedCOM", 10016),
            Entry(Noon, LogLevel.Error, "HAL", 20),
            Entry(Noon, LogLevel.Error, "DistributedCOM", 10010),
        };

        var sources = LogStats.TopSources(entries, 5);
        var events = LogStats.TopEvents(entries, 1);

        Assert.Equal(("DistributedCOM", 3, 0.75), (sources[0].Name, sources[0].Count, sources[0].Share));
        Assert.Equal("DistributedCOM 10016", Assert.Single(events).Name);
        Assert.Equal(2, LogStats.ByLevel(entries)[LogLevel.Error]);
    }

    private static LogEntry Entry(DateTimeOffset at, LogLevel level, string source = "Test", int id = 1) =>
        new("System", source, id, level, at, "message");
}
