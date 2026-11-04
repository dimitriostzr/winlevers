using WinLevers.Core.Firewall;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;

namespace WinLevers.Presentation;

/// <summary>A recorded value in words, for the preview and History.</summary>
/// <remarks>
/// The journal holds raw values, which is what a revert needs. A person needs
/// "On → Off", not "Binary → Binary" for a StartupApproved switch or "0 → 1"
/// for a task, so the lever that wrote the value decides how it reads.
/// </remarks>
public static class ChangeLabel
{
    /// <summary>The words for one value a lever wrote or replaced. Null means absent.</summary>
    public static string For(string leverId, RegistryValue? value) => leverId switch
    {
        "startup.run" or "startup.folder" => StartupApproved.IsDisabled(value) ? "Off" : "On",
        "startup.task" => value?.AsInteger() switch
        {
            0 => "Off",
            1 => "On",
            _ => "Not there",
        },
        "startup.shellext" => value is null ? "On" : "Blocked",
        FirewallPackages.RuleLeverId => value?.AsInteger() switch
        {
            0 => "Off",
            1 => "On",
            _ => "Not there",
        },
        FirewallPackages.LeverId => value?.AsString() switch
        {
            null => "Not there",
            "" => "There, changed outside WinLevers",
            _ => "Added",
        },
        "startup.service" => value?.AsString() switch
        {
            ServiceStartTypes.AutomaticDelayed => "Automatic (delayed)",
            { } startType => startType,
            null => "Not there",
        },
        _ => value is null ? "Not set" : LeverValueLabel.For(value.AsString() ?? value.Kind.ToString()),
    };
}
