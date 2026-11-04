using WinLevers.Core.SystemInfo;
using WinLevers.Presentation.SystemInfo;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The last minute of load: what the charts and the numbers above them show.</summary>
public class LiveLoadTests
{
    [Fact]
    public void EachTickMovesTheChartsOnAndKeepsOneMinute()
    {
        var live = new LiveLoad(new Steady());
        live.Start();

        for (var i = 0; i < LiveLoad.Window + 5; i++)
        {
            live.Tick();
        }

        Assert.Equal(LiveLoad.Window, live.CpuChart!.Series[0].Values.Count);
        Assert.Equal(100, live.CpuChart.Max);
        Assert.Equal("25%", live.CpuText);
        Assert.Equal("50%", live.MemoryText);
        Assert.Equal("8 GB of 16 GB in use", live.MemoryDetail);
        Assert.Equal(["In", "Out"], live.NetworkChart!.Series.Select(s => s.Name));
        Assert.True(live.NetworkChart.Max >= 2_000_000);
    }

    [Fact]
    public void DrivesAreReadWhenSamplingStarts()
    {
        var live = new LiveLoad(new Steady());
        live.Start();

        var c = Assert.Single(live.Drives);
        Assert.Equal(75, c.UsedPercent, 3);
        Assert.Equal("64 GB free of 256 GB", c.Text);
    }

    private sealed class Steady : ISystemLoad
    {
        private const long Gb = 1024L * 1024 * 1024;

        public LoadSample Sample() => new(25, 8 * Gb, 16 * Gb, 2_000_000, 500_000);

        public IReadOnlyList<DriveUsage> Drives() => [new DriveUsage("C:", 64 * Gb, 256 * Gb)];
    }
}
