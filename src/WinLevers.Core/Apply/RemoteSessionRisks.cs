using WinLevers.Core.Firewall;
using WinLevers.Core.Levers;
using WinLevers.Core.Network;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Apply;

/// <summary>The changes in a batch that would cut off a Remote Desktop session into this PC.</summary>
/// <remarks>
/// Someone running WinLevers over Remote Desktop who turns off the service,
/// blocks its port or makes the network public loses the session they are
/// working in, and putting it back needs someone at the PC. The preview names
/// these changes when the app runs in such a session; it does not refuse
/// them, because closing Remote Desktop is a reasonable thing to want.
/// </remarks>
public static class RemoteSessionRisks
{
    /// <summary>The Remote Desktop service's name.</summary>
    public const string RemoteDesktopService = "TermService";

    /// <summary>The firewall package that blocks Remote Desktop.</summary>
    public const string RemoteDesktopPackage = "remote-desktop";

    /// <summary>One line for each change that would cut a remote session, in plan order, without repeats.</summary>
    public static IReadOnlyList<string> Find(BatchPlan plan) =>
        [.. plan.Ops.Select(Describe).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>What a change would do to a remote session, or null when it leaves it alone.</summary>
    public static string? Describe(WriteOp op)
    {
        if (op.Address.Store == SettingStore.Service
            && op.Address.Path.Equals(RemoteDesktopService, StringComparison.OrdinalIgnoreCase)
            && op.NewValue == RegistryValue.String(ServiceStartTypes.Disabled))
        {
            return "Turning off the Remote Desktop service";
        }

        if (op.LeverId == FirewallPackages.LeverId
            && op.AppKey.Value == $"firewall-package:{RemoteDesktopPackage}"
            && op.NewValue is not null)
        {
            return "Blocking Remote Desktop in the firewall";
        }

        if (op.LeverId == FirewallPackages.RuleLeverId
            && op.AppDisplayName.Contains("Remote Desktop", StringComparison.OrdinalIgnoreCase)
            && op.NewValue == RegistryValue.DWord(0))
        {
            return $"Switching off the firewall rule “{op.AppDisplayName}”";
        }

        if (op.Address.Store == SettingStore.NetworkCategory
            && op.NewValue == RegistryValue.DWord((int)NetworkCategory.Public))
        {
            return $"Making {op.AppDisplayName} public, where the firewall may not let Remote Desktop in";
        }

        return null;
    }
}
