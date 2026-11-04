using WinLevers.Core.Apply;
using WinLevers.Core.Firewall;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Firewall;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Firewall area: the filters, switching rules, packages, and undoing both from History.</summary>
public sealed class FirewallViewModelTests : IDisposable
{
    private readonly InMemoryFirewall _firewall = new();
    private readonly InMemoryBlockedPrograms _programs = new();
    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();

    public FirewallViewModelTests()
    {
        _firewall.Add(Rule("Vendor sync", FirewallDirection.Out, FirewallAction.Allow, enabled: true));
        _firewall.Add(Rule("Game server", FirewallDirection.In, FirewallAction.Allow, enabled: false));
        _firewall.Add(Rule("Old block", FirewallDirection.In, FirewallAction.Block, enabled: true));
        _firewall.Add(Rule("Core Networking - DHCP", FirewallDirection.In, FirewallAction.Allow, enabled: true) with { IsBuiltIn = true });
    }

    public void Dispose() => _journal.Dispose();

    [Fact]
    public async Task BuiltInRulesAreHiddenUntilAsked()
    {
        var page = await Page();

        Assert.Equal(["Game server", "Old block", "Vendor sync"], page.Rows.Select(r => r.Name));
        Assert.Equal("3 rules · 1 built into Windows hidden", page.Status);

        page.HideBuiltIn = false;
        Assert.Equal(4, page.Rows.Count);
    }

    [Fact]
    public async Task TheFiltersNarrowByDirectionActionAndState()
    {
        var page = await Page();

        page.DirectionFilter = 2;
        Assert.Equal(["Vendor sync"], page.Rows.Select(r => r.Name));

        page.DirectionFilter = 0;
        page.OnlyBlocking = true;
        Assert.Equal(["Old block"], page.Rows.Select(r => r.Name));

        page.OnlyBlocking = false;
        page.OnlyOff = true;
        Assert.Equal(["Game server"], page.Rows.Select(r => r.Name));
    }

    [Fact]
    public async Task AFirewallOffForSomeNetworksIsPointedOut()
    {
        _firewall.State = new FirewallState(FirewallProfiles.Domain | FirewallProfiles.Private, FirewallProfiles.Public);

        var page = await Page();

        Assert.True(page.IsPartlyOff);
        Assert.Equal("Windows Firewall is off for Public networks. This PC is on a Public network.", page.StateText);
    }

    [Fact]
    public async Task ASwitchIsWrittenAndUndoneFromHistory()
    {
        var page = await Page();
        page.Rows.Single(r => r.Name == "Vendor sync").IsTicked = true;
        var service = Service();

        var applied = service.Apply(page.PlanSwitch(on: false));
        await page.RefreshAsync();

        Assert.Equal(1, applied.OkCount);
        Assert.Equal("Off", page.Rows.Single(r => r.Name == "Vendor sync").StateLabel);

        service.Revert(applied.BatchId, service.PlanRevert(applied.BatchId));
        await page.RefreshAsync();

        Assert.Equal("On", page.Rows.Single(r => r.Name == "Vendor sync").StateLabel);
    }

    [Fact]
    public async Task APackageIsAppliedThenUndoneFromHistory()
    {
        var page = await Page();
        var rdp = page.Packages.Single(p => p.Package.Id == "remote-desktop");
        var service = Service();

        var applied = service.Apply(page.PlanApply(rdp));
        await page.RefreshAsync();

        Assert.Equal(2, applied.OkCount);
        Assert.Equal(PackageState.Applied, page.Packages.Single(p => p.Package.Id == "remote-desktop").State);
        Assert.Contains(page.Rows, r => r.Rule.IsWinLevers && r.GroupText == "Added by WinLevers");

        service.Revert(applied.BatchId, service.PlanRevert(applied.BatchId));
        await page.RefreshAsync();

        Assert.Equal(PackageState.NotApplied, page.Packages.Single(p => p.Package.Id == "remote-desktop").State);
        Assert.DoesNotContain(page.Rows, r => r.Rule.IsWinLevers);
    }

    [Fact]
    public async Task RemovingAPackageTakesOutItsRulesAndNothingElse()
    {
        var page = await Page();
        var service = Service();
        service.Apply(page.PlanApply(page.Packages.Single(p => p.Package.Id == "remote-desktop")));
        await page.RefreshAsync();

        var removed = service.Apply(page.PlanRemove(page.Packages.Single(p => p.Package.Id == "remote-desktop")));
        await page.RefreshAsync();

        Assert.Equal(2, removed.OkCount);
        Assert.Equal(3, page.Rows.Count);
    }

    [Fact]
    public async Task AProgramPackageIsKeptAndCanBeDeletedOnlyWhileNotApplied()
    {
        var page = await Page();

        var row = page.AddProgram(@"C:\Games\game.exe", inbound: false);

        Assert.Single(_programs.Load());
        Assert.Equal("Made by you", row.MadeBy);
        Assert.True(row.CanDelete);

        Service().Apply(page.PlanApply(row));
        await page.RefreshAsync();
        var applied = page.Packages.Single(p => p.Package.Id == row.Package.Id);

        Assert.False(applied.CanDelete);
        Assert.False(page.DeleteProgram(applied));
        Assert.Single(_programs.Load());
    }

    [Fact]
    public async Task ShippedPackagesCannotBeDeleted()
    {
        var page = await Page();

        Assert.False(page.DeleteProgram(page.Packages[0]));
        Assert.Equal(FirewallPackages.BuiltIn.Count, page.Packages.Count);
    }

    [Fact]
    public async Task TheReportHasTheStateTheRulesAndThePackages()
    {
        var page = await Page();

        var tables = page.ReportTables();

        Assert.Equal(["Firewall", "Firewall rules", "Packages"], tables.Select(t => t.Title));
        Assert.Equal(3, tables[1].Rows.Count);
        Assert.Contains(tables[2].Rows, r => r[0] == "Block Remote Desktop into this PC" && r[2] == "Not applied");
    }

    private async Task<FirewallViewModel> Page()
    {
        var page = new FirewallViewModel(_firewall, _programs);
        await page.ShowAsync();
        return page;
    }

    private ApplyService Service() =>
        new(new MachineSettings(new InMemoryRegistry(), firewall: _firewall), _journal, new NoSnapshots(), elevated: null);

    private static FirewallRule Rule(string name, FirewallDirection direction, FirewallAction action, bool enabled) =>
        new(FirewallRules.Key(name, direction), name, "Vendor", direction, action, enabled, FirewallProfiles.All,
            @"C:\Vendor\app.exe", string.Empty, FirewallRules.Tcp, "27015", string.Empty, "*");

    private sealed class NoSnapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "memory://snapshot";
    }
}
