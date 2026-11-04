using System.Runtime.InteropServices;
using WinLevers.Core.Devices;

namespace WinLevers.Windows.Devices;

/// <summary>Every device node Windows has installed on a bus, connected now or not, through SetupAPI.</summary>
/// <remarks>
/// Asked without DIGCF_PRESENT, so devices unplugged long ago are included:
/// Windows keeps a node, and its install, arrival and removal dates, for every
/// device it has ever set up. Any user can read these; no administrator
/// rights are needed and nothing is changed.
/// </remarks>
public sealed partial class WindowsDeviceInventory : IDeviceInventory
{
    private const uint AllClasses = 0x4;
    private const uint TypeString = 0x12;
    private const uint TypeFileTime = 0x10;
    private const uint TypeGuid = 0x0D;
    private const uint TypeBoolean = 0x11;
    private const int BufferSize = 2048;

    private static readonly Guid DeviceProperties = new("a45c254e-df1c-4efd-8020-67d146a850e0");
    private static readonly Guid DriverProperties = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6");
    private static readonly Guid InstallDates = new("83da6326-97a6-4088-9453-a1923f573b29");
    private static readonly Guid Container = new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c");
    private static readonly Guid Presence = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2");

    // System.DeviceInterface.Bluetooth.*: id 11 is the last connected time.
    private static readonly Guid Bluetooth = new("2bd67d8b-8beb-48d5-87e0-6cda3428040a");

    // The battery level Windows' Settings page shows for a Bluetooth device.
    // Not in Microsoft's published headers, and only devices that report a
    // level have it, so its absence means "unknown", never "empty".
    private static readonly Guid Battery = new("104ea319-6ee2-4701-bd47-8ddbf425bbe5");
    private const uint TypeByte = 0x03;
    private const uint TypeUInt32 = 0x07;
    private const uint TypeStringList = 0x2012;

    // DEVPKEY_Device_ProblemCode: Device Manager's yellow mark, 0 when fine.
    private static readonly Guid Problem = new("4340a6c5-93fa-4706-972c-7b648008a5a7");

    /// <inheritdoc/>
    public IReadOnlyList<DeviceRecord> List(IReadOnlyCollection<string> buses) => Enumerate(buses.Cast<string?>());

    /// <inheritdoc/>
    public IReadOnlyList<DeviceRecord> ListAll() => Enumerate([null]);

