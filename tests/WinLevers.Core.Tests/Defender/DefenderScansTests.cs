using WinLevers.Core.Defender;
using Xunit;

namespace WinLevers.Core.Tests.Defender;

/// <summary>Finding a scan that is still running from Defender's log.</summary>
public class DefenderScansTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 16, 30, 0, TimeSpan.Zero);

    private static DefenderEvent Event(int id, int minutesAgo, string kind = "Full Scan") =>
        new(Now.AddMinutes(-minutesAgo), id, "Scan", "x", $"Microsoft Defender Antivirus scan has started.\n\tScan Type: Antimalware\n\tScan Parameters: {kind}\n");

    [Fact]
    public void AStartWithNoEndSinceIsStillRunning()
    {
        var running = DefenderScans.Running([Event(1001, 40, "Quick Scan"), Event(1000, 38), Event(1000, 41, "Quick Scan")], Now);

        Assert.NotNull(running);
        Assert.Equal("Full Scan", DefenderScans.Kind(running!));
    }

    [Theory]
    [InlineData(1001)]
    [InlineData(1002)]
    [InlineData(1005)]
    public void AFinishStopOrFailureEndsIt(int end) =>
        Assert.Null(DefenderScans.Running([Event(1000, 38), Event(end, 5)], Now));

    [Fact]
    public void AStartBeforeTheLastBootWasCutOffByTheRestart() =>
        Assert.Null(DefenderScans.Running([Event(1000, 38)], Now, booted: Now.AddMinutes(-10)));

    [Fact]
    public void AStartOlderThanADayWasInterrupted() =>
        Assert.Null(DefenderScans.Running([Event(1000, 60 * 30)], Now));
}
