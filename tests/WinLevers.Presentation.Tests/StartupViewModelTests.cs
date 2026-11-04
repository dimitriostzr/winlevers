using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Startup;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Startup area's pages, filters, new marks and the switch.</summary>
public class StartupViewModelTests
{
    private readonly History _history = new();

    private StartupScan _scan = new(
    [
        Item("run:tray", StartupKind.RunKey, "Tray", "Vendor Ltd"),
        Item("run:onedrive", StartupKind.RunKey, "OneDrive", "Microsoft Corporation"),
        Item("task:updater", StartupKind.ScheduledTask, "Updater", "Vendor Ltd"),
        Item("service:svc", StartupKind.Service, "Vendor Service", "Vendor Ltd"),
    ], []);

    [Fact]
    public void EachPageShowsItsOwnKindAndMicrosoftIsHiddenByDefault()
    {
        var area = Area();

        Assert.Equal(["Tray"], area.Rows.Select(r => r.Name));

        area.HideMicrosoft = false;
        Assert.Equal(["Tray", "OneDrive"], area.Rows.Select(r => r.Name));

        area.Page = LensKind.StartupTasks;
        Assert.Equal(["Updater"], area.Rows.Select(r => r.Name));
    }

    [Fact]
    public void WhatAppearedSinceTheLastCheckIsMarkedAndCanBeShownAlone()
    {
        Area();
        _scan = _scan with { Items = [.. _scan.Items, Item("run:fresh", StartupKind.RunKey, "Fresh", "Someone")] };

        var area = Area();

        Assert.True(area.Rows.Single(r => r.Name == "Fresh").IsNew);
        Assert.Contains("1 new (Fresh)", area.Changes);

        area.OnlyNew = true;
        Assert.Equal(["Fresh"], area.Rows.Select(r => r.Name));
    }

    [Fact]
    public void TheFirstCheckSaysSoInsteadOfCallingEverythingNew()
    {
        var area = Area();

        Assert.StartsWith("First check", area.Changes);
        Assert.DoesNotContain(area.Rows, r => r.IsNew);
    }

    [Fact]
    public void SwitchingOffPlansOnlyTheTickedRows()
    {
        var area = Area();
        area.HideMicrosoft = false;
        area.Rows.Single(r => r.Name == "Tray").IsTicked = true;

        Assert.True(area.HasTicked);
        var op = Assert.Single(area.PlanTicked(StartupState.Disabled).Ops);
        Assert.Equal("startup.run", op.LeverId);
        Assert.Equal("Tray", op.AppDisplayName);
    }

    [Fact]
    public void ThePreviewAndHistoryReadStartupValuesAsWords()
    {
        Assert.Equal("On", ChangeLabel.For("startup.run", null));
        Assert.Equal("Off", ChangeLabel.For("startup.run", StartupApproved.Disabled(DateTimeOffset.UnixEpoch)));
        Assert.Equal("Off", ChangeLabel.For("startup.task", RegistryValue.DWord(0)));
        Assert.Equal("Blocked", ChangeLabel.For("startup.shellext", RegistryValue.String(string.Empty)));
        Assert.Equal("Automatic (delayed)", ChangeLabel.For("startup.service", RegistryValue.String(ServiceStartTypes.AutomaticDelayed)));
        Assert.Equal("Not set", ChangeLabel.For("permission.camera", null));
    }

    [Fact]
    public void APlanOfStartupItemsIsCountedAsItemsNotApps()
    {
        var area = Area();
        area.HideMicrosoft = false;
        area.TickAll();

        Assert.Equal("2 startup items will change", PreviewSummary.Describe(area.PlanTicked(StartupState.Disabled)));
    }

    private StartupViewModel Area()
    {
        var area = new StartupViewModel(new StartupService(() => _scan, _history));
        area.ShowAsync(LensKind.StartupSignIn).GetAwaiter().GetResult();
        return area;
    }

    private static StartupItem Item(string id, StartupKind kind, string name, string signer) =>
        new(id, kind, name, "Somewhere", $@"C:\{name}.exe", $@"C:\{name}.exe", StartupState.Enabled,
            new StartupSwitch(SettingAddress.Registry(RegistryHive.CurrentUser, StartupApproved.Run, name), LeverScope.User,
                StartupApproved.Disabled(DateTimeOffset.UnixEpoch), StartupApproved.Enabled, null))
        {
            File = new FileFacts($@"C:\{name}.exe", SignatureState.Verified, signer, null, null, null),
        };

    private sealed class History : IStartupHistoryStore
    {
        private StartupHistory _saved = StartupHistory.Empty;

        public StartupHistory Load() => _saved;

        public void Save(StartupHistory history) => _saved = history;
    }
}
