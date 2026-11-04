using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using WinLevers.Core.Devices;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using CoreBluetoothDevice = WinLevers.Core.Devices.BluetoothDevice;

namespace WinLevers.Windows.Devices;

/// <summary>Paired Bluetooth devices' names: read from Windows' Bluetooth cache, changed through its API.</summary>
/// <remarks>
/// Read from the key the Bluetooth stack keeps per paired device, so a
/// read-back after a rename sees what the stack now holds. Written only with
/// BluetoothUpdateDeviceRecord, the documented call for renaming a paired
/// device; writing the registry value directly would leave the stack's own
/// copy unchanged. The key is under HKEY_LOCAL_MACHINE, so a rename runs in
/// the administrator helper.
/// </remarks>
public sealed partial class WindowsBluetoothNames : IBluetoothNameStore
{
    private const string DevicesKey = @"SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices";

    private readonly IRegistry _registry;

    /// <summary>Creates the store over the registry it reads names from.</summary>
    public WindowsBluetoothNames(IRegistry registry) => _registry = registry;

    /// <inheritdoc/>
    public string? GetName(string address)
    {
        try
        {
            // Stored as UTF-8 bytes, ended by a zero.
            if (_registry.GetValue(RegistryHive.LocalMachine, $@"{DevicesKey}\{Normalise(address).ToLowerInvariant()}", "Name")?.AsBinary() is not { } bytes)
            {
                return null;
            }

            var end = Array.IndexOf(bytes, (byte)0);
            return Encoding.UTF8.GetString(bytes, 0, end < 0 ? bytes.Length : end);
        }
        catch (RegistryAccessDeniedException exception)
        {
            throw new SettingAccessException($"Could not read the name of Bluetooth device {address}: {exception.Message}", exception);
        }
    }

    /// <inheritdoc/>
    public unsafe void SetName(string address, string name)
    {
        var info = new DeviceInfo
        {
            Size = (uint)sizeof(DeviceInfo),
            Address = ulong.Parse(Normalise(address), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        };

        var length = Math.Min(name.Length, 247);

        for (var i = 0; i < length; i++)
        {
            info.Name[i] = name[i];
        }

        var result = BluetoothUpdateDeviceRecord(ref info);

        if (result != 0)
        {
            throw new SettingAccessException(
                $"Windows would not rename Bluetooth device {address}: {new Win32Exception((int)result).Message}");
        }
    }

    private static string Normalise(string address)
    {
        var hex = address.Replace(":", string.Empty);

        return hex.Length == 12 && hex.All(Uri.IsHexDigit)
            ? hex.ToUpperInvariant()
            : throw new SettingAccessException($"\"{address}\" is not a Bluetooth address.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }

    // BLUETOOTH_DEVICE_INFO.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct DeviceInfo
    {
        public uint Size;
        public ulong Address;
        public uint ClassOfDevice;
        public int Connected;
        public int Remembered;
        public int Authenticated;
        public SystemTime LastSeen;
        public SystemTime LastUsed;
        public fixed char Name[248];
    }

    [LibraryImport("BluetoothApis.dll")]
    private static partial uint BluetoothUpdateDeviceRecord(ref DeviceInfo info);
}

/// <summary>Forgets paired Bluetooth devices through Windows' pairing API, as Settings does.</summary>
public sealed class WindowsBluetoothPairing : IBluetoothPairing
{
    /// <inheritdoc/>
    public async Task<string?> ForgetAsync(CoreBluetoothDevice device)
    {
        try
        {
            var address = ulong.Parse(device.Address, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            DeviceInformation? information = device.IsLowEnergy
                ? (await BluetoothLEDevice.FromBluetoothAddressAsync(address))?.DeviceInformation
                : (await global::Windows.Devices.Bluetooth.BluetoothDevice.FromBluetoothAddressAsync(address))?.DeviceInformation;

            if (information is null)
            {
                return "Windows could not find this device. It may already have been forgotten, or Bluetooth is off.";
            }

            var result = await information.Pairing.UnpairAsync();

            return result.Status is DeviceUnpairingResultStatus.Unpaired or DeviceUnpairingResultStatus.AlreadyUnpaired
                ? null
                : $"Windows would not forget it ({result.Status}).";
        }
        catch (Exception exception) when (exception is COMException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            return $"Windows would not forget it: {exception.Message}";
        }
    }
}
