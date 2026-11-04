using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WinLevers.Core.Updates;

namespace WinLevers.Windows.Updates;

/// <summary>Follows the processes an update starts, and closes the apps its installer opened.</summary>
/// <remarks>
/// Polls the process list while winget runs, because an installer that
/// starts the app and exits leaves the app's parent id pointing at a process
/// that is gone; it has to be seen while it is alive.
/// </remarks>
public sealed partial class ProcessWatch : IDisposable
{
    private const uint SnapProcess = 0x00000002;
    private static readonly IntPtr InvalidHandle = new(-1);
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(400);

    private readonly int _rootId;
    private readonly DateTimeOffset _since;
    private readonly HashSet<string> _runningBefore;
    private readonly Dictionary<int, ProcessSeen> _tree = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _polling;

    private ProcessWatch(Process root, HashSet<string> runningBefore)
    {
        _rootId = root.Id;
        _since = SafeStart(root) ?? DateTimeOffset.UtcNow;
        _runningBefore = runningBefore;
        _tree[_rootId] = new ProcessSeen(_rootId, 0, "winget.exe", _since);
        _polling = Task.Run(PollAsync);
    }

    /// <summary>The executable names running now, taken before winget starts.</summary>
    public static HashSet<string> RunningNow() =>
        new(Snapshot(withTimes: false).Select(p => p.Name), StringComparer.OrdinalIgnoreCase);

    /// <summary>Starts following winget's descendants.</summary>
    public static ProcessWatch Follow(Process winget, HashSet<string> runningBefore) => new(winget, runningBefore);

    /// <summary>Waits a moment for late launches, then closes what the installer opened; returns their names.</summary>
    public IReadOnlyList<string> CloseLaunched()
    {
        // Installers often start the app as their last act.
        Thread.Sleep(TimeSpan.FromSeconds(3));
        _stop.Cancel();
        _polling.Wait();

        Poll();

        var closed = new List<string>();
        List<ProcessSeen> now;

        lock (_tree)
        {
            now = Related(Snapshot(withTimes: false));
        }

        foreach (var seen in LaunchedProcesses.ToClose(_tree, _rootId, now, _runningBefore))
        {
            if (Close(seen))
            {
                closed.Add(seen.Name);
            }
        }

        return [.. closed.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }

    private async Task PollAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Poll();

            try
            {
                await Task.Delay(PollEvery, _stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Poll()
    {
        var snapshot = Snapshot(withTimes: false);

        lock (_tree)
        {
            LaunchedProcesses.Grow(_tree, Related(snapshot), _since);
        }
    }

    // The processes in the snapshot that descend from the tree, ignoring
    // times, with their start times read: reading every process's would
    // open some three hundred handles a poll for the dozen that matter.
    private List<ProcessSeen> Related(List<ProcessSeen> snapshot)
    {
        var ids = new HashSet<int>(_tree.Keys);
        var related = new List<ProcessSeen>();
        bool added;

        do
        {
            added = false;

            foreach (var process in snapshot)
            {
                if (process.Id != 0 && process.ParentId != process.Id && ids.Contains(process.ParentId) && ids.Add(process.Id))
                {
                    related.Add(process);
                    added = true;
                }
            }
        }
        while (added);

        foreach (var process in snapshot.Where(p => _tree.ContainsKey(p.Id) && p.Id != _rootId))
        {
            related.Add(process);
        }

        return [.. related.Select(WithStart).OfType<ProcessSeen>()];
    }

    private static ProcessSeen? WithStart(ProcessSeen seen)
    {
        try
        {
            using var process = Process.GetProcessById(seen.Id);
            return seen with { StartedUtc = SafeStart(process) };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // Asked nicely first, as clicking its close button would; forced only
    // when it has no window to close, or ignores the request.
    private static bool Close(ProcessSeen seen)
    {
        try
        {
            using var process = Process.GetProcessById(seen.Id);

            if (SafeStart(process) != seen.StartedUtc)
            {
                return false;
            }

            if (process.MainWindowHandle != IntPtr.Zero && process.CloseMainWindow() && process.WaitForExit(5000))
            {
                return true;
            }

            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }

            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private static DateTimeOffset? SafeStart(Process process)
    {
        try
        {
            return new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static unsafe List<ProcessSeen> Snapshot(bool withTimes)
    {
        var list = new List<ProcessSeen>();
        var handle = CreateToolhelp32Snapshot(SnapProcess, 0);

        if (handle == InvalidHandle)
        {
            return list;
        }

        try
        {
            var entry = new ProcessEntry { Size = (uint)sizeof(ProcessEntry) };

            for (var more = Process32FirstW(handle, ref entry); more; more = Process32NextW(handle, ref entry))
            {
                var seen = new ProcessSeen((int)entry.ProcessId, (int)entry.ParentProcessId, new string(entry.ExeFile), null);

                if (withTimes)
                {
                    if (WithStart(seen) is { } timed)
                    {
                        list.Add(timed);
                    }
                }
                else
                {
                    list.Add(seen);
                }
            }
        }
        finally
        {
            CloseHandle(handle);
        }

        return list;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;
        public fixed char ExeFile[260];
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
