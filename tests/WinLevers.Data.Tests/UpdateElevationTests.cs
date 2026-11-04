using WinLevers.Core.Updates;
using WinLevers.Data.Elevation;
using WinLevers.Data.Updates;
using Xunit;

namespace WinLevers.Data.Tests;

/// <summary>The update helper's files: approved lists only, progress as it goes, and stopping.</summary>
public sealed class UpdateElevationTests : IDisposable
{
    private static readonly UpdateJob Vlc = new(UpdateJobKind.Winget, "VideoLAN.VLC", "winget", "VLC");
    private static readonly UpdateJob Terminal = new(UpdateJobKind.Winget, "Microsoft.WindowsTerminal", "winget", "Terminal");

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"winlevers-updates-{Guid.NewGuid():n}");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void AListOfJobsSurvivesTheRoundTrip()
    {
        var (path, hash) = ElevatedUpdateFile.Write([Vlc, UpdateJob.StoreScan], _dir);

        Assert.Equal([Vlc, UpdateJob.StoreScan], ElevatedUpdateFile.Read(path, hash));
    }

    [Fact]
    public void ClosingLaunchedAppsReachesTheHelper()
    {
        var (path, hash) = ElevatedUpdateFile.Write([Vlc with { CloseLaunchedApps = true }, Terminal], _dir);

        var jobs = ElevatedUpdateFile.Read(path, hash);

        Assert.True(jobs[0].CloseLaunchedApps);
        Assert.False(jobs[1].CloseLaunchedApps);
    }

    [Fact]
    public void AListChangedAfterApprovalIsRefusedAndNothingRuns()
    {
        var (path, hash) = ElevatedUpdateFile.Write([Vlc], _dir);
        File.WriteAllText(path, File.ReadAllText(path).Replace("VideoLAN.VLC", "Evil.Package", StringComparison.Ordinal));
        var executor = new Executor();

        Assert.Equal(ElevatedHelper.Refused, ElevatedUpdateHelper.Run([ElevatedUpdateFile.Flag, path, hash], executor, isElevated: true));

        Assert.Empty(executor.Ran);
        Assert.Contains("changed after they were approved", File.ReadAllText(ElevatedPlanFile.ErrorPath(path)));
    }

    [Fact]
    public void AJobThatSmugglesAnArgumentIsRefusedWhole()
    {
        var (path, hash) = ElevatedUpdateFile.Write([Vlc, Vlc with { Id = "--override" }], _dir);
        var executor = new Executor();

        Assert.Equal(ElevatedHelper.Refused, ElevatedUpdateHelper.Run([ElevatedUpdateFile.Flag, path, hash], executor, isElevated: true));

        Assert.Empty(executor.Ran);
    }

    [Fact]
    public void TheHelperRefusesToRunWithoutAdministratorRights()
    {
        var (path, hash) = ElevatedUpdateFile.Write([Vlc], _dir);

        Assert.Equal(ElevatedHelper.NotElevated, ElevatedUpdateHelper.Run([ElevatedUpdateFile.Flag, path, hash], new Executor(), isElevated: false));
    }

    [Fact]
    public void TheHelperReportsEachStartAndEnd()
    {
        var (path, hash) = ElevatedUpdateFile.Write([Vlc, Terminal], _dir);

        Assert.Equal(ElevatedHelper.Ok, ElevatedUpdateHelper.Run([ElevatedUpdateFile.Flag, path, hash], new Executor(), isElevated: true));

        Assert.Equal(
            [UpdateStatus.Running, UpdateStatus.Updated, UpdateStatus.Running, UpdateStatus.Updated],
            ElevatedUpdateFile.ReadOutcomes(path).Select(o => o.Status));
    }

    [Fact]
    public void AStopFileSkipsWhatHasNotStarted()
    {
        var (path, hash) = ElevatedUpdateFile.Write([Vlc, Terminal], _dir);
        var executor = new Executor { OnRun = () => File.WriteAllBytes(ElevatedUpdateFile.StopPath(path), []) };

        ElevatedUpdateHelper.Run([ElevatedUpdateFile.Flag, path, hash], executor, isElevated: true);

        Assert.Equal(["VideoLAN.VLC"], executor.Ran);
        Assert.Equal(UpdateStatus.Skipped, ElevatedUpdateFile.ReadOutcomes(path)[^1].Status);
    }

    [Fact]
    public void ALineTheHelperIsStillWritingIsLeftForTheNextRead()
    {
        var (path, _) = ElevatedUpdateFile.Write([Vlc], _dir);

        using (var writer = ElevatedUpdateFile.CreateOutcomes(path))
        {
            ElevatedUpdateFile.Append(writer, new UpdateOutcome(Vlc.Id, UpdateStatus.Running, "Updating VLC…"));
            writer.Write("{\"Id\":\"VideoLAN.VLC\",\"Sta");
        }

        Assert.Equal(UpdateStatus.Running, Assert.Single(ElevatedUpdateFile.ReadOutcomes(path)).Status);
    }

    [Fact]
    public void HoldsAreKeptBetweenVisits()
    {
        var file = Path.Combine(_dir, "held.json");

        new JsonUpdateHoldStore(file).Save(["App:VideoLAN.VLC", "Windows:6a2f1d6e-6d1e-4c39-9b1f-4c1b2d3e4f50"]);
        var held = new JsonUpdateHoldStore(file).Load();

        Assert.Equal(2, held.Count);
        Assert.Contains("app:videolan.vlc", held);
        Assert.Empty(new JsonUpdateHoldStore(Path.Combine(_dir, "missing.json")).Load());
    }

    [Fact]
    public void TheUpdateLogKeepsEveryEntryAndSkipsALineCutOff()
    {
        var file = Path.Combine(_dir, "update-log.jsonl");
        var log = new JsonlUpdateLog(file);
        var at = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

        log.Append(new UpdateLogEntry(at, "VLC media player", "VideoLAN.VLC", UpdateKind.App, "winget", "3.0.23", "3.0.24", UpdateStatus.Updated, "Updated.") { Took = TimeSpan.FromSeconds(42) });
        File.AppendAllText(file, "{\"FinishedUtc\":\"2026-11-03T12:01");
        File.AppendAllText(file, "\n");
        log.Append(new UpdateLogEntry(at.AddMinutes(2), "Cumulative", "6a2f1d6e-6d1e-4c39-9b1f-4c1b2d3e4f50", UpdateKind.Windows, "Windows Update", null, "KB5031234", UpdateStatus.RestartNeeded, "Installed. Restart the PC to finish."));

        var entries = new JsonlUpdateLog(file).Read();

        Assert.Equal(2, entries.Count);
        Assert.Equal(("3.0.23", "3.0.24", TimeSpan.FromSeconds(42)), (entries[0].FromVersion, entries[0].ToVersion, entries[0].Took));
        Assert.Equal(UpdateStatus.RestartNeeded, entries[1].Status);
        Assert.Null(entries[1].FromVersion);
        Assert.Empty(new JsonlUpdateLog(Path.Combine(_dir, "none.jsonl")).Read());
    }

    private sealed class Executor : IUpdateExecutor
    {
        public List<string> Ran { get; } = [];

        public Action? OnRun { get; init; }

        public UpdateOutcome Run(UpdateJob job, Action<string> phase)
        {
            Ran.Add(job.Id);
            OnRun?.Invoke();
            return new UpdateOutcome(job.Id, UpdateStatus.Updated, "Updated.");
        }
    }
}
