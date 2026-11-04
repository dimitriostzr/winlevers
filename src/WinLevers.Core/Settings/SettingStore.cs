namespace WinLevers.Core.Settings;

/// <summary>Where a setting lives on the machine.</summary>
/// <remarks>
/// The first two members keep the numbers and names <see
/// cref="Registry.RegistryHive"/> had when it was the only kind of address.
/// Journals and snapshots written by 0.1.0 store those names and numbers, and
/// they have to read back as the same place.
/// </remarks>
public enum SettingStore
{
    /// <summary>A value under HKEY_CURRENT_USER.</summary>
    CurrentUser = 0,

    /// <summary>A value under HKEY_LOCAL_MACHINE.</summary>
    LocalMachine = 1,

    /// <summary>Whether a scheduled task is enabled, through Task Scheduler.</summary>
    ScheduledTask = 2,

    /// <summary>A Windows service's start type, through the Service Control Manager.</summary>
    Service = 3,

    /// <summary>The name Windows keeps for a paired Bluetooth device.</summary>
    BluetoothName = 4,

    /// <summary>Whether a Windows Firewall rule is on, by the rule's key.</summary>
    FirewallRuleEnabled = 5,

    /// <summary>A Windows Firewall rule WinLevers added, by name: its definition, or absent.</summary>
    FirewallOwnRule = 6,

    /// <summary>A setting of the power plan in use, plugged in or on battery.</summary>
    PowerSetting = 7,

    /// <summary>A known network's category: public or private.</summary>
    NetworkCategory = 8,
}
