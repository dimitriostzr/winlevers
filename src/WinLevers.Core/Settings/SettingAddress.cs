using WinLevers.Core.Registry;

namespace WinLevers.Core.Settings;

/// <summary>One setting WinLevers can read, write and put back.</summary>
/// <param name="Store">Which part of Windows holds it.</param>
/// <param name="Path">The registry key, the task's full path, or the service's name.</param>
/// <param name="Name">The registry value name, or the property of the task or service.</param>
/// <remarks>
/// Three strings rather than a type per store, so that a journal row and a
/// snapshot entry hold any address in the same three columns they held when
/// every address was a registry value. Use the factory methods; they are what
/// keep <paramref name="Name"/> consistent for the non-registry stores.
/// </remarks>
public sealed record SettingAddress(SettingStore Store, string Path, string Name)
{
    /// <summary>The property name of a scheduled task's enabled state.</summary>
    public const string TaskEnabled = "Enabled";

    /// <summary>The property name of a service's start type.</summary>
    public const string ServiceStartType = "StartType";

    /// <summary>A registry value.</summary>
    public static SettingAddress Registry(RegistryHive hive, string keyPath, string valueName) => new(
        hive == RegistryHive.CurrentUser ? SettingStore.CurrentUser : SettingStore.LocalMachine,
        keyPath,
        valueName);

    /// <summary>Whether a scheduled task is enabled.</summary>
    /// <param name="taskPath">The task's full path, such as <c>\Microsoft\Windows\Defrag\ScheduledDefrag</c>.</param>
    public static SettingAddress ScheduledTask(string taskPath) =>
        new(SettingStore.ScheduledTask, taskPath, TaskEnabled);

    /// <summary>A service's start type.</summary>
    /// <param name="serviceName">The service's key name, such as <c>wuauserv</c>, not its display name.</param>
    public static SettingAddress Service(string serviceName) =>
        new(SettingStore.Service, serviceName, ServiceStartType);

    /// <summary>The name Windows keeps for a paired Bluetooth device.</summary>
    /// <param name="address">The device's address as twelve hex digits, such as <c>001A7DDA7113</c>.</param>
    public static SettingAddress BluetoothName(string address) =>
        new(SettingStore.BluetoothName, address.Replace(":", string.Empty).ToUpperInvariant(), "Name");

    /// <summary>Whether a firewall rule is on.</summary>
    /// <param name="key">The rule's key, from <see cref="Firewall.FirewallRules.Key"/>.</param>
    public static SettingAddress FirewallRuleEnabled(string key) =>
        new(SettingStore.FirewallRuleEnabled, key, "Enabled");

    /// <summary>A firewall rule WinLevers adds.</summary>
    /// <param name="name">The rule's full name.</param>
    public static SettingAddress FirewallOwnRule(string name) =>
        new(SettingStore.FirewallOwnRule, name, "Rule");

    /// <summary>A setting of the power plan in use.</summary>
    /// <param name="subgroup">Its group's GUID.</param>
    /// <param name="setting">Its GUID.</param>
    /// <param name="pluggedIn">Plugged in (AC) or on battery (DC).</param>
    public static SettingAddress Power(Guid subgroup, Guid setting, bool pluggedIn) =>
        new(SettingStore.PowerSetting, $"{subgroup:D}/{setting:D}", pluggedIn ? "AC" : "DC");

    /// <summary>A known network's category.</summary>
    /// <param name="network">The network's id from the Network List Manager.</param>
    public static SettingAddress NetworkCategory(Guid network) => new(SettingStore.NetworkCategory, network.ToString("D"), "Category");

    /// <summary>Reads a power address back into its GUIDs, or null when it is not one.</summary>
    public (Guid Subgroup, Guid Setting, bool PluggedIn)? AsPower() =>
        Store == SettingStore.PowerSetting
        && Path.Split('/') is [var sub, var set]
        && Guid.TryParse(sub, out var subgroup) && Guid.TryParse(set, out var setting)
        && Name is "AC" or "DC"
            ? (subgroup, setting, Name == "AC")
            : null;

    /// <summary>Whether this address is a registry value.</summary>
    public bool IsRegistry => Store is SettingStore.CurrentUser or SettingStore.LocalMachine;

    /// <summary>Whether this is a policy for the signed-in user: HKCU, under one of the two keys Windows keeps policies in.</summary>
    /// <remarks>
    /// Windows lets only administrators write there, even in the user's own
    /// hive, so a policy cannot be overridden by the user it applies to. A
    /// change to one goes through the administrator helper like a machine
    /// setting, and the helper writes it only when it is running as the
    /// same account that asked.
    /// </remarks>
    public bool IsUserPolicy => Store == SettingStore.CurrentUser && IsPolicyKey(Path);

    /// <summary>Whether a key path, under either hive, is one Windows keeps policies in.</summary>
    public static bool IsPolicyKey(string path) =>
        path.StartsWith(@"Software\Policies\", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(@"Software\Microsoft\Windows\CurrentVersion\Policies\", StringComparison.OrdinalIgnoreCase);

    /// <summary>The registry hive, for a registry address.</summary>
    /// <exception cref="InvalidOperationException">This is not a registry address.</exception>
    public RegistryHive Hive => Store switch
    {
        SettingStore.CurrentUser => RegistryHive.CurrentUser,
        SettingStore.LocalMachine => RegistryHive.LocalMachine,
        _ => throw new InvalidOperationException($"{Store} is not a registry hive."),
    };

    /// <inheritdoc/>
    public override string ToString() => Store switch
    {
        SettingStore.CurrentUser => $@"HKCU\{Path}\{Name}",
        SettingStore.LocalMachine => $@"HKLM\{Path}\{Name}",
        SettingStore.ScheduledTask => $"Scheduled task {Path}",
        SettingStore.Service => $"Service {Path}",
        SettingStore.BluetoothName => $"Bluetooth device {Path}",
        SettingStore.FirewallRuleEnabled => $"Firewall rule {Path}",
        SettingStore.FirewallOwnRule => $"Firewall rule \"{Path}\"",
        SettingStore.PowerSetting => $"Power setting {Path} ({(Name == "AC" ? "plugged in" : "on battery")})",
        SettingStore.NetworkCategory => $"Network {Path} category",
        _ => $"{Store} {Path} {Name}",
    };
}
