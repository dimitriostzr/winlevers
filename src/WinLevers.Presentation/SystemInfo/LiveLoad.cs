using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.SystemInfo;

namespace WinLevers.Presentation.SystemInfo;

/// <summary>One line on a chart: its name, its values oldest first, and which categorical colour it wears.</summary>
/// <param name="Name">What it is, for the legend and the tooltip.</param>
/// <param name="Values">The values, oldest first.</param>
/// <param name="Slot">1 or 2: the first or second categorical colour.</param>
public sealed record ChartSeries(string Name, IReadOnlyList<double> Values, int Slot);

/// <summary>What a line chart draws.</summary>
/// <param name="Series">One or two lines.</param>
/// <param name="Max">The top of the scale.</param>
/// <param name="Format">How a value is written in the tooltip.</param>
/// <param name="SecondsPerPoint">The time between points, for "12 s ago".</param>
public sealed record ChartData(IReadOnlyList<ChartSeries> Series, double Max, Func<double, string> Format, int SecondsPerPoint = 1);

/// <summary>A drive's space as a meter.</summary>
public sealed record DriveMeter(DriveUsage Drive)
{
    /// <summary>The drive's name.</summary>
    public string Name => Drive.Name;

    /// <summary>The share in use, 0 to 100, for the meter.</summary>
    public double UsedPercent => Drive.UsedFraction * 100;

    /// <summary>"85.9 GB free of 254 GB".</summary>
    public string Text => $"{InfoFormat.Bytes(Drive.FreeBytes)} free of {InfoFormat.Bytes(Drive.TotalBytes)}";
}

/// <summary>The last minute of processor, memory and network use, sampled once a second while a page shows it.</summary>
/// <remarks>
/// One instance for the System page and Home, so switching between them keeps
/// the history. Nothing samples while neither is open: the app runs nothing
/// in the background.
/// </remarks>
public sealed partial class LiveLoad(ISystemLoad load) : ObservableObject
{
    /// <summary>How many samples the charts keep.</summary>
    public const int Window = 60;

    private readonly List<double> _cpu = [];
    private readonly List<double> _memory = [];
    private readonly List<double> _down = [];
    private readonly List<double> _up = [];

    /// <summary>Processor use now: "12%".</summary>
    [ObservableProperty]
    public partial string CpuText { get; set; } = "–";

    /// <summary>Memory in use now: "31%".</summary>
    [ObservableProperty]
    public partial string MemoryText { get; set; } = "–";

    /// <summary>"12.3 of 40 GB in use".</summary>
    [ObservableProperty]
    public partial string MemoryDetail { get; set; } = string.Empty;

    /// <summary>Traffic in now.</summary>
    [ObservableProperty]
    public partial string DownText { get; set; } = "–";

    /// <summary>Traffic out now.</summary>
    [ObservableProperty]
    public partial string UpText { get; set; } = "–";

    /// <summary>The processor chart.</summary>
    [ObservableProperty]
    public partial ChartData? CpuChart { get; set; }

    /// <summary>The memory chart.</summary>
    [ObservableProperty]
    public partial ChartData? MemoryChart { get; set; }

    /// <summary>The network chart: in and out.</summary>
    [ObservableProperty]
    public partial ChartData? NetworkChart { get; set; }

    /// <summary>Every drive's space, read when sampling starts.</summary>
    public ObservableCollection<DriveMeter> Drives { get; } = [];

    /// <summary>Reads drive space and takes a first sample, so the next one measures a real second.</summary>
    public void Start()
    {
        Drives.Clear();

        foreach (var drive in load.Drives())
        {
            Drives.Add(new DriveMeter(drive));
        }

        if (_cpu.Count == 0)
        {
            load.Sample();
        }
    }

    /// <summary>Takes a sample and moves the charts on.</summary>
    public void Tick()
    {
        var sample = load.Sample();

        Push(_cpu, sample.CpuPercent);
        Push(_memory, sample.MemoryPercent);
        Push(_down, sample.ReceivedBitsPerSecond);
        Push(_up, sample.SentBitsPerSecond);

        CpuText = Percent(sample.CpuPercent);
        MemoryText = Percent(sample.MemoryPercent);
        MemoryDetail = $"{InfoFormat.Bytes(sample.MemoryUsedBytes)} of {InfoFormat.Bytes(sample.MemoryTotalBytes)} in use";
        DownText = Rate(sample.ReceivedBitsPerSecond);
        UpText = Rate(sample.SentBitsPerSecond);

        CpuChart = new ChartData([new ChartSeries("Processor", [.. _cpu], 1)], 100, Percent);
        MemoryChart = new ChartData([new ChartSeries("Memory in use", [.. _memory], 1)], 100, Percent);

        // The scale follows the busiest moment in view, with headroom, so a
        // quiet minute still shows its shape.
        var top = Math.Max(1_000, Math.Max(_down.DefaultIfEmpty().Max(), _up.DefaultIfEmpty().Max()) * 1.2);
        NetworkChart = new ChartData([new ChartSeries("In", [.. _down], 1), new ChartSeries("Out", [.. _up], 2)], top, v => Rate((long)v));
    }

    /// <summary>"12%".</summary>
    public static string Percent(double value) => $"{Math.Round(value):0}%";

    /// <summary>"1.2 Mbps", "0 bps".</summary>
    public static string Rate(long bitsPerSecond) => bitsPerSecond <= 0 ? "0 bps" : InfoFormat.Speed(bitsPerSecond).Replace("Kbps", "kbps", StringComparison.Ordinal);

    private static void Push(List<double> values, double value)
    {
        values.Add(value);

        if (values.Count > Window)
        {
            values.RemoveAt(0);
        }
    }
}
