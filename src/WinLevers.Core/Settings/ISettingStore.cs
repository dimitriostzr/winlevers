using WinLevers.Core.Registry;

namespace WinLevers.Core.Settings;

/// <summary>The apply pipeline's route to every setting it changes.</summary>
/// <remarks>
/// Registry values, scheduled tasks and services all travel the same pipeline:
/// re-read, write, read back, journal, and revert only when nothing else has
/// touched the setting since. They differ only in how they are read and
/// written, which is all this interface asks.
///
/// Every state is carried as a <see cref="RegistryValue"/>, so the journal and
/// snapshots hold all of them in one shape. A task's enabled state is a DWORD,
/// 1 or 0; a service's start type is a string from <see
/// cref="ServiceStartTypes"/>. Null is absent: a registry value that does not
/// exist, or a task or service that is not installed.
///
/// Every failure surfaces as <see cref="SettingAccessException"/>.
/// </remarks>
public interface ISettingStore
{
    /// <summary>The setting's current state, null if absent.</summary>
    RegistryValue? Read(SettingAddress address);

    /// <summary>Changes the setting. Null deletes a registry value.</summary>
    /// <exception cref="SettingAccessException">
    /// The change was refused, or null was asked of a store that cannot delete.
    /// </exception>
    void Write(SettingAddress address, RegistryValue? value);
}
