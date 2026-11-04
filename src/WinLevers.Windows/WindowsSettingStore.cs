using WinLevers.Core.Settings;
using WinLevers.Windows.Devices;
using WinLevers.Windows.Firewall;
using WinLevers.Windows.Network;
using WinLevers.Windows.Power;
using WinLevers.Windows.Registry;
using WinLevers.Windows.Services;
using WinLevers.Windows.Tasks;

namespace WinLevers.Windows;

/// <summary>The setting store over every part of Windows WinLevers changes.</summary>
/// <remarks>
/// One place that builds it, for the app, its administrator helper and the
/// command line alike, so a batch recorded by one can be put back by any:
/// registry values, scheduled tasks, services, Bluetooth names, firewall
/// rules, power settings and network categories.
/// </remarks>
public static class WindowsSettingStore
{
    /// <summary>A store over this machine.</summary>
    public static ISettingStore Create()
    {
        var registry = new WindowsRegistry();
        return new MachineSettings(registry, new WindowsScheduledTasks(), new WindowsServices(registry), new WindowsBluetoothNames(registry),
            new WindowsFirewall(), new WindowsPowerSettings(), new WindowsNetworkCategories());
    }
}
