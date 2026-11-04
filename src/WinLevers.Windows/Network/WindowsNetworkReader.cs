using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using WinLevers.Core.Network;

namespace WinLevers.Windows.Network;

/// <summary>Windows' TCP and UDP tables through the IP Helper API, as netstat -ano reads them.</summary>
/// <remarks>
/// No administrator rights are needed. Process paths come from
/// QueryFullProcessImageName, which works for most processes without them;
/// protected ones keep only their name. The services inside each svchost
/// come from the Service Control Manager. Names are cached for half a minute,
/// so a page sampling every two seconds does not open every process each time.
/// </remarks>
public sealed partial class WindowsNetworkReader : INetworkReader
{
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;
    private const uint ErrorInsufficientBuffer = 122;
    private const uint QueryLimitedInformation = 0x1000;
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private readonly Dictionary<int, NetProcess> _processes = [];
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;

    /// <inheritdoc/>
    public NetworkSnapshot Read()
    {
        var now = DateTimeOffset.UtcNow;

        try
        {
            var endpoints = new List<NetEndpoint>();
            endpoints.AddRange(Tcp4());
            endpoints.AddRange(Tcp6());
            endpoints.AddRange(Udp4());
            endpoints.AddRange(Udp6());

            return new NetworkSnapshot(endpoints, Describe(endpoints.Select(e => e.ProcessId).Distinct(), now), now);
        }
        catch (Win32Exception exception)
        {
            return new NetworkSnapshot([], new Dictionary<int, NetProcess>(), now, $"Windows would not list the network connections: {exception.Message}");
        }
    }

    private Dictionary<int, NetProcess> Describe(IEnumerable<int> ids, DateTimeOffset now)
    {
        lock (_processes)
        {
            if (now - _cachedAt > CacheFor)
            {
                _processes.Clear();
                _cachedAt = now;
            }

            Dictionary<int, List<string>>? services = null;
            var result = new Dictionary<int, NetProcess>();

            foreach (var id in ids)
            {
                if (!_processes.TryGetValue(id, out var process))
                {
                    services ??= ServicesByProcess();
                    process = Read(id, services.GetValueOrDefault(id) ?? []);
                    _processes[id] = process;
                }

                result[id] = process;
            }

            return result;
        }
    }

    private static NetProcess Read(int id, IReadOnlyList<string> services)
    {
        switch (id)
        {
            case 0:
                return new NetProcess(0, "System Idle Process", null, []);
            case 4:
                return new NetProcess(4, "System", null, services);
        }

        var path = PathOf(id);
        string name;

        try
        {
            using var process = Process.GetProcessById(id);
            name = path is null ? process.ProcessName + ".exe" : System.IO.Path.GetFileName(path);
        }
        catch (ArgumentException)
        {
            name = path is null ? $"Process {id}" : System.IO.Path.GetFileName(path);
        }

        return new NetProcess(id, name, path, [.. services.Order(StringComparer.OrdinalIgnoreCase)]);
    }

