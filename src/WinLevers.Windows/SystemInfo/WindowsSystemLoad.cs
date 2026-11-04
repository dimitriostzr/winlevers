using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using WinLevers.Core.SystemInfo;

namespace WinLevers.Windows.SystemInfo;

/// <summary>Processor time from GetSystemTimes, memory from GlobalMemoryStatusEx, traffic from the adapters' byte counters.</summary>
/// <remarks>Cheap enough to call every second: no WMI, no performance counters.</remarks>
public sealed partial class WindowsSystemLoad : ISystemLoad
{
    private long _idle;
    private long _busy;
    private long _received;
    private long _sent;
    private readonly Stopwatch _clock = new();

    /// <inheritdoc/>
    public LoadSample Sample()
    {
        var cpu = 0.0;

        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            // Kernel time includes idle time.
            var busy = kernel + user - idle;
            var idleDelta = idle - _idle;
            var busyDelta = busy - _busy;

            if (_busy != 0 && idleDelta + busyDelta > 0)
            {
                cpu = Math.Clamp(100.0 * busyDelta / (idleDelta + busyDelta), 0, 100);
            }

            _idle = idle;
            _busy = busy;
        }

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        var (used, total) = GlobalMemoryStatusEx(ref memory)
            ? ((long)(memory.TotalPhys - memory.AvailPhys), (long)memory.TotalPhys)
            : (0L, 0L);

        var (received, sent) = Traffic();
        var seconds = _clock.Elapsed.TotalSeconds;
        long inbound = 0, outbound = 0;

        if (_clock.IsRunning && seconds > 0.2)
        {
            inbound = (long)(Math.Max(0, received - _received) * 8 / seconds);
            outbound = (long)(Math.Max(0, sent - _sent) * 8 / seconds);
        }

        _received = received;
        _sent = sent;
        _clock.Restart();

        return new LoadSample(cpu, used, total, inbound, outbound);
    }

    /// <inheritdoc/>
    public IReadOnlyList<DriveUsage> Drives()
    {
        try
        {
            return
            [
                .. DriveInfo.GetDrives()
                    .Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Network or DriveType.Removable)
                    .Select(d => new DriveUsage(
                        d.Name.TrimEnd('\\') + (d.VolumeLabel is { Length: > 0 } label ? $" ({label})" : string.Empty),
                        d.AvailableFreeSpace,
                        d.TotalSize)),
            ];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static (long Received, long Sent) Traffic()
    {
        long received = 0, sent = 0;

        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var stats = adapter.GetIPStatistics();
                received += stats.BytesReceived;
                sent += stats.BytesSent;
            }
        }
        catch (NetworkInformationException)
        {
            // No traffic figure this time; the next sample measures from here.
        }

        return (received, sent);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out long idle, out long kernel, out long user);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }
}
