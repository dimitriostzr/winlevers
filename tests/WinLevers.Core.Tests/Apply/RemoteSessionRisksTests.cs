using WinLevers.Core.Apply;
using WinLevers.Core.Firewall;
using WinLevers.Core.Network;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using Xunit;

namespace WinLevers.Core.Tests.Apply;

/// <summary>Which changes the preview names as ending a Remote Desktop session, built from the real planners.</summary>
public class RemoteSessionRisksTests
{
    private static readonly FirewallPackage Rdp = FirewallPackages.BuiltIn.Single(p => p.Id == RemoteSessionRisks.RemoteDesktopPackage);

    private static MachineSettings Store()
    {
        var services = new InMemoryServices();
        services.Add("TermService", ServiceStartTypes.Manual);
        services.Add("DiagTrack", ServiceStartTypes.Automatic);
        return new MachineSettings(new InMemoryRegistry(), services: services);
    }

    private static Tweak Tweak(string id) => TweakCatalog.All.Single(t => t.Id == id);

    [Fact]
    public void TurningOffTheRemoteDesktopServiceIsNamed()
    {
        var plan = TweakPlanner.Plan([Tweak("services.remotedesktop")], on: true, Store());

        Assert.Equal(["Turning off the Remote Desktop service"], RemoteSessionRisks.Find(plan));
    }

    [Fact]
    public void PuttingTheServiceBackIsNot()
    {
        var services = new InMemoryServices();
        services.Add("TermService", ServiceStartTypes.Disabled);
        var off = TweakPlanner.Plan([Tweak("services.remotedesktop")], on: false, new MachineSettings(new InMemoryRegistry(), services: services));

        Assert.NotEmpty(off.Ops);
        Assert.Empty(RemoteSessionRisks.Find(off));
    }

    [Fact]
    public void OtherServicesAreNotNamed()
    {
        var plan = TweakPlanner.Plan([Tweak("services.telemetry")], on: true, Store());

        Assert.NotEmpty(plan.Ops);
        Assert.Empty(RemoteSessionRisks.Find(plan));
    }

    [Fact]
    public void TheRemoteDesktopFirewallPackageIsNamedOnceAndRemovingItIsNot()
    {
        var none = new Dictionary<string, string>();
        var apply = FirewallPackages.PlanApply(Rdp, none.GetValueOrDefault);

        Assert.True(apply.Ops.Count > 1);
        Assert.Equal(["Blocking Remote Desktop in the firewall"], RemoteSessionRisks.Find(apply));

        var all = Rdp.Rules.ToDictionary(r => r.Name, r => r.Serialize());
        Assert.Empty(RemoteSessionRisks.Find(FirewallPackages.PlanRemove(Rdp, all.GetValueOrDefault)));

        var other = FirewallPackages.BuiltIn.First(p => p.Id != Rdp.Id);
        Assert.Empty(RemoteSessionRisks.Find(FirewallPackages.PlanApply(other, none.GetValueOrDefault)));
    }

    [Fact]
    public void SwitchingOffARemoteDesktopRuleIsNamedAndSwitchingItOnIsNot()
    {
        var rdp = Rule("Remote Desktop - User Mode (TCP-In)", enabled: true);
        var web = Rule("Vendor sync", enabled: true);

        Assert.Equal(["Switching off the firewall rule “Remote Desktop - User Mode (TCP-In)”"],
            RemoteSessionRisks.Find(FirewallPackages.PlanSwitch([rdp, web], on: false)));
        Assert.Empty(RemoteSessionRisks.Find(FirewallPackages.PlanSwitch([rdp with { Enabled = false }], on: true)));
    }

    [Fact]
    public void MakingANetworkPublicIsNamedAndMakingItPrivateIsNot()
    {
        var home = new KnownNetwork(Guid.NewGuid(), "Home", "Home", NetworkCategory.Private, true, null, null);
        var cafe = new KnownNetwork(Guid.NewGuid(), "Cafe", "Cafe", NetworkCategory.Public, false, null, null);

        Assert.Equal(["Making Home public, where the firewall may not let Remote Desktop in"],
            RemoteSessionRisks.Find(NetworkCategories.Plan([(home, NetworkCategory.Public)])));
        Assert.Empty(RemoteSessionRisks.Find(NetworkCategories.Plan([(cafe, NetworkCategory.Private)])));
    }

    private static FirewallRule Rule(string name, bool enabled) =>
        new(FirewallRules.Key(name), name, "Remote Desktop", FirewallDirection.In, FirewallAction.Allow, enabled,
            FirewallProfiles.All, "System", string.Empty, FirewallRules.Tcp, "3389", string.Empty, "*");
}
