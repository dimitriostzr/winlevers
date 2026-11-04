namespace WinLevers.Core.Settings;

/// <summary>Reads and changes settings of the power plan in use, as Settings → Power does.</summary>
/// <remarks>
/// Each setting has a value for when the PC is plugged in (AC) and one for
/// when it runs on battery (DC). Changes go to the active plan and take
/// effect at once. Failures surface as <see cref="SettingAccessException"/>.
/// </remarks>
public interface IPowerSettings
{
    /// <summary>A setting's value in the active plan, or null if this PC does not have it.</summary>
    /// <param name="subgroup">The setting's group, such as sleep or display.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="pluggedIn">AC (plugged in) or DC (on battery).</param>
    uint? Read(Guid subgroup, Guid setting, bool pluggedIn);

    /// <summary>Sets a setting in the active plan and applies it.</summary>
    void Write(Guid subgroup, Guid setting, bool pluggedIn, uint value);
}

/// <summary>An in-memory <see cref="IPowerSettings"/> for tests.</summary>
public sealed class InMemoryPower : IPowerSettings
{
    private readonly Dictionary<(Guid, Guid, bool), uint> _values = [];

    /// <summary>Gives a setting a value, as if the plan had it.</summary>
    public void Set(Guid subgroup, Guid setting, bool pluggedIn, uint value) => _values[(subgroup, setting, pluggedIn)] = value;

    /// <inheritdoc/>
    public uint? Read(Guid subgroup, Guid setting, bool pluggedIn) =>
        _values.TryGetValue((subgroup, setting, pluggedIn), out var value) ? value : null;

    /// <inheritdoc/>
    public void Write(Guid subgroup, Guid setting, bool pluggedIn, uint value)
    {
        if (!_values.ContainsKey((subgroup, setting, pluggedIn)))
        {
            throw new SettingAccessException("This PC's power plan has no such setting.");
        }

        _values[(subgroup, setting, pluggedIn)] = value;
    }
}
