namespace WinLevers.Core.Devices;

/// <summary>Forgets paired Bluetooth devices.</summary>
/// <remarks>
/// Kept apart from the setting stores on purpose. Forgetting removes the
/// pairing keys, and no write can put them back: the device has to be paired
/// again, in its own pairing mode. So it is never journaled as revertible and
/// never part of a batch; the page asks for it one device at a time.
/// </remarks>
public interface IBluetoothPairing
{
    /// <summary>Forgets a device. Null when it worked, else why not. Never throws.</summary>
    Task<string?> ForgetAsync(BluetoothDevice device);
}
