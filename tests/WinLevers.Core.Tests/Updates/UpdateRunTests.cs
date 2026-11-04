using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Updates;

/// <summary>Running jobs one at a time, stopping between them, and the order they run in.</summary>
public class UpdateRunTests
{
    private static readonly UpdateJob Vlc = new(UpdateJobKind.Winget, "VideoLAN.VLC", "winget", "VLC");
    private static readonly UpdateJob Terminal = new(UpdateJobKind.Winget, "Microsoft.WindowsTerminal", "winget", "Terminal");
    private static readonly UpdateJob Cumulative = new(UpdateJobKind.WindowsUpdate, "6a2f1d6e-6d1e-4c39-9b1f-4c1b2d3e4f50", null, "2026-11 Cumulative Update");

    [Fact]
    public void EachJobIsReportedWhenItStartsAndWhenItEnds()
    {
        var reports = new List<UpdateOutcome>();

        var outcomes = UpdateRun.Execute([Vlc, Terminal], new Executor(), reports.Add, () => false);

        Assert.Equal([UpdateStatus.Updated, UpdateStatus.Updated], outcomes.Select(o => o.Status));
        Assert.Equal(
            [UpdateStatus.Running, UpdateStatus.Updated, UpdateStatus.Running, UpdateStatus.Updated],
            reports.Select(r => r.Status));
    }

    [Fact]
    public void EachNewPhaseIsPassedOnOnce()
    {
        var reports = new List<UpdateOutcome>();
        var executor = new Executor { Phases = ["Downloading…", "Downloading…", "Download checked", "Installing…"] };

        UpdateRun.Execute([Vlc], executor, reports.Add, () => false);

        Assert.Equal(
            ["Starting…", "Downloading…", "Download checked", "Installing…", "Updated."],
            reports.Select(r => r.Message));
    }

    [Fact]
    public void StoppingSkipsWhatHasNotStarted()
    {
        var executor = new Executor();
        var stop = false;

        var outcomes = UpdateRun.Execute([Vlc, Terminal, Cumulative], executor, o => stop |= o.Status == UpdateStatus.Updated, () => stop);

        Assert.Equal(["VideoLAN.VLC"], executor.Ran);
        Assert.Equal([UpdateStatus.Updated, UpdateStatus.Skipped, UpdateStatus.Skipped], outcomes.Select(o => o.Status));
    }

    [Fact]
    public void AnExecutorThatThrowsCostsOnlyItsOwnJob()
    {
        var executor = new Executor { Throws = "VideoLAN.VLC" };

        var outcomes = UpdateRun.Execute([Vlc, Terminal], executor, _ => { }, () => false);

        Assert.Equal(UpdateStatus.Failed, outcomes[0].Status);
        Assert.Equal(UpdateStatus.Updated, outcomes[1].Status);
    }

    [Fact]
    public void AppsComeFirstThenTheStoreThenWindows()
    {
        var ordered = UpdateRun.Order([Cumulative, Vlc, Terminal], askStore: true);

        Assert.Equal(
            [UpdateJobKind.Winget, UpdateJobKind.Winget, UpdateJobKind.StoreScan, UpdateJobKind.WindowsUpdate],
            ordered.Select(j => j.Kind));
        Assert.Equal(["VideoLAN.VLC", "Microsoft.WindowsTerminal"], ordered.Take(2).Select(j => j.Id));
    }

    [Fact]
    public void TheStoreIsAskedOnlyWhenWanted()
    {
        Assert.DoesNotContain(UpdateRun.Order([Vlc, UpdateJob.StoreScan], askStore: false), j => j.Kind == UpdateJobKind.StoreScan);
        Assert.Single(UpdateRun.Order([UpdateJob.StoreScan], askStore: true));
    }

    [Theory]
    [InlineData("VideoLAN.VLC", "winget", true)]
    [InlineData("Notepad++.Notepad++", "winget", true)]
    [InlineData("XP89DCGQ3K6VLD", "msstore", true)]
    [InlineData("--override", "winget", false)]
    [InlineData("Vendor.App --custom x", "winget", false)]
    [InlineData("Vendor.App", "https://evil.example/source", false)]
    [InlineData("", "winget", false)]
    public void TheHelperRunsOnlyWingetIdsFromWingetsOwnSources(string id, string source, bool allowed)
    {
        var refusal = UpdateRun.Refusal(new UpdateJob(UpdateJobKind.Winget, id, source, id));

        Assert.Equal(allowed, refusal is null);
    }

    [Fact]
    public void AWindowsUpdateIdMustBeAGuidAndTheStoreJobNamesNoApp()
    {
        Assert.Null(UpdateRun.Refusal(Cumulative));
        Assert.NotNull(UpdateRun.Refusal(Cumulative with { Id = "KB5031234" }));
        Assert.Null(UpdateRun.Refusal(UpdateJob.StoreScan));
        Assert.NotNull(UpdateRun.Refusal(UpdateJob.StoreScan with { Id = "XP89DCGQ3K6VLD" }));
    }

    [Fact]
    public async Task TheLocalInstallerUsesAFreshExecutorForEachRun()
    {
        var made = 0;
        var installer = new LocalUpdateInstaller(() => { made++; return new Executor(); });

        await installer.InstallAsync([Vlc], new Progress<UpdateOutcome>(), CancellationToken.None);
        await installer.InstallAsync([Vlc], new Progress<UpdateOutcome>(), CancellationToken.None);

        Assert.Equal(2, made);
    }

    private sealed class Executor : IUpdateExecutor
    {
        public List<string> Ran { get; } = [];

        public string? Throws { get; init; }

        public string[] Phases { get; init; } = [];

        public UpdateOutcome Run(UpdateJob job, Action<string> phase)
        {
            if (job.Id == Throws)
            {
                throw new InvalidOperationException("boom");
            }

            foreach (var text in Phases)
            {
                phase(text);
            }

            Ran.Add(job.Id);
            return new UpdateOutcome(job.Id, UpdateStatus.Updated, "Updated.");
        }
    }
}
