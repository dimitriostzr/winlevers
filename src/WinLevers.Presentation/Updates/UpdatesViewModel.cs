using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Notifications;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Updates;

/// <summary>The Updates page: every app, Store and Windows update in one list, installed in one go.</summary>
/// <remarks>
/// Checked when opened, like every other page; nothing runs in the
/// background. Updates are not journaled: nothing can reliably put an old
/// version back, so the page says so before it starts rather than offering
/// an undo it could not keep.
/// </remarks>
public sealed partial class UpdatesViewModel : ObservableObject, IReportable
{
    private readonly IAppUpdateFinder _apps;
    private readonly IWindowsUpdateFinder _windows;
    private readonly IUpdateInstaller _installer;
    private readonly IUpdateHoldStore _holds;
    private readonly IUpdateLog _log;
    private readonly AppNotifier _notifier;
    private readonly TimeProvider _clock;
    private List<UpdateRow> _all = [];
    private CancellationTokenSource? _stop;
    private bool _loaded;

    /// <summary>Creates the page.</summary>
    public UpdatesViewModel(
        IAppUpdateFinder apps,
        IWindowsUpdateFinder windows,
        IUpdateInstaller installer,
        IUpdateHoldStore holds,
        IUpdateLog log,
        AppNotifier? notifier = null,
        TimeProvider? clock = null)
    {
        _apps = apps;
        _windows = windows;
        _installer = installer;
        _holds = holds;
        _log = log;
        _notifier = notifier ?? AppNotifier.None;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The updates the filters let through: apps, then Store apps, then Windows.</summary>
    public ObservableCollection<UpdateRow> Rows { get; } = [];

    /// <summary>Narrows the list to names and ids that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether held updates are listed too.</summary>
    [ObservableProperty]
    public partial bool ShowHeld { get; set; }

    /// <summary>Whether apps an installer opens when it finishes are closed again, unless they were open before.</summary>
    [ObservableProperty]
    public partial bool CloseLaunchedApps { get; set; } = true;

    /// <summary>Whether to ask the Microsoft Store to update all its apps as well, including ones winget does not list.</summary>
    [ObservableProperty]
    public partial bool AskStore { get; set; } = true;

    /// <summary>Whether a check is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsChecking { get; set; }

    /// <summary>Whether updates are being installed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsUpdating { get; set; }

    /// <summary>Whether nothing is under way, so the buttons can be used.</summary>
    public bool IsIdle => !IsChecking && !IsUpdating;

    /// <summary>What the list holds, or what is happening.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>What got in the way of a check, one line per source, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblems))]
    public partial string Problems { get; set; } = string.Empty;

    /// <summary>Whether a check ran into trouble.</summary>
    public bool HasProblems => Problems.Length > 0;

    /// <summary>Windows itself: version, what Windows Update has waiting, when it last installed, a pending restart.</summary>
    [ObservableProperty]
    public partial string WindowsLine { get; set; } = string.Empty;

    /// <summary>Whether Windows is waiting for a restart to finish installing updates.</summary>
    [ObservableProperty]
    public partial bool RestartPending { get; set; }

    /// <summary>0 everything, 1 apps only, 2 Windows only.</summary>
    [ObservableProperty]
    public partial int KindIndex { get; set; }

    /// <summary>Notes that are not failures, such as apps winget cannot version.</summary>
    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    /// <summary>How many jobs of the current run have finished.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent))]
    public partial int Done { get; set; }

    /// <summary>How many jobs the current run has.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent))]
    public partial int Total { get; set; }

    /// <summary>How far the current run has got, 0 to 100.</summary>
    public double Percent => Total == 0 ? 0 : 100.0 * Done / Total;

    /// <summary>How many updates are ticked and not held.</summary>
    public int SelectedCount => _all.Count(r => r.IsChecked && !r.IsHeld);

    /// <summary>Whether there is anything to install, the Store included.</summary>
    public bool CanUpdate => IsIdle && (SelectedCount > 0 || AskStore);

    /// <summary>The main button's label.</summary>
    public string UpdateLabel => SelectedCount switch
    {
        0 when AskStore => "Ask the Store to update",
        0 => "Update",
        1 => "Update 1",
        var n => $"Update {n}",
    };

    /// <summary>Whether updates have been checked for since the app opened.</summary>
    public bool HasChecked => _loaded;

    /// <summary>Whether the check found nothing to update.</summary>
    public bool IsEmpty => _loaded && !IsChecking && Rows.Count == 0;

    /// <inheritdoc/>
    public string ReportTitle => "Updates";

    /// <inheritdoc/>
    public string ReportSlug => "updates";

    /// <summary>Checks the first time the page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded && !IsChecking)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Asks winget and Windows Update again, at the same time.</summary>
    public async Task RefreshAsync()
    {
        if (IsUpdating)
        {
            return;
        }

        IsChecking = true;
        Status = "Checking winget and Windows Update…";

        try
        {
            var apps = _apps.FindAsync();
            var windows = _windows.FindAsync();
            var status = _windows.StatusAsync();
            var scans = await Task.WhenAll(apps, windows);
            var windowsStatus = await status;
            var held = _holds.Load();

            foreach (var row in _all)
            {
                row.PropertyChanged -= OnRowChanged;
            }

            _all =
            [
                .. scans.SelectMany(s => s.Updates)
                    .OrderBy(u => u.Kind)
                    .ThenBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(u => new UpdateRow(u, held.Contains(u.Key))),
            ];

            foreach (var row in _all)
            {
                row.PropertyChanged += OnRowChanged;
            }

            Problems = string.Join(Environment.NewLine, scans.Select(s => s.Problem).OfType<string>());
            Notes = string.Join(" ", scans.Select(s => s.Note).OfType<string>());
            _loaded = true;
            ApplyFilter();
            Status = Summary();
            RestartPending = windowsStatus?.RestartPending == true;
            WindowsLine = DescribeWindows(windowsStatus, scans[1]);
        }
        finally
        {
            IsChecking = false;
            OnSelectionChanged();
        }
    }

    /// <summary>The Windows line: which Windows, what Windows Update has waiting just now, and when it last installed.</summary>
    public static string DescribeWindows(WindowsUpdateStatus? status, UpdateScan scan)
    {
        var parts = new List<string>();

        if (status is not null)
        {
            parts.Add($"{status.Edition} {status.Version}".Trim() + $", build {status.Build}.");
        }

        var waiting = scan.Updates.Count;
        var optional = scan.Updates.Count(u => u.IsOptional);

        parts.Add(scan.Problem is not null ? "Windows Update could not be checked."
            : waiting == 0 ? "Windows Update, checked just now: nothing waiting."
            : $"Windows Update, checked just now: {(waiting == 1 ? "1 update" : $"{waiting} updates")} waiting{(optional > 0 ? $", {optional} of them optional" : string.Empty)}.");

        if (status?.LastInstalled is { } last)
        {
            parts.Add($"Last installed {last:yyyy-MM-dd}.");
        }

        if (status?.RestartPending == true)
        {
            parts.Add("A restart is needed to finish installing updates.");
        }

        return string.Join(" ", parts);
    }

    /// <summary>Ticks every listed update that is not held, or clears them all.</summary>
    public void SelectAll(bool on)
    {
        foreach (var row in Rows.Where(r => !r.IsHeld))
        {
            row.IsChecked = on;
        }
    }

    /// <summary>Holds an update: it stays unticked and is hidden until released.</summary>
    public void Hold(UpdateRow row, bool held)
    {
        row.IsHeld = held;

        if (held)
        {
            row.IsChecked = false;
        }

        _holds.Save([.. _all.Where(r => r.IsHeld).Select(r => r.Update.Key)]);
        ApplyFilter();
        Status = Summary();
    }

    /// <summary>The jobs the main button would run, in the order they run.</summary>
    public IReadOnlyList<UpdateJob> PlanJobs() =>
        UpdateRun.Order(_all.Where(r => r.IsChecked && !r.IsHeld).Select(r => r.Update.ToJob() with { CloseLaunchedApps = CloseLaunchedApps }), AskStore);

    /// <summary>What the confirmation says before anything starts.</summary>
    public string ConfirmText(IReadOnlyList<UpdateJob> jobs)
    {
        var lines = new List<string>();
        var apps = jobs.Count(j => j.Kind == UpdateJobKind.Winget);
        var windows = jobs.Count(j => j.Kind == UpdateJobKind.WindowsUpdate);

        if (apps > 0)
        {
            lines.Add(apps == 1 ? "1 app is updated with winget." : $"{apps} apps are updated with winget, one at a time.");
        }

        if (jobs.Any(j => j.Kind == UpdateJobKind.StoreScan))
        {
            lines.Add("The Microsoft Store is asked to update all its apps, and does so in the background.");
        }

        if (windows > 0)
        {
            lines.Add(windows == 1 ? "1 Windows update is downloaded and installed." : $"{windows} Windows updates are downloaded and installed, last.");
        }

        lines.Add(string.Empty);
        lines.Add("Windows asks once for administrator rights for the whole list. Apps being updated may close, so save your work in them first. " +
                  "WinLevers accepts the apps' licence agreements on your behalf, as winget's --accept-package-agreements does.");

        if (_all.Any(r => r.IsChecked && !r.IsHeld && r.Update.MayRestart))
        {
            lines.Add("Some of these usually need a restart to finish. WinLevers never restarts the PC itself.");
        }

        lines.Add(string.Empty);
        lines.Add("Updates cannot be undone from History: nothing can reliably put the old versions back.");

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Installs the jobs, showing each outcome on its row as it lands.</summary>
    public async Task UpdateAsync(IReadOnlyList<UpdateJob> jobs)
    {
        if (jobs.Count == 0 || IsUpdating)
        {
            return;
        }

        IsUpdating = true;
        Done = 0;
        Total = jobs.Count;
        _stop = new CancellationTokenSource();

        var names = jobs.GroupBy(j => j.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);

        var started = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        var finished = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in _all.Where(r => names.ContainsKey(r.Update.Id)))
        {
            row.Outcome = null;
            row.Activity = UpdateActivity.Waiting;
        }

        // Each job's result is shown and logged once, whichever arrives
        // first: its progress report or the final list. Logged as it lands,
        // so a run cut short still leaves a record of what it did.
        void Finish(UpdateOutcome outcome)
        {
            if (!finished.Add(outcome.Id))
            {
                return;
            }

            Done = finished.Count;
            var row = Find(outcome.Id);

            if (row is not null)
            {
                row.Activity = UpdateActivity.None;
                row.Outcome = outcome;

                if (outcome.Succeeded)
                {
                    row.IsChecked = false;
                }
            }

            var entry = LogEntry(outcome, row, names, started);
            _log.Append(entry);
            Announce(entry);
        }

        var progress = new Progress<UpdateOutcome>(outcome =>
        {
            if (finished.Contains(outcome.Id))
            {
                return;
            }

            if (outcome.Status != UpdateStatus.Running)
            {
                Finish(outcome);
                return;
            }

            started.TryAdd(outcome.Id, _clock.GetUtcNow());
            Status = $"Updating {names.GetValueOrDefault(outcome.Id, outcome.Id)} ({finished.Count + 1} of {Total})…";

            if (Find(outcome.Id) is { } row)
            {
                row.Activity = UpdateActivity.Running;
                row.Phase = outcome.Message;
            }
        });

        try
        {
            var outcomes = await _installer.InstallAsync(jobs, progress, _stop.Token);

            foreach (var outcome in outcomes)
            {
                Finish(outcome);
            }

            Status = Result(outcomes);
            _notifier.Notify(NotifyTopic.UpdateRun, "Updates finished", Status);
        }
        finally
        {
            foreach (var row in _all.Where(r => r.Activity != UpdateActivity.None))
            {
                row.Activity = UpdateActivity.None;
            }

            _stop.Dispose();
            _stop = null;
            IsUpdating = false;
            OnSelectionChanged();
        }
    }

    /// <summary>Stops after the update under way; the rest are skipped.</summary>
    public void Stop()
    {
        _stop?.Cancel();
        Status = "Stopping after the update under way…";
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Pending updates",
        "Desktop and Store apps as winget lists them, and what Windows Update offers. Held updates are marked.",
        ["Name", "Kind", "Installed", "Available", "Gap", "Source", "Detail", "Held", "Last result"],
        [
            .. Rows.Select(r => (IReadOnlyList<string>)
            [
                r.Name, r.KindText, r.Update.InstalledVersion ?? string.Empty, r.Update.AvailableVersion,
                r.Gap == VersionGap.Unknown ? string.Empty : r.Gap.ToString(),
                r.Update.Source, r.DetailText, r.IsHeld ? "Held" : string.Empty, r.OutcomeText,
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        CsvTable(),
        UpdateLogViewModel.Table(
            "Recent updates",
            "The last 20 updates WinLevers ran, newest first. The Log page has them all.",
            [.. _log.Read().Reverse().Take(20)]),
    ];

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnShowHeldChanged(bool value) => ApplyFilter();

    partial void OnKindIndexChanged(int value) => ApplyFilter();

    partial void OnAskStoreChanged(bool value) => OnSelectionChanged();

    partial void OnIsCheckingChanged(bool value) => OnPropertyChanged(nameof(CanUpdate));

    partial void OnIsUpdatingChanged(bool value) => OnPropertyChanged(nameof(CanUpdate));

    private void Announce(UpdateLogEntry entry)
    {
        var versions = entry.FromVersion is { Length: > 0 } from ? $"{from} → {entry.ToVersion}" : entry.ToVersion;

        switch (entry.Status)
        {
            case UpdateStatus.Updated or UpdateStatus.RestartNeeded or UpdateStatus.Started:
                _notifier.Notify(NotifyTopic.UpdateEach, $"{entry.Name} updated", $"{versions}. {entry.Message}".Trim());
                break;

            case UpdateStatus.Failed:
                _notifier.Notify(NotifyTopic.UpdateFailed, $"{entry.Name} was not updated", entry.Message);
                break;
        }
    }

    private UpdateLogEntry LogEntry(UpdateOutcome outcome, UpdateRow? row, Dictionary<string, string> names, Dictionary<string, DateTimeOffset> started)
    {
        var now = _clock.GetUtcNow();
        TimeSpan? took = started.TryGetValue(outcome.Id, out var at) ? now - at : null;

        // The Store request has no row: it is for every Store app at once.
        return row is null
            ? new UpdateLogEntry(now, names.GetValueOrDefault(outcome.Id, outcome.Id), outcome.Id, UpdateKind.Store, "msstore",
                null, "every Store app", outcome.Status, outcome.Message) { Took = took }
            : new UpdateLogEntry(now, row.Name, row.Update.Id, row.Update.Kind, row.Update.Source,
                row.Update.InstalledVersion, row.Update.AvailableVersion, outcome.Status, outcome.Message) { Took = took };
    }

    private UpdateRow? Find(string id) => _all.FirstOrDefault(r => string.Equals(r.Update.Id, id, StringComparison.OrdinalIgnoreCase));

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(UpdateRow.IsChecked) or nameof(UpdateRow.IsHeld))
        {
            OnSelectionChanged();
        }
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(CanUpdate));
        OnPropertyChanged(nameof(UpdateLabel));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var row in _all)
        {
            if ((ShowHeld || !row.IsHeld)
                && KindIndex switch
                {
                    1 => row.Update.Kind != UpdateKind.Windows,
                    2 => row.Update.Kind == UpdateKind.Windows,
                    _ => true,
                }
                && (text.Length == 0
                    || row.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                    || row.Update.Id.Contains(text, StringComparison.OrdinalIgnoreCase)))
            {
                Rows.Add(row);
            }
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    private string Summary()
    {
        int Count(UpdateKind kind) => _all.Count(r => r.Update.Kind == kind && !r.IsHeld);

        var parts = new List<string>();

        if (Count(UpdateKind.App) is var apps and > 0) parts.Add(apps == 1 ? "1 app" : $"{apps} apps");
        if (Count(UpdateKind.Store) is var store and > 0) parts.Add(store == 1 ? "1 Store app" : $"{store} Store apps");
        if (Count(UpdateKind.Windows) is var windows and > 0) parts.Add(windows == 1 ? "1 Windows update" : $"{windows} Windows updates");

        var held = _all.Count(r => r.IsHeld);
        var text = parts.Count == 0 ? "Everything listed is up to date" : "Updates for " + string.Join(", ", parts);

        return held > 0 ? $"{text} · {held} held" : text;
    }

    private static string Result(IReadOnlyList<UpdateOutcome> outcomes)
    {
        var parts = new List<string>();

        void Add(int count, string one, string many)
        {
            if (count > 0)
            {
                parts.Add(count == 1 ? one : string.Format(System.Globalization.CultureInfo.CurrentCulture, many, count));
            }
        }

        Add(outcomes.Count(o => o.Status == UpdateStatus.Updated), "1 updated", "{0} updated");
        Add(outcomes.Count(o => o.Status == UpdateStatus.RestartNeeded), "1 needs a restart to finish", "{0} need a restart to finish");
        Add(outcomes.Count(o => o.Status == UpdateStatus.Started), "the Store is updating in the background", "the Store is updating in the background");
        Add(outcomes.Count(o => o.Status == UpdateStatus.Failed), "1 failed", "{0} failed");
        Add(outcomes.Count(o => o.Status == UpdateStatus.Skipped), "1 skipped", "{0} skipped");

        return (parts.Count == 0 ? "Nothing was installed" : string.Join(", ", parts)) + ". Check again to see what is left.";
    }
}

/// <summary>What a row is doing while updates run.</summary>
public enum UpdateActivity
{
    /// <summary>Nothing: not in the run, or done.</summary>
    None,

    /// <summary>In the run, waiting its turn.</summary>
    Waiting,

    /// <summary>Being updated now.</summary>
    Running,
}

/// <summary>One update as a row: ticked or not, held or not, and what happened to it.</summary>
public sealed partial class UpdateRow : ObservableObject
{
    /// <summary>Creates the row; optional and held updates start unticked.</summary>
    public UpdateRow(PendingUpdate update, bool held)
    {
        Update = update;
        IsHeld = held;
        IsChecked = !held && !update.IsOptional;
    }

    /// <summary>The update.</summary>
    public PendingUpdate Update { get; }

    /// <summary>Whether it is to be installed.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    /// <summary>Whether the user asked never to be offered it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HoldLabel), nameof(CanTick))]
    public partial bool IsHeld { get; set; }

    /// <summary>Whether select-all includes it: a held update is never ticked.</summary>
    public bool CanTick => !IsHeld;

    /// <summary>What happened to it in the last run, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutcomeText), nameof(OutcomeTone), nameof(HasOutcome))]
    public partial UpdateOutcome? Outcome { get; set; }

    /// <summary>What it is doing in the run under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutcomeText), nameof(OutcomeTone), nameof(RowTone), nameof(IsRunning))]
    public partial UpdateActivity Activity { get; set; }

    /// <summary>The step it is at while it runs, such as "Downloading…".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutcomeText))]
    public partial string Phase { get; set; } = string.Empty;

    /// <summary>Whether it is being updated now.</summary>
    public bool IsRunning => Activity == UpdateActivity.Running;

    /// <summary>How the whole row is drawn while a run is under way: orange waiting, blue updating, else as usual.</summary>
    public StateTone? RowTone => Activity switch
    {
        UpdateActivity.Waiting => StateTone.Caution,
        UpdateActivity.Running => StateTone.Neutral,
        _ => null,
    };

    /// <summary>How far apart the installed and the available version are.</summary>
    public VersionGap Gap => VersionGaps.Of(Update.InstalledVersion, Update.AvailableVersion);

    /// <summary>How the versions are drawn: red for a new major version, orange for a minor one.</summary>
    public StateTone? VersionTone => Gap switch
    {
        VersionGap.Major => StateTone.Negative,
        VersionGap.Minor => StateTone.Caution,
        _ => null,
    };

    /// <summary>"Major update", "Minor update", or empty.</summary>
    public string GapText => Gap switch
    {
        VersionGap.Major => "Major update",
        VersionGap.Minor => "Minor update",
        _ => string.Empty,
    };

    /// <summary>Its name.</summary>
    public string Name => Update.Name;

    /// <summary>What to search the web for: the update and its version.</summary>
    public string SearchQuery => Update.Kind == UpdateKind.Windows ? $"{Update.AvailableVersion} {Update.Name}" : $"{Update.Name} {Update.AvailableVersion} release notes";

    /// <summary>App, Store or Windows.</summary>
    public string KindText => Update.Kind switch
    {
        UpdateKind.Store => "Store",
        UpdateKind.Windows => "Windows",
        _ => "App",
    };

    /// <summary>"1.2 → 1.3", or the KB number for a Windows update.</summary>
    public string VersionText => Update.InstalledVersion is { Length: > 0 } installed
        ? $"{installed} → {Update.AvailableVersion}"
        : Update.AvailableVersion;

    /// <summary>The id and anything else worth a line.</summary>
    public string DetailText
    {
        get
        {
            var parts = new List<string> { Update.Kind == UpdateKind.Windows ? "Windows Update" : Update.Id };

            if (Update.Detail is { Length: > 0 } detail) parts.Add(detail);
            if (Update.IsOptional) parts.Add("optional");
            if (Update.MayRestart) parts.Add("may need a restart");

            return string.Join(" · ", parts);
        }
    }

    /// <summary>The hold button's label.</summary>
    public string HoldLabel => IsHeld ? "Release" : "Hold";

    /// <summary>Whether the last run said anything about it.</summary>
    public bool HasOutcome => Outcome is not null;

    /// <summary>What is happening or happened, in words.</summary>
    public string OutcomeText => Activity switch
    {
        UpdateActivity.Waiting => "Waiting…",
        UpdateActivity.Running => Phase,
        _ => Outcome?.Message ?? string.Empty,
    };

    /// <summary>How the outcome is drawn.</summary>
    public StateTone OutcomeTone => Activity switch
    {
        UpdateActivity.Waiting => StateTone.Caution,
        UpdateActivity.Running => StateTone.Neutral,
        _ => Tone(Outcome?.Status),
    };

    private static StateTone Tone(UpdateStatus? status) => status switch
    {
        UpdateStatus.Updated or UpdateStatus.Started => StateTone.Positive,
        UpdateStatus.RestartNeeded => StateTone.Caution,
        UpdateStatus.Failed => StateTone.Negative,
        UpdateStatus.Running => StateTone.Neutral,
        _ => StateTone.Muted,
    };

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => Name;
}
