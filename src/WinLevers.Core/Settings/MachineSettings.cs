using WinLevers.Core.Registry;

namespace WinLevers.Core.Settings;

/// <summary>The setting store over the registry, Task Scheduler and the Service Control Manager.</summary>
/// <remarks>
/// Routes each address to the one part of Windows that owns it, and turns
/// tasks' and services' states into the values the journal holds. The task and
/// service stores are optional so that a caller with no use for them, such as
/// a test of a registry lever, need not build fakes; an address in a store that
/// was not supplied fails like any refused setting.
/// </remarks>
public sealed class MachineSettings : ISettingStore
{
    private readonly IRegistry _registry;
    private readonly IScheduledTaskStore? _tasks;
    private readonly IServiceStore? _services;
    private readonly IBluetoothNameStore? _bluetooth;
    private readonly IFirewallStore? _firewall;
    private readonly IPowerSettings? _power;
    private readonly Network.INetworkCategories? _networks;

    /// <summary>Creates the store over its parts.</summary>
    public MachineSettings(
        IRegistry registry,
        IScheduledTaskStore? tasks = null,
        IServiceStore? services = null,
        IBluetoothNameStore? bluetooth = null,
        IFirewallStore? firewall = null,
        IPowerSettings? power = null,
        Network.INetworkCategories? networks = null)
    {
        _registry = registry;
        _tasks = tasks;
        _services = services;
        _bluetooth = bluetooth;
        _firewall = firewall;
        _power = power;
        _networks = networks;
    }

    /// <inheritdoc/>
    public RegistryValue? Read(SettingAddress address)
    {
        switch (address.Store)
        {
            case SettingStore.CurrentUser or SettingStore.LocalMachine:
                return _registry.GetValue(address.Hive, address.Path, address.Name);

            case SettingStore.ScheduledTask:
                return Tasks(address).IsEnabled(address.Path) is { } enabled
                    ? RegistryValue.DWord(enabled ? 1 : 0)
                    : null;

            case SettingStore.Service:
                return Services(address).GetStartType(address.Path) is { } startType
                    ? RegistryValue.String(startType)
                    : null;

            case SettingStore.BluetoothName:
                return Bluetooth(address).GetName(address.Path) is { } name
                    ? RegistryValue.String(name)
                    : null;

            case SettingStore.FirewallRuleEnabled:
                return Firewall(address).IsEnabled(address.Path) is { } on
                    ? RegistryValue.DWord(on ? 1 : 0)
                    : null;

            case SettingStore.FirewallOwnRule:
                return Firewall(address).GetOwnRule(address.Path) is { } definition
                    ? RegistryValue.String(definition)
                    : null;

            case SettingStore.NetworkCategory:
                return Guid.TryParse(address.Path, out var known) && Networks(address).GetCategory(known) is { } category
                    ? RegistryValue.DWord((int)category)
                    : null;

            case SettingStore.PowerSetting:
                var read = address.AsPower() ?? throw new SettingAccessException($"{address} is not a power setting.");
                return Power(address).Read(read.Subgroup, read.Setting, read.PluggedIn) is { } now
                    ? RegistryValue.DWord(unchecked((int)now))
                    : null;

            default:
                throw new SettingAccessException($"WinLevers cannot read {address}.");
        }
    }

