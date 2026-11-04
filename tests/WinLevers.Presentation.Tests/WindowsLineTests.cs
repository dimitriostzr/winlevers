using WinLevers.Core.Updates;
using WinLevers.Presentation.Updates;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Updates page's line about Windows itself, said even when nothing is waiting.</summary>
public class WindowsLineTests
{
    private static readonly WindowsUpdateStatus Pc = new("Windows 11 Pro", "24H2", "26100.2314", new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero), false);

    [Fact]
    public void NothingWaitingIsSaidOutright() =>
        Assert.Equal("Windows 11 Pro 24H2, build 26100.2314. Windows Update, checked just now: nothing waiting. Last installed 2026-11-01.",
            UpdatesViewModel.DescribeWindows(Pc, new UpdateScan([])));

    [Fact]
    public void WaitingUpdatesAreCountedWithTheOptionalOnes()
    {
        var scan = new UpdateScan(
        [
            new PendingUpdate(UpdateKind.Windows, "a", "Cumulative update", null, "KB1", "Windows Update"),
            new PendingUpdate(UpdateKind.Windows, "b", "Driver", null, "KB2", "Windows Update") { IsOptional = true },
        ]);

        Assert.Contains("2 updates waiting, 1 of them optional.", UpdatesViewModel.DescribeWindows(Pc, scan));
    }

    [Fact]
    public void APendingRestartAndAFailedCheckAreBothSaid()
    {
        var text = UpdatesViewModel.DescribeWindows(Pc with { RestartPending = true }, UpdateScan.Failed("offline"));

        Assert.Contains("Windows Update could not be checked.", text);
        Assert.Contains("A restart is needed", text);
    }
}
