using WinLevers.Core.Updates;
using WinLevers.Presentation.Notifications;
using WinLevers.Presentation.Updates;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Updates page: one list from both sources, holds, the plan, and a run.</summary>
public class UpdatesViewModelTests
{
    private const string CumulativeId = "6a2f1d6e-6d1e-4c39-9b1f-4c1b2d3e4f50";
    private const string DriverId = "0b0e7f4c-1111-4c39-9b1f-4c1b2d3e4f50";

    private readonly Finder _apps = new(new UpdateScan(
    [
        new(UpdateKind.App, "VideoLAN.VLC", "VLC media player", "3.0.23", "3.0.24", "winget"),
        new(UpdateKind.Store, "XP89DCGQ3K6VLD", "PowerToys", "0.84.0", "0.102.3001.0", "msstore"),
        new(UpdateKind.App, "Notepad++.Notepad++", "Notepad++", "8.8.8", "8.9.8.1", "winget"),
    ], Note: "3 more installed apps have versions winget cannot tell, so they are not listed."));

    private readonly Finder _windows = new(new UpdateScan(
    [
        new(UpdateKind.Windows, CumulativeId, "2026-11 Cumulative Update", null, "KB5031234", "Windows Update") { MayRestart = true },
        new(UpdateKind.Windows, DriverId, "Contoso - Display", null, string.Empty, "Windows Update") { IsOptional = true },
    ]));

    private static readonly DateTimeOffset Noon = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly Installer _installer = new();
    private readonly InMemoryUpdateHolds _holds = new();
    private readonly InMemoryUpdateLog _log = new();
    private readonly Clock _clock = new(Noon);
    private readonly Sink _sink = new();
    private readonly NotificationSettings _notify = new() { UpdateEach = true, OnlyInBackground = false };

    [Fact]
    public async Task BothSourcesAreListedAppsFirstThenStoreThenWindows()
    {
        var page = await Page();

        Assert.Equal(["Notepad++", "VLC media player", "PowerToys", "2026-11 Cumulative Update", "Contoso - Display"], page.Rows.Select(r => r.Name));
        Assert.Equal("Updates for 2 apps, 1 Store app, 2 Windows updates", page.Status);
        Assert.Contains("cannot tell", page.Notes);
    }

    [Fact]
    public async Task OptionalUpdatesStartUnticked()
    {
        var page = await Page();

        Assert.False(page.Rows.Single(r => r.Update.Id == DriverId).IsChecked);
        Assert.Equal(4, page.SelectedCount);
        Assert.Equal("Update 4", page.UpdateLabel);
    }

    [Fact]
    public async Task ASourceThatFailsIsReportedAndTheOtherStillListed()
    {
        _windows.Scan = UpdateScan.Failed("Windows Update could not be checked: this PC cannot reach Windows Update.");

        var page = await Page();

        Assert.True(page.HasProblems);
        Assert.Contains("cannot reach", page.Problems);
        Assert.Equal(3, page.Rows.Count);
    }

    [Fact]
    public async Task AHeldUpdateIsUntickedHiddenAndRemembered()
    {
        var page = await Page();
        var vlc = page.Rows.Single(r => r.Update.Id == "VideoLAN.VLC");

        page.Hold(vlc, true);

        Assert.DoesNotContain(page.Rows, r => r.Update.Id == "VideoLAN.VLC");
        Assert.Contains("App:VideoLAN.VLC", _holds.Load());
        Assert.EndsWith("1 held", page.Status);

        var again = await Page();
        Assert.DoesNotContain(again.Rows, r => r.Update.Id == "VideoLAN.VLC");

        again.ShowHeld = true;
        var held = again.Rows.Single(r => r.Update.Id == "VideoLAN.VLC");
        Assert.False(held.IsChecked);
        Assert.Equal("Release", held.HoldLabel);
    }

    [Fact]
    public async Task SelectAllLeavesHeldUpdatesAlone()
    {
        _holds.Save(["App:VideoLAN.VLC"]);
        var page = await Page();
        page.ShowHeld = true;

        page.SelectAll(true);

        Assert.False(page.Rows.Single(r => r.Update.Id == "VideoLAN.VLC").IsChecked);
        Assert.Equal(4, page.SelectedCount);
    }