    /// <inheritdoc/>
    public void Write(SettingAddress address, RegistryValue? value)
    {
        switch (address.Store)
        {
            case SettingStore.CurrentUser or SettingStore.LocalMachine:
                if (value is null)
                {
                    _registry.DeleteValue(address.Hive, address.Path, address.Name);
                }
                else
                {
                    _registry.SetValue(address.Hive, address.Path, address.Name, value);
                }

                return;

            case SettingStore.ScheduledTask:
                Tasks(address).SetEnabled(address.Path, value?.AsInteger() switch
                {
                    1 => true,
                    0 => false,

                    // Null would mean "make the task not exist", which is
                    // deleting it. That is never a revert of anything WinLevers
                    // did, and a task once deleted cannot be put back from here.
                    _ => throw new SettingAccessException(
                        $"{address} can only be enabled or disabled, not set to {Describe(value)}."),
                });
                return;

            case SettingStore.Service:
                var startType = value?.AsString();

                if (!ServiceStartTypes.IsKnown(startType))
                {
                    throw new SettingAccessException(
                        $"{address} cannot be given the start type {Describe(value)}.");
                }

                Services(address).SetStartType(address.Path, startType!);
                return;

            case SettingStore.BluetoothName:
                // A device always has a name; "no name" would mean forgetting
                // it, which no revert can undo.
                if (value?.AsString() is not { Length: > 0 } name)
                {
                    throw new SettingAccessException($"{address} cannot be left without a name.");
                }

                Bluetooth(address).SetName(address.Path, name);
                return;

            case SettingStore.FirewallRuleEnabled:
                Firewall(address).SetEnabled(address.Path, value?.AsInteger() switch
                {
                    1 => true,
                    0 => false,

                    // Null would mean deleting a rule WinLevers did not make.
                    _ => throw new SettingAccessException(
                        $"{address} can only be switched on or off, not set to {Describe(value)}."),
                });
                return;

            case SettingStore.FirewallOwnRule:
                if (!address.Path.StartsWith(WinLevers.Core.Firewall.FirewallRules.NamePrefix, StringComparison.Ordinal))
                {
                    throw new SettingAccessException($"{address} was not made by WinLevers, so it is not removed or replaced.");
                }

                Firewall(address).SetOwnRule(address.Path, value?.AsString() is { Length: > 0 } definition ? definition : null);
                return;

            case SettingStore.NetworkCategory:
                // Public or private only: a domain network's category is the
                // domain's to set, and "none" is not a category.
                if (!Guid.TryParse(address.Path, out var network) || value?.AsInteger() is not (0 or 1) || value.AsInteger() is not { } wanted)
                {
                    throw new SettingAccessException($"{address} can only be made public or private, not {Describe(value)}.");
                }

                Networks(address).SetCategory(network, (Network.NetworkCategory)wanted);
                return;

            case SettingStore.PowerSetting:
                var write = address.AsPower() ?? throw new SettingAccessException($"{address} is not a power setting.");

                // A power setting always has a value; "none" is not one the
                // plan can hold.
                // A DWORD holds 0 to 4294967295; read back signed, the top
                // half looks negative, and is still a value the plan can hold.
                var number = value?.Kind == RegistryValueKind.DWord ? unchecked((uint)(int)value.AsInteger()!.Value) : value?.AsInteger();

                if (number is null || number < 0 || number > uint.MaxValue)
                {
                    throw new SettingAccessException($"{address} cannot be set to {Describe(value)}.");
                }

                Power(address).Write(write.Subgroup, write.Setting, write.PluggedIn, (uint)number.Value);
                return;

            default:
                throw new SettingAccessException($"WinLevers cannot change {address}.");
        }
    }

    private IScheduledTaskStore Tasks(SettingAddress address) =>
        _tasks ?? throw new SettingAccessException($"Scheduled tasks are not available here, so {address} was not touched.");

    private IServiceStore Services(SettingAddress address) =>
        _services ?? throw new SettingAccessException($"Services are not available here, so {address} was not touched.");

    private IFirewallStore Firewall(SettingAddress address) =>
        _firewall ?? throw new SettingAccessException($"Windows Firewall is not available here, so {address} was not touched.");

    private Network.INetworkCategories Networks(SettingAddress address) =>
        _networks ?? throw new SettingAccessException($"Network categories are not available here, so {address} was not touched.");

    private IPowerSettings Power(SettingAddress address) =>
        _power ?? throw new SettingAccessException($"Power settings are not available here, so {address} was not touched.");

    private IBluetoothNameStore Bluetooth(SettingAddress address) =>
        _bluetooth ?? throw new SettingAccessException($"Bluetooth is not available here, so {address} was not touched.");

    private static string Describe(RegistryValue? value) =>
        value is null ? "nothing" : $"\"{value.AsString() ?? value.AsInteger()?.ToString() ?? value.Kind.ToString()}\"";
}
