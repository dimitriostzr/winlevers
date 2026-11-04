using WinLevers.Core.Firewall;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using Xunit;

namespace WinLevers.Core.Tests.Firewall;

/// <summary>Rule definitions, keys, the shipped packages, and the batches they become.</summary>
public class FirewallPackagesTests
{
    private static readonly FirewallPackage Rdp = FirewallPackages.BuiltIn.Single(p => p.Id == "remote-desktop");

    [Fact]
    public void ADefinitionSurvivesTheDescriptionRoundTrip()
    {
        var spec = Rdp.Rules[0];

        var description = FirewallRules.DescriptionFor(spec);

        Assert.StartsWith(spec.Description!, description);
        Assert.Equal(spec.Serialize(), FirewallRules.DefinitionIn(description));
        Assert.Equal(spec with { Description = null }, FirewallRuleSpec.Parse(FirewallRules.DefinitionIn(description)));
    }

    [Fact]
    public void TheSentenceIsNotPartOfTheDefinition()
    {
        var spec = Rdp.Rules[0];

        Assert.DoesNotContain(spec.Description!, spec.Serialize());
        Assert.Equal(spec.Serialize(), (spec with { Description = "Something else." }).Serialize());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Allow inbound mDNS traffic.")]
    [InlineData("Ends with a bracket]")]
    public void ADescriptionWithoutADefinitionHasNone(string? description)
    {
        Assert.Null(FirewallRules.DefinitionIn(description));
    }

    [Fact]
    public void RulesThatShareANameButNotAProgramHaveDifferentKeys()
    {
        var edge = FirewallRules.Key("Microsoft Edge (mDNS-In)", 1, 1, @"C:\Edge\msedge.exe", null, 17, "5353");
        var webView = FirewallRules.Key("Microsoft Edge (mDNS-In)", 1, 1, @"C:\EdgeWebView\msedgewebview2.exe", null, 17, "5353");

        Assert.NotEqual(edge, webView);
        Assert.Equal(edge, FirewallRules.Key("Microsoft Edge (mDNS-In)", 1, 1, @"C:\Edge\msedge.exe", null, 17, "5353"));
    }

    [Fact]
    public void EveryShippedRuleBlocksIsNamedForWinLeversAndIsUnique()
    {
        var rules = FirewallPackages.BuiltIn.SelectMany(p => p.Rules).ToList();

        Assert.All(rules, r => Assert.Equal(FirewallAction.Block, r.Action));
        Assert.All(rules, r => Assert.StartsWith(FirewallRules.NamePrefix, r.Name));
        Assert.Equal(rules.Count, rules.Select(r => r.Name).Distinct().Count());
        Assert.Equal(FirewallPackages.BuiltIn.Count, FirewallPackages.BuiltIn.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void TheSmbPackageReachesOnlyInternetAddresses()
    {
        var smb = Assert.Single(FirewallPackages.BuiltIn.Single(p => p.Id == "smb-to-internet").Rules);

        Assert.Equal("445,139", smb.RemotePorts);
        Assert.DoesNotContain("10.0.0.0", smb.RemoteAddresses);
        Assert.DoesNotContain("192.168.", smb.RemoteAddresses!.Split(',').Where(r => r.StartsWith("192.168", StringComparison.Ordinal)));
        Assert.Contains("192.169.0.0-223.255.255.255", smb.RemoteAddresses);
        Assert.Contains("2000::/3", smb.RemoteAddresses);
    }

    [Fact]
    public void AProgramPackageBlocksItOutAndOptionallyIn()
    {
        var outOnly = FirewallPackages.BlockProgram(@"C:\Games\game.exe", inbound: false);
        var both = FirewallPackages.BlockProgram(@"C:\Games\game.exe", inbound: true);

        Assert.Equal(FirewallDirection.Out, Assert.Single(outOnly.Rules).Direction);
        Assert.Equal([FirewallDirection.Out, FirewallDirection.In], both.Rules.Select(r => r.Direction));
        Assert.All(both.Rules, r => Assert.Equal(@"C:\Games\game.exe", r.Program));
        Assert.False(both.IsBuiltIn);
        Assert.Equal(both.Id, FirewallPackages.BlockProgram(@"c:\games\GAME.exe", inbound: true).Id);
        Assert.StartsWith("block-game-", both.Id);
    }

    [Theory]
    [InlineData("game.exe")]
    [InlineData(@"C:\Games\readme.txt")]
    [InlineData("  ")]
    public void OnlyAFullPathToAProgramMakesAPackage(string path)
    {
        Assert.Throws<ArgumentException>(() => FirewallPackages.BlockProgram(path, inbound: false));
    }

    [Fact]
    public void APackageIsAppliedOnlyWhenEveryRuleIsThereAsDefined()
    {
        var current = new Dictionary<string, string>();
        string? Current(string name) => current.GetValueOrDefault(name);

        Assert.Equal(PackageState.NotApplied, FirewallPackages.StateOf(Rdp, Current));

        current[Rdp.Rules[0].Name] = Rdp.Rules[0].Serialize();
        Assert.Equal(PackageState.Partly, FirewallPackages.StateOf(Rdp, Current));

        current[Rdp.Rules[1].Name] = Rdp.Rules[1].Serialize();
        Assert.Equal(PackageState.Applied, FirewallPackages.StateOf(Rdp, Current));

        current[Rdp.Rules[1].Name] = string.Empty;
        Assert.Equal(PackageState.Partly, FirewallPackages.StateOf(Rdp, Current));
    }

    [Fact]
    public void ApplyingAddsWhatIsMissingAndReplacesWhatDiffers()
    {
        var current = new Dictionary<string, string> { [Rdp.Rules[0].Name] = Rdp.Rules[0].Serialize(), [Rdp.Rules[1].Name] = string.Empty };

        var plan = FirewallPackages.PlanApply(Rdp, current.GetValueOrDefault);

        var op = Assert.Single(plan.Ops);
        Assert.Equal(SettingAddress.FirewallOwnRule(Rdp.Rules[1].Name), op.Address);
        Assert.Equal(RegistryValue.String(string.Empty), op.OldValue);
        Assert.Equal(Rdp.Rules[1].Serialize(), op.NewValue?.AsString());
        Assert.Equal(WinLevers.Core.Levers.LeverScope.Machine, op.Scope);
        Assert.Single(plan.Rejections);
    }

    [Fact]
    public void RemovingTakesOutOnlyTheRulesThatAreThere()
    {
        var current = new Dictionary<string, string> { [Rdp.Rules[0].Name] = Rdp.Rules[0].Serialize() };

        var op = Assert.Single(FirewallPackages.PlanRemove(Rdp, current.GetValueOrDefault).Ops);

        Assert.Equal(Rdp.Rules[0].Name, op.Address.Path);
        Assert.Null(op.NewValue);
    }

    [Fact]
    public void SwitchingSkipsRulesAlreadyThere()
    {
        var on = Rule("a", enabled: true);
        var off = Rule("b", enabled: false);

        var plan = FirewallPackages.PlanSwitch([on, off], on: false);

        var op = Assert.Single(plan.Ops);
        Assert.Equal(SettingAddress.FirewallRuleEnabled(on.Key), op.Address);
        Assert.Equal(RegistryValue.DWord(1), op.OldValue);
        Assert.Equal(RegistryValue.DWord(0), op.NewValue);
        Assert.Equal("Already off.", Assert.Single(plan.Rejections).Detail);
    }

    [Fact]
    public void TheStoreCreatesAndRemovesOnlyRulesNamedForWinLevers()
    {
        var firewall = new InMemoryFirewall();
        var store = new MachineSettings(new InMemoryRegistry(), firewall: firewall);
        var spec = Rdp.Rules[0];

        store.Write(SettingAddress.FirewallOwnRule(spec.Name), RegistryValue.String(spec.Serialize()));
        Assert.Equal(spec.Serialize(), store.Read(SettingAddress.FirewallOwnRule(spec.Name))?.AsString());

        store.Write(SettingAddress.FirewallOwnRule(spec.Name), null);
        Assert.Null(store.Read(SettingAddress.FirewallOwnRule(spec.Name)));

        Assert.Throws<SettingAccessException>(() => store.Write(SettingAddress.FirewallOwnRule("Remote Desktop - User Mode (TCP-In)"), null));
    }

    [Fact]
    public void AnExistingRuleIsOnlyEverSwitched()
    {
        var firewall = new InMemoryFirewall();
        var rule = Rule("Vendor sync", enabled: true);
        firewall.Add(rule);
        var store = new MachineSettings(new InMemoryRegistry(), firewall: firewall);
        var address = SettingAddress.FirewallRuleEnabled(rule.Key);

        store.Write(address, RegistryValue.DWord(0));

        Assert.Equal(RegistryValue.DWord(0), store.Read(address));
        Assert.Throws<SettingAccessException>(() => store.Write(address, null));
    }

    private static FirewallRule Rule(string name, bool enabled) =>
        new(FirewallRules.Key(name), name, "Vendor", FirewallDirection.Out, FirewallAction.Allow, enabled,
            FirewallProfiles.All, @"C:\Vendor\sync.exe", string.Empty, FirewallRules.Tcp, string.Empty, "443", "*");
}
