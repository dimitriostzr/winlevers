using WinLevers.Core.Defender;
using WinLevers.Presentation.Defender;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Defender area: the headline, the analysis and the log filter.</summary>
public class DefenderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AHealthyPcSaysSoAndListsEveryProtection()
    {
        var page = new DefenderViewModel(new Fake(Healthy), new Clock());
        await page.ShowAsync();

        Assert.Equal("This PC is protected", page.Headline);
        Assert.Equal(StateTone.Positive, page.HeadlineTone);
        Assert.All(page.Protections, p => Assert.True(p.IsOn));
        Assert.Contains("updated 2026-11-03", page.SignaturesText);
    }

    [Fact]
    public async Task RealTimeProtectionOffIsTheHeadline()
    {
        var page = new DefenderViewModel(new Fake(Healthy with { RealTimeProtection = false }), new Clock());
        await page.ShowAsync();

        Assert.Equal("Real-time protection is off", page.Headline);
        Assert.Equal(StateTone.Negative, page.HeadlineTone);
        Assert.Equal("Off", page.Protections.Single(p => p.Name == "Real-time protection").State);
    }

    [Fact]
    public async Task DetectionsAreCountedByCategoryAndSeverityAndByWeekFromTheLog()
    {
        var page = new DefenderViewModel(new Fake(Healthy), new Clock());
        await page.ShowAsync();

        Assert.Equal(("Trojan", 2), (page.ByCategory[0].Name, page.ByCategory[0].Count));
        Assert.Equal("Severe", page.BySeverity[0].Name);
        Assert.Equal(4, page.Weeks.Count);
        Assert.Equal(1.0, page.Weeks[^1].Fraction);
        Assert.Contains("3 in the history · 1 still active", page.DetectionSummary);
    }

    [Fact]
    public async Task TheLogFiltersByKindAndText()
    {
        var page = new DefenderViewModel(new Fake(Healthy), new Clock());
        await page.ShowAsync();

        page.EventKindIndex = 1;
        Assert.All(page.Events, e => Assert.Equal("Scan", e.Kind));

        page.EventKindIndex = 0;
        page.EventSearch = "intelligence";
        Assert.Equal("Security intelligence updated", Assert.Single(page.Events).Title);
    }

    private static DefenderStatus Healthy => new()
    {
        Mode = "Normal", AntivirusEnabled = true, RealTimeProtection = true, BehaviorMonitor = true, DownloadProtection = true,
        NetworkInspection = true, TamperProtection = true, SignatureVersion = "1.463.104.0", SignaturesUpdated = Now.AddHours(-3),
    };

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Fake(DefenderStatus status) : IDefender
    {
        public Task<DefenderStatus?> StatusAsync(CancellationToken cancellationToken = default) => Task.FromResult<DefenderStatus?>(status);

        public Task<(IReadOnlyList<DefenderDetection> Detections, string? Problem)> DetectionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<(IReadOnlyList<DefenderDetection>, string?)>((
            [
                new DefenderDetection { Name = "Trojan:Win32/A", Category = "Trojan", Severity = "Severe", IsActive = true, Detected = Now.AddDays(-1) },
                new DefenderDetection { Name = "Trojan:Win32/B", Category = "Trojan", Severity = "High", Detected = Now.AddDays(-2) },
                new DefenderDetection { Name = "PUA:Win32/C", Category = "Potentially unwanted software", Severity = "Low", Detected = Now.AddDays(-20) },
            ], null));

        public Task<(IReadOnlyList<DefenderEvent> Events, string? Problem)> EventsAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
            Task.FromResult<(IReadOnlyList<DefenderEvent>, string?)>((
            [
                new DefenderEvent(Now.AddDays(-1), 1116, "Detection", "Malware or unwanted software found", "A"),
                new DefenderEvent(Now.AddDays(-2), 1116, "Detection", "Malware or unwanted software found", "B"),
                new DefenderEvent(Now.AddDays(-3), 2000, "Update", "Security intelligence updated", string.Empty),
                new DefenderEvent(Now.AddDays(-4), 1001, "Scan", "Scan finished", string.Empty),
            ], null));

        public Task<(bool Clean, string Summary)> ScanAsync(DefenderScan scan, string? path, IProgress<string> output, CancellationToken cancellationToken) =>
            Task.FromResult((true, "Finished: no threats found."));

        public Task<(bool Ok, string Summary)> UpdateSignaturesAsync(CancellationToken cancellationToken) => Task.FromResult((true, "Up to date."));
    }
}