    private static unsafe string? PathOf(int id)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, (uint)id);

        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var buffer = stackalloc char[1024];
            var size = 1024u;
            return QueryFullProcessImageNameW(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    // svchost.exe hosts many services; which ones a process holds says what
    // a port is for: TermService is Remote Desktop, LanmanServer is sharing.
    private static unsafe Dictionary<int, List<string>> ServicesByProcess()
    {
        var map = new Dictionary<int, List<string>>();
        var manager = OpenSCManagerW(null, null, 0x0004);

        if (manager == IntPtr.Zero)
        {
            return map;
        }

        try
        {
            uint needed = 0, count = 0, resume = 0;
            EnumServicesStatusExW(manager, 0, 0x30, 1, null, 0, ref needed, ref count, ref resume, null);

            if (needed == 0)
            {
                return map;
            }

            var buffer = new byte[needed + 1024];

            fixed (byte* start = buffer)
            {
                resume = 0;

                if (!EnumServicesStatusExW(manager, 0, 0x30, 1, start, (uint)buffer.Length, ref needed, ref count, ref resume, null))
                {
                    return map;
                }

                var entries = (EnumServiceStatusProcess*)start;

                for (var i = 0; i < count; i++)
                {
                    var pid = (int)entries[i].ProcessId;

                    if (pid != 0)
                    {
                        if (!map.TryGetValue(pid, out var list))
                        {
                            map[pid] = list = [];
                        }

                        list.Add(new string(entries[i].ServiceName));
                    }
                }
            }
        }
        finally
        {
            CloseServiceHandle(manager);
        }

        return map;
    }

    private static IEnumerable<NetEndpoint> Tcp4() => Table(AfInet, tcp: true, (row, size) =>
    {
        var r = Marshal.PtrToStructure<TcpRow4>(row);
        return new NetEndpoint(NetProtocol.Tcp, new IPAddress(r.LocalAddr), Port(r.LocalPort),
            (TcpState)r.State == TcpState.Listen ? null : new IPAddress(r.RemoteAddr), Port(r.RemotePort), (TcpState)r.State, (int)r.OwningPid);
    }, Marshal.SizeOf<TcpRow4>());

    private static unsafe IEnumerable<NetEndpoint> Tcp6() => Table(AfInet6, tcp: true, (row, size) =>
    {
        var r = Marshal.PtrToStructure<TcpRow6>(row);
        return new NetEndpoint(NetProtocol.Tcp, Address6(r.LocalAddr, r.LocalScopeId), Port(r.LocalPort),
            (TcpState)r.State == TcpState.Listen ? null : Address6(r.RemoteAddr, r.RemoteScopeId), Port(r.RemotePort), (TcpState)r.State, (int)r.OwningPid);
    }, sizeof(TcpRow6));

    private static IEnumerable<NetEndpoint> Udp4() => Table(AfInet, tcp: false, (row, size) =>
    {
        var r = Marshal.PtrToStructure<UdpRow4>(row);
        return new NetEndpoint(NetProtocol.Udp, new IPAddress(r.LocalAddr), Port(r.LocalPort), null, 0, TcpState.None, (int)r.OwningPid);
    }, Marshal.SizeOf<UdpRow4>());

    private static unsafe IEnumerable<NetEndpoint> Udp6() => Table(AfInet6, tcp: false, (row, size) =>
    {
        var r = Marshal.PtrToStructure<UdpRow6>(row);
        return new NetEndpoint(NetProtocol.Udp, Address6(r.LocalAddr, r.LocalScopeId), Port(r.LocalPort), null, 0, TcpState.None, (int)r.OwningPid);
    }, sizeof(UdpRow6));

    // The table starts with a count, then the rows; it is asked for twice,
    // once for its size, and again if it grew in between.
    private static List<NetEndpoint> Table(int family, bool tcp, Func<IntPtr, int, NetEndpoint> read, int rowSize)
    {
        var size = 0;
        var buffer = IntPtr.Zero;

        try
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var result = tcp
                    ? GetExtendedTcpTable(buffer, ref size, false, family, TcpTableOwnerPidAll, 0)
                    : GetExtendedUdpTable(buffer, ref size, false, family, UdpTableOwnerPid, 0);

                if (result == 0 && buffer != IntPtr.Zero)
                {
                    var count = Marshal.ReadInt32(buffer);
                    var list = new List<NetEndpoint>(count);

                    for (var i = 0; i < count; i++)
                    {
                        list.Add(read(buffer + 4 + (i * rowSize), rowSize));
                    }

                    return list;
                }

                if (result != ErrorInsufficientBuffer && buffer != IntPtr.Zero)
                {
                    throw new Win32Exception((int)result);
                }

                if (buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(buffer);
                }

                buffer = Marshal.AllocHGlobal(size + 4096);
                size += 4096;
            }

            return [];
        }
        finally
        {
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    // Ports are stored in network byte order in the low 16 bits.
    private static int Port(uint raw) => (int)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));

    private static unsafe IPAddress Address6(Bytes16 bytes, uint scope)
    {
        var span = new ReadOnlySpan<byte>(bytes.Value, 16);
        return new IPAddress(span, scope);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TcpRow4
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Bytes16
    {
        public fixed byte Value[16];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TcpRow6
    {
        public Bytes16 LocalAddr;
        public uint LocalScopeId;
        public uint LocalPort;
        public Bytes16 RemoteAddr;
        public uint RemoteScopeId;
        public uint RemotePort;
        public uint State;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UdpRow4
    {
        public uint LocalAddr;
        public uint LocalPort;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UdpRow6
    {
        public Bytes16 LocalAddr;
        public uint LocalScopeId;
        public uint LocalPort;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct EnumServiceStatusProcess
    {
        public char* ServiceName;
        public char* DisplayName;
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
        public uint ProcessId;
        public uint ServiceFlags;
    }

    [LibraryImport("iphlpapi.dll")]
    private static partial uint GetExtendedTcpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    [LibraryImport("iphlpapi.dll")]
    private static partial uint GetExtendedUdpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageNameW(IntPtr process, uint flags, char* name, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("advapi32.dll", EntryPoint = "OpenSCManagerW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenSCManagerW(string? machine, string? database, uint access);

    [LibraryImport("advapi32.dll", EntryPoint = "EnumServicesStatusExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumServicesStatusExW(IntPtr manager, int infoLevel, uint serviceType, uint serviceState,
        byte* services, uint size, ref uint needed, ref uint returned, ref uint resume, string? group);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(IntPtr handle);
}