    [Fact]
    public async Task ThePlanRunsAppsThenTheStoreThenWindows()
    {
        var page = await Page();

        var jobs = page.PlanJobs();

        Assert.Equal(
            ["Notepad++.Notepad++", "VideoLAN.VLC", "XP89DCGQ3K6VLD", UpdateJob.AllStoreApps, CumulativeId],
            jobs.Select(j => j.Id));
        Assert.Equal("msstore", jobs[2].Source);
    }

    [Fact]
    public async Task TheConfirmationSaysItCannotBeUndoneAndMentionsARestart()
    {
        var page = await Page();

        var text = page.ConfirmText(page.PlanJobs());

        Assert.Contains("3 apps are updated with winget", text);
        Assert.Contains("cannot be undone", text);
        Assert.Contains("restart", text);
        Assert.Contains("asks once for administrator rights", text);
    }

    [Fact]
    public async Task WithNothingTickedTheButtonOnlyAsksTheStore()
    {
        var page = await Page();
        page.SelectAll(false);

        Assert.True(page.CanUpdate);
        Assert.Equal("Ask the Store to update", page.UpdateLabel);
        Assert.Equal([UpdateJobKind.StoreScan], page.PlanJobs().Select(j => j.Kind));

        page.AskStore = false;
        Assert.False(page.CanUpdate);
    }

    [Fact]
    public async Task ARunPutsEachOutcomeOnItsRowAndUnticksWhatWentIn()
    {
        _installer.Outcomes["VideoLAN.VLC"] = new("VideoLAN.VLC", UpdateStatus.Failed, "The app is running. Close it and try again.");
        _installer.Outcomes[CumulativeId] = new(CumulativeId, UpdateStatus.RestartNeeded, "Installed. Restart the PC to finish.");
        var page = await Page();

        await page.UpdateAsync(page.PlanJobs());

        var vlc = page.Rows.Single(r => r.Update.Id == "VideoLAN.VLC");
        Assert.True(vlc.IsChecked);
        Assert.Equal(StateTone.Negative, vlc.OutcomeTone);
        Assert.False(page.Rows.Single(r => r.Update.Id == "Notepad++.Notepad++").IsChecked);
        Assert.Equal(StateTone.Caution, page.Rows.Single(r => r.Update.Id == CumulativeId).OutcomeTone);
        Assert.StartsWith("2 updated, 1 needs a restart to finish, the Store is updating in the background, 1 failed", page.Status);
        Assert.False(page.IsUpdating);
    }

    [Fact]
    public async Task StoppingIsPassedToTheInstaller()
    {
        var page = await Page();
        _installer.OnInstall = page.Stop;

        await page.UpdateAsync(page.PlanJobs());

        Assert.True(_installer.WasStopped);
    }

    [Fact]
    public async Task TheReportListsEveryUpdateWithItsVersions()
    {
        var page = await Page();

        var table = page.CsvTable();

        Assert.Equal(5, table.Rows.Count);
        Assert.Equal(["VLC media player", "App", "3.0.23", "3.0.24", "Patch", "winget"], table.Rows[1].Take(6));
        Assert.Equal(2, page.ReportTables().Count);
    }

    private async Task<UpdatesViewModel> Page()
    {
        var page = new UpdatesViewModel(_apps, _windows, _installer, _holds, _log, new AppNotifier(_sink, () => _notify, () => false), _clock);
        await page.ShowAsync();
        return page;
    }

