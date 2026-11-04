using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Programs;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Updates;
using Xunit;

namespace WinLevers.Presentation.Tests.Updates;

/// <summary>The What updates changed page.</summary>
public class UpdateDecoderViewModelTests
{
    private const string Key = @"Software\Test";

    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryRegistry _registry = new();

    [Fact]
    public async Task ASettingResetAfterTheLastUpdateIsTickedToPutBack()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Key, "Ads", RegistryValue.DWord(1));

        var set = new JournaledWrite(Now.AddDays(-20), BatchKind.Apply, false, new ChangeResult(
            new WriteOp("tweak.ads", new AppKey("tweak:ads"), "No ads", LeverScope.User, $@"HKCU\{Key}", SettingAddress.Registry(RegistryHive.CurrentUser, Key, "Ads"), null, RegistryValue.DWord(0)),
            ChangeStatus.Applied, null, null));

        var page = new UpdateDecoderViewModel(
            new History(
                new InstalledUpdate(Now.AddDays(-2), "Cumulative Update for Windows 11 (KB5044284)", InstalledUpdateKind.Windows, true),
                new InstalledUpdate(Now.AddHours(-1), "Security Intelligence Update for Microsoft Defender Antivirus", InstalledUpdateKind.Defender, true),
                new InstalledUpdate(Now.AddDays(-90), "Old update", InstalledUpdateKind.Windows, true)),
            () => [set],
            new MachineSettings(_registry),
            new InMemoryUpdateLog(),
            new Programs(),
            () => [],
            new StartupStore(),
            defaultsChanged: () => 2);

        await page.RefreshAsync(Now);

        Assert.Equal(Now.AddDays(-2), page.LastUpdate);
        Assert.Equal(2, page.Updates.Count);
        var drift = Assert.Single(page.Drifts);
        Assert.True(drift.AfterUpdate);
        Assert.True(page.HasDrifts);
        Assert.Contains("2 days ago", page.Headline);
        Assert.Contains("2 default apps", page.Elsewhere);

        Assert.Single(page.PlanPutBack().Ops);
        drift.IsTicked = false;
        Assert.Empty(page.PlanPutBack().Ops);
    }

    private sealed class History(params InstalledUpdate[] updates) : IUpdateHistory
    {
        public Task<IReadOnlyList<InstalledUpdate>> ReadAsync(int limit, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<InstalledUpdate>>(updates);
    }

    private sealed class Programs : IProgramInventory
    {
        public Task<(IReadOnlyList<InstalledProgram> Programs, IReadOnlyList<string> Problems)> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<(IReadOnlyList<InstalledProgram>, IReadOnlyList<string>)>(([], []));
    }

    private sealed class StartupStore : IStartupHistoryStore
    {
        public StartupHistory Load() => StartupHistory.Empty;

        public void Save(StartupHistory history)
        {
        }
    }
}