    // A null enumerator asks for every bus at once.
    private static List<DeviceRecord> Enumerate(IEnumerable<string?> buses)
    {
        var records = new List<DeviceRecord>();

        foreach (var bus in buses)
        {
            var set = SetupDiGetClassDevsW(IntPtr.Zero, bus, IntPtr.Zero, AllClasses);

            if (set == IntPtr.Zero || set == new IntPtr(-1))
            {
                continue;
            }

            try
            {
                var data = new DevInfoData { Size = (uint)Marshal.SizeOf<DevInfoData>() };

                for (uint index = 0; SetupDiEnumDeviceInfo(set, index, ref data); index++)
                {
                    if (Read(set, ref data) is { } record)
                    {
                        records.Add(record);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        return records;
    }

    private static unsafe DeviceRecord? Read(IntPtr set, ref DevInfoData data)
    {
        const int IdSize = 512;
        var id = stackalloc char[IdSize];

        if (!SetupDiGetDeviceInstanceIdW(set, ref data, id, IdSize, out _))
        {
            return null;
        }

        var instanceId = new string(id);
        var name = Text(set, ref data, DeviceProperties, 14) ?? Text(set, ref data, DeviceProperties, 2) ?? instanceId;

        return new DeviceRecord(
            instanceId,
            name,
            Text(set, ref data, DeviceProperties, 9),
            Text(set, ref data, DeviceProperties, 13),
            Text(set, ref data, DeviceProperties, 6),
            Text(set, ref data, DriverProperties, 9),
            Text(set, ref data, DriverProperties, 3),
            GuidOf(set, ref data, Container, 2),
            Flag(set, ref data, Presence, 5),
            Date(set, ref data, InstallDates, 101) ?? Date(set, ref data, InstallDates, 100),
            Date(set, ref data, InstallDates, 102),
            Date(set, ref data, InstallDates, 103))
        {
            ReportedName = Text(set, ref data, Presence, 4),
            BatteryPercent = Byte(set, ref data, Battery, 2),
            BluetoothLastConnectedUtc = Date(set, ref data, Bluetooth, 11),
            ProblemCode = UInt(set, ref data, Problem, 3) is { } code and not 0 ? (int)code : null,
            DriverDateUtc = Date(set, ref data, DriverProperties, 2),
            DriverInf = Text(set, ref data, DriverProperties, 5),
            Location = Text(set, ref data, DeviceProperties, 15),
            HardwareIds = List(set, ref data, DeviceProperties, 3),
        };
    }

    private static unsafe uint? UInt(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid)
    {
        var buffer = stackalloc byte[BufferSize];
        return Get(set, ref data, fmtid, pid, buffer, out var type, out var size) && type == TypeUInt32 && size >= 4 ? *(uint*)buffer : null;
    }

    // A REG_MULTI_SZ-style list: strings separated by nulls, ending in two.
    private static unsafe IReadOnlyList<string> List(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid)
    {
        var buffer = stackalloc byte[BufferSize];

        if (!Get(set, ref data, fmtid, pid, buffer, out var type, out var size) || type != TypeStringList || size < 4)
        {
            return [];
        }

        return new string((char*)buffer, 0, (int)(size / 2)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private static unsafe string? Text(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid)
    {
        var buffer = stackalloc byte[BufferSize];

        if (!Get(set, ref data, fmtid, pid, buffer, out var type, out var size) || type != TypeString || size < 2)
        {
            return null;
        }

        var text = new string((char*)buffer, 0, (int)(size / 2)).TrimEnd('\0').Trim();
        return text.Length == 0 ? null : text;
    }

    private static unsafe DateTimeOffset? Date(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid)
    {
        var buffer = stackalloc byte[BufferSize];

        if (!Get(set, ref data, fmtid, pid, buffer, out var type, out var size) || type != TypeFileTime || size < 8)
        {
            return null;
        }

        var ticks = *(long*)buffer;
        return ticks <= 0 ? null : DateTimeOffset.FromFileTime(ticks).ToUniversalTime();
    }

    private static unsafe Guid? GuidOf(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid)
    {
        var buffer = stackalloc byte[BufferSize];

        return Get(set, ref data, fmtid, pid, buffer, out var type, out var size) && type == TypeGuid && size >= 16
            ? *(Guid*)buffer
            : null;
    }

    private static unsafe int? Byte(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid)
    {
        var buffer = stackalloc byte[BufferSize];

        return Get(set, ref data, fmtid, pid, buffer, out var type, out var size) && type == TypeByte && size >= 1 && buffer[0] <= 100
            ? buffer[0]
            : null;
    }

    private static unsafe bool Flag(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid)
    {
        var buffer = stackalloc byte[BufferSize];

        // DEVPROP_TRUE is 0xFF; anything else, or no answer, is false.
        return Get(set, ref data, fmtid, pid, buffer, out var type, out var size) && type == TypeBoolean && size >= 1 && buffer[0] != 0;
    }

    private static unsafe bool Get(IntPtr set, ref DevInfoData data, Guid fmtid, uint pid, byte* buffer, out uint type, out uint size)
    {
        var key = new DevPropKey { FormatId = fmtid, PropertyId = pid };
        return SetupDiGetDevicePropertyW(set, ref data, ref key, out type, buffer, BufferSize, out size, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevInfoData
    {
        public uint Size;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [LibraryImport("setupapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string? enumerator, IntPtr parent, uint flags);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DevInfoData data);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref DevInfoData data, char* id, uint idSize, out uint required);

    [LibraryImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetupDiGetDevicePropertyW(
        IntPtr set, ref DevInfoData data, ref DevPropKey key, out uint type, byte* buffer, uint bufferSize, out uint required, uint flags);
}
