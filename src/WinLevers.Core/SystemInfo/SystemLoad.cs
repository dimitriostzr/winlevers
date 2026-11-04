namespace WinLevers.Core.SystemInfo;

/// <summary>How busy the PC is at one moment.</summary>
/// <param name="CpuPercent">Processor use across every core since the previous sample, 0 to 100.</param>
/// <param name="MemoryUsedBytes">Physical memory in use.</param>
/// <param name="MemoryTotalBytes">Physical memory Windows can use.</param>
/// <param name="ReceivedBitsPerSecond">Network traffic in, across every adapter that is up, since the previous sample.</param>
/// <param name="SentBitsPerSecond">Network traffic out, likewise.</param>
public sealed record LoadSample(double CpuPercent, long MemoryUsedBytes, long MemoryTotalBytes, long ReceivedBitsPerSecond, long SentBitsPerSecond)
{
    /// <summary>Memory in use, 0 to 100.</summary>
    public double MemoryPercent => MemoryTotalBytes <= 0 ? 0 : 100.0 * MemoryUsedBytes / MemoryTotalBytes;
}

/// <summary>One drive's space.</summary>
/// <param name="Name">"C:", with its label when it has one.</param>
/// <param name="FreeBytes">Free space.</param>
/// <param name="TotalBytes">Size.</param>
public sealed record DriveUsage(string Name, long FreeBytes, long TotalBytes)
{
    /// <summary>The share in use, 0 to 1.</summary>
    public double UsedFraction => TotalBytes <= 0 ? 0 : Math.Clamp(1.0 - ((double)FreeBytes / TotalBytes), 0, 1);
}

/// <summary>Samples processor, memory and network use, and reads drive space.</summary>
/// <remarks>Each sample measures since the one before, so the first after creation reads as idle.</remarks>
public interface ISystemLoad
{
    /// <summary>Takes a sample. Never throws.</summary>
    LoadSample Sample();

    /// <summary>Every ready fixed or network drive. Never throws.</summary>
    IReadOnlyList<DriveUsage> Drives();
}
