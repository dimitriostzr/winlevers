using System.Runtime.InteropServices;
using WinLevers.Core.Network;
using WinLevers.Core.Settings;

namespace WinLevers.Windows.Network;

/// <summary>Known networks and their categories, through the Network List Manager that Settings uses.</summary>
/// <remarks>
/// The registry holds the same list, but under a key a standard user cannot
/// read; the Network List Manager answers anyone. Changing a category needs
/// an administrator, so that runs in the helper.
/// </remarks>
public sealed class WindowsNetworkCategories : INetworkCategories
{
    private const int AllNetworks = 3;

    private static readonly Guid ManagerClass = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

    /// <inheritdoc/>
    public IReadOnlyList<KnownNetwork> List()
    {
        try
        {
            var found = new List<KnownNetwork>();

            foreach (var network in Networks())
            {
                try
                {
                    network.GetTimeCreatedAndConnected(out var createdLow, out var createdHigh, out var connectedLow, out var connectedHigh);

                    found.Add(new KnownNetwork(
                        network.GetNetworkId(),
                        network.GetName() ?? string.Empty,
                        network.GetDescription() ?? string.Empty,
                        (NetworkCategory)network.GetCategory(),
                        network.IsConnected != 0,
                        Time(createdLow, createdHigh),
                        Time(connectedLow, connectedHigh)));
                }
                catch (Exception exception) when (exception is COMException or InvalidCastException)
                {
                    // One network that will not answer is left out; the rest are still listed.
                }
                finally
                {
                    Marshal.ReleaseComObject(network);
                }
            }

            return found;
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <inheritdoc/>
    public NetworkCategory? GetCategory(Guid network) => List().FirstOrDefault(n => n.Id == network)?.Category;

    /// <inheritdoc/>
    public void SetCategory(Guid network, NetworkCategory category)
    {
        try
        {
            var manager = Manager();

            try
            {
                var item = manager.GetNetwork(network);

                try
                {
                    item.SetCategory((int)category);
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(manager);
            }
        }
        catch (COMException exception)
        {
            throw new SettingAccessException(exception.HResult == unchecked((int)0x80070005)
                ? "Windows asks for administrator rights to change a network's category."
                : $"Windows did not change the network's category ({exception.Message.Trim()}).");
        }
    }

    private static INetworkListManager Manager() =>
        (INetworkListManager)(Activator.CreateInstance(Type.GetTypeFromCLSID(ManagerClass, throwOnError: true)!)
            ?? throw new COMException("The Network List Manager did not start."));

    private static IEnumerable<INetwork> Networks()
    {
        var manager = Manager();

        try
        {
            var all = manager.GetNetworks(AllNetworks);

            try
            {
                var one = new INetwork[1];

                while (all.Next(1, one, out var fetched) == 0 && fetched == 1)
                {
                    yield return one[0];
                }
            }
            finally
            {
                Marshal.ReleaseComObject(all);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }

    private static DateTimeOffset? Time(uint low, uint high)
    {
        var fileTime = ((long)high << 32) | low;

        if (fileTime <= 0)
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromFileTime(fileTime).ToUniversalTime();
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    // netlistmgr.h. Dual interfaces: IDispatch's methods come first in the
    // vtable, then these, in this order.
    [ComImport]
    [Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetworkListManager
    {
        IEnumNetworks GetNetworks(int flags);

        INetwork GetNetwork(Guid networkId);

        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetNetworkConnections();

        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetNetworkConnection(Guid connectionId);

        short IsConnectedToInternet { get; }

        short IsConnected { get; }

        int GetConnectivity();
    }

    [ComImport]
    [Guid("DCB00003-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IEnumNetworks
    {
        object NewEnum { [return: MarshalAs(UnmanagedType.IUnknown)] get; }

        [PreserveSig]
        int Next(int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] INetwork[] networks, out int fetched);

        void Skip(int count);

        void Reset();

        IEnumNetworks Clone();
    }

    [ComImport]
    [Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetwork
    {
        [return: MarshalAs(UnmanagedType.BStr)]
        string GetName();

        void SetName([MarshalAs(UnmanagedType.BStr)] string name);

        [return: MarshalAs(UnmanagedType.BStr)]
        string GetDescription();

        void SetDescription([MarshalAs(UnmanagedType.BStr)] string description);

        Guid GetNetworkId();

        int GetDomainType();

        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetNetworkConnections();

        void GetTimeCreatedAndConnected(out uint createdLow, out uint createdHigh, out uint connectedLow, out uint connectedHigh);

        short IsConnectedToInternet { get; }

        short IsConnected { get; }

        int GetConnectivity();

        int GetCategory();

        void SetCategory(int category);
    }
}
