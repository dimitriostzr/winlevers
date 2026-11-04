namespace WinLevers.Core.Settings;

/// <summary>Reads and changes the names Windows keeps for paired Bluetooth devices.</summary>
/// <remarks>
/// Only the name. Renaming is a change Windows' own Bluetooth API makes and a
/// rename back undoes exactly; forgetting a device is not, and is not done
/// through here. Failures surface as <see cref="SettingAccessException"/>.
/// </remarks>
public interface IBluetoothNameStore
{
    /// <summary>The device's name, or null if no such device is paired.</summary>
    /// <param name="address">Twelve hex digits.</param>
    string? GetName(string address);

    /// <summary>Renames a paired device.</summary>
    void SetName(string address, string name);
}

/// <summary>An in-memory <see cref="IBluetoothNameStore"/> for tests.</summary>
public sealed class InMemoryBluetoothNames : IBluetoothNameStore
{
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Pairs a device with a name.</summary>
    public void Add(string address, string name) => _names[address] = name;

    /// <inheritdoc/>
    public string? GetName(string address) => _names.TryGetValue(address, out var name) ? name : null;

    /// <inheritdoc/>
    public void SetName(string address, string name)
    {
        if (!_names.ContainsKey(address))
        {
            throw new SettingAccessException($"There is no paired Bluetooth device {address}.");
        }

        _names[address] = name;
    }
}
