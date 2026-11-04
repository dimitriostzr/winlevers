using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.EnvVars;

/// <summary>Where Windows keeps the stored environment, and the setting address of each variable.</summary>
public static class EnvironmentKeys
{
    /// <summary>The machine variables, under HKEY_LOCAL_MACHINE.</summary>
    public const string Machine = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    /// <summary>The user's variables, under HKEY_CURRENT_USER.</summary>
    public const string User = "Environment";

    /// <summary>The variables Windows sets for each sign-in, under HKEY_CURRENT_USER. Read-only here.</summary>
    public const string Volatile = "Volatile Environment";

    /// <summary>The registry value that holds one variable.</summary>
    /// <exception cref="ArgumentException">The scope is not one WinLevers changes.</exception>
    public static SettingAddress Address(EnvScope scope, string name) => scope switch
    {
        EnvScope.Machine => SettingAddress.Registry(RegistryHive.LocalMachine, Machine, name),
        EnvScope.User => SettingAddress.Registry(RegistryHive.CurrentUser, User, name),
        _ => throw new ArgumentException($"{scope} variables cannot be changed.", nameof(scope)),
    };

    /// <summary>Whether a setting is a machine or user environment variable.</summary>
    /// <remarks>
    /// Asked after a batch lands, apply or revert alike, to decide whether
    /// running programs need telling that the environment changed.
    /// </remarks>
    public static bool IsVariable(SettingAddress address) => address.Store switch
    {
        SettingStore.LocalMachine => string.Equals(address.Path, Machine, StringComparison.OrdinalIgnoreCase),
        SettingStore.CurrentUser => string.Equals(address.Path, User, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };
}