    [Fact]
    public async Task VersionGapsAreColouredRedForMajorAndOrangeForMinor()
    {
        _apps.Scan = new UpdateScan(
        [
            new(UpdateKind.App, "Google.AntigravityIDE", "Antigravity", "1.16.5", "2.5.5", "winget"),
            new(UpdateKind.App, "Microsoft.VCRedist.2015+.arm64", "VC++ runtime", "14.32.31332.0", "14.51.36247.0", "winget"),
            new(UpdateKind.App, "VideoLAN.VLC", "VLC media player", "3.0.23", "3.0.24", "winget"),
        ]);

        var page = await Page();
        StateTone? Tone(string id) => page.Rows.Single(r => r.Update.Id == id).VersionTone;

        Assert.Equal(StateTone.Negative, Tone("Google.AntigravityIDE"));
        Assert.Equal("Major update", page.Rows.Single(r => r.Update.Id == "Google.AntigravityIDE").GapText);
        Assert.Equal(StateTone.Caution, Tone("Microsoft.VCRedist.2015+.arm64"));
        Assert.Null(Tone("VideoLAN.VLC"));
        Assert.Null(Tone(CumulativeId));
    }

    [Fact]
    public async Task RowsWaitInOrangeAndUpdateInBlueWithTheirPhase()
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new InlineContext());

        try
        {
            var page = await Page();
            UpdateRow Row(string id) => page.Rows.Single(r => r.Update.Id == id);

            _installer.During = (jobs, progress) =>
            {
                progress.Report(new UpdateOutcome(jobs[0].Id, UpdateStatus.Running, "Downloading…"));

                Assert.Equal(UpdateActivity.Running, Row(jobs[0].Id).Activity);
                Assert.Equal(StateTone.Neutral, Row(jobs[0].Id).RowTone);
                Assert.Equal("Downloading…", Row(jobs[0].Id).OutcomeText);
                Assert.True(Row(jobs[0].Id).IsRunning);
                Assert.Equal(StateTone.Caution, Row(jobs[1].Id).RowTone);
                Assert.Equal("Waiting…", Row(jobs[1].Id).OutcomeText);

                progress.Report(new UpdateOutcome(jobs[0].Id, UpdateStatus.Updated, "Updated."));

                Assert.Equal(UpdateActivity.None, Row(jobs[0].Id).Activity);
                Assert.Null(Row(jobs[0].Id).RowTone);
                Assert.Equal(1, page.Done);
            };

            await page.UpdateAsync(page.PlanJobs());

            Assert.All(page.Rows, r => Assert.Equal(UpdateActivity.None, r.Activity));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    [Fact]
    public async Task EveryResultIsLoggedOnceWithItsVersionsAndHowLongItTook()
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new InlineContext());

        try
        {
            var page = await Page();

            _installer.During = (jobs, progress) =>
            {
                progress.Report(new UpdateOutcome("VideoLAN.VLC", UpdateStatus.Running, "Starting…"));
                _clock.Now = Noon.AddSeconds(42);
                progress.Report(new UpdateOutcome("VideoLAN.VLC", UpdateStatus.Updated, "Updated."));
            };

            await page.UpdateAsync(page.PlanJobs());

            var entries = _log.Read();
            Assert.Equal(5, entries.Count);
            Assert.Single(entries, e => e.Id == "VideoLAN.VLC");

            var vlc = entries.Single(e => e.Id == "VideoLAN.VLC");
            Assert.Equal(("3.0.23", "3.0.24"), (vlc.FromVersion, vlc.ToVersion));
            Assert.Equal(UpdateStatus.Updated, vlc.Status);
            Assert.Equal(TimeSpan.FromSeconds(42), vlc.Took);

            var store = entries.Single(e => e.Id == UpdateJob.AllStoreApps);
            Assert.Equal(UpdateKind.Store, store.Kind);
            Assert.Null(store.FromVersion);
            Assert.Equal("KB5031234", entries.Single(e => e.Id == CumulativeId).ToVersion);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    [Fact]
    public async Task TheLogPageListsNewestFirstAndFiltersToProblems()
    {
        _log.Append(new UpdateLogEntry(Noon, "VLC media player", "VideoLAN.VLC", UpdateKind.App, "winget", "3.0.23", "3.0.24", UpdateStatus.Updated, "Updated."));
        _log.Append(new UpdateLogEntry(Noon.AddMinutes(1), "Notepad++", "Notepad++.Notepad++", UpdateKind.App, "winget", "8.8.8", "8.9.8.1", UpdateStatus.Failed, "The app is running. Close it and try again.") { Took = TimeSpan.FromSeconds(75) });
        var log = new UpdateLogViewModel(_log);

        await log.RefreshAsync();

        Assert.Equal(["Notepad++", "VLC media player"], log.Rows.Select(r => r.Name));
        Assert.StartsWith("2 updates · 1 failed", log.Status);
        Assert.Equal("8.8.8 → 8.9.8.1", log.Rows[0].VersionText);
        Assert.EndsWith("(1 min 15 s)", log.Rows[0].MessageText);
        Assert.Equal(StateTone.Negative, log.Rows[0].ResultTone);

        log.OnlyProblems = true;
        Assert.Equal(["Notepad++"], log.Rows.Select(r => r.Name));

        Assert.Equal(["When", "Name", "Kind", "From", "To", "Result", "Took", "Message", "Id"], log.CsvTable().Headers);
    }

    [Fact]
    public async Task EachUpdateFailuresAndTheEndOfARunAreNotified()
    {
        _installer.Outcomes["VideoLAN.VLC"] = new("VideoLAN.VLC", UpdateStatus.Failed, "The app is running. Close it and try again.");
        var page = await Page();

        await page.UpdateAsync(page.PlanJobs());

        Assert.Contains(_sink.Shown, n => n.Title == "Notepad++ updated" && n.Body.StartsWith("8.8.8 → 8.9.8.1", StringComparison.Ordinal));
        Assert.Contains(_sink.Shown, n => n.Title == "VLC media player was not updated" && n.Body.Contains("Close it", StringComparison.Ordinal));
        Assert.Equal("Updates finished", _sink.Shown[^1].Title);
    }

    [Fact]
    public async Task TurnedOffTopicsStayQuiet()
    {
        _notify.UpdateEach = false;
        _notify.UpdateRun = false;
        var page = await Page();

        await page.UpdateAsync(page.PlanJobs());

        Assert.Empty(_sink.Shown);
    }

    [Fact]
    public async Task ClosingLaunchedAppsTravelsWithEveryWingetJob()
    {
        var page = await Page();

        Assert.All(page.PlanJobs().Where(j => j.Kind == UpdateJobKind.Winget), j => Assert.True(j.CloseLaunchedApps));

        page.CloseLaunchedApps = false;
        Assert.All(page.PlanJobs(), j => Assert.False(j.CloseLaunchedApps));
    }

    private sealed class Sink : INotificationSink
    {
        public List<(string Title, string Body)> Shown { get; } = [];

        public void Show(string title, string body) => Shown.Add((title, body));
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Runs posted work at once, so progress reports land in order, as they
    // do on the UI thread.
    private sealed class InlineContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => d(state);
    }

    private sealed class Finder(UpdateScan scan) : IAppUpdateFinder, IWindowsUpdateFinder
    {
        public UpdateScan Scan { get; set; } = scan;

        public Task<UpdateScan> FindAsync(CancellationToken cancellationToken = default) => Task.FromResult(Scan);
    }

    private sealed class Installer : IUpdateInstaller
    {
        public Dictionary<string, UpdateOutcome> Outcomes { get; } = [];

        public Action? OnInstall { get; set; }

        public Action<IReadOnlyList<UpdateJob>, IProgress<UpdateOutcome>>? During { get; set; }

        public bool WasStopped { get; private set; }

        public Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop)
        {
            OnInstall?.Invoke();
            During?.Invoke(jobs, progress);
            WasStopped = stop.IsCancellationRequested;

            IReadOnlyList<UpdateOutcome> outcomes =
            [
                .. jobs.Select(j => Outcomes.GetValueOrDefault(j.Id)
                    ?? (j.Kind == UpdateJobKind.StoreScan
                        ? new UpdateOutcome(j.Id, UpdateStatus.Started, "The Store is updating its apps in the background.")
                        : new UpdateOutcome(j.Id, UpdateStatus.Updated, "Updated."))),
            ];

            return Task.FromResult(outcomes);
        }
    }
}
