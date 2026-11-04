using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Programs;
using WinLevers.Core.SystemInfo;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Notifications;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.Updates;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Programs;

/// <summary>The order the app list is in.</summary>
public enum ProgramSort
{
    /// <summary>A to Z.</summary>
    Name,

    /// <summary>Largest first.</summary>
    Size,

    /// <summary>Newest first.</summary>
    Installed,

    /// <summary>By publisher, then name.</summary>
    Publisher,
}

/// <summary>The Installed apps page: every desktop program and Store app, and removing several at once.</summary>
/// <remarks>
/// Removals run one at a time. Store apps and programs installed only for
/// this user are removed in this process; programs installed for every user
/// go to the administrator helper together, behind one UAC prompt. Removing
/// cannot be undone from History, and the confirmation says so.
/// </remarks>
public sealed partial class ProgramsViewModel : ObservableObject, IReportable
{
    private readonly IProgramInventory _inventory;
    private readonly IUpdateInstaller _local;
    private readonly IUpdateInstaller _admin;
    private readonly IUpdateLog _log;
    private readonly AppNotifier _notifier;
    private readonly TimeProvider _clock;
    private List<ProgramRow> _all = [];
    private CancellationTokenSource? _stop;
    private bool _loaded;

    /// <summary>Creates the page.</summary>
    /// <param name="inventory">Lists what is installed.</param>
    /// <param name="local">Removes in this process: Store apps and per-user programs.</param>
    /// <param name="admin">Removes programs installed for every user, with administrator rights.</param>
    /// <param name="log">Where each removal is recorded.</param>
    /// <param name="notifier">Tells the user when a run finishes.</param>
    /// <param name="clock">The time, for the log.</param>
    public ProgramsViewModel(IProgramInventory inventory, IUpdateInstaller local, IUpdateInstaller admin, IUpdateLog log, AppNotifier? notifier = null, TimeProvider? clock = null)
    {
        _inventory = inventory;
        _local = local;
        _admin = admin;
        _log = log;
        _notifier = notifier ?? AppNotifier.None;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The apps the filters let through, in the chosen order.</summary>
    public ObservableCollection<ProgramRow> Rows { get; } = [];

    /// <summary>Narrows to apps whose name or publisher contains this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>0 every app, 1 desktop programs, 2 Store apps.</summary>
    [ObservableProperty]
    public partial int SourceIndex { get; set; }

    /// <summary>The order.</summary>
    [ObservableProperty]
    public partial int SortIndex { get; set; }

    /// <summary>Whether parts of Windows, which cannot be removed, are left out.</summary>
    [ObservableProperty]
    public partial bool HideWindowsParts { get; set; } = true;

    /// <summary>Whether apps marked essential (runtimes, drivers, the Store, App Installer) can be ticked.</summary>
    [ObservableProperty]
    public partial bool AllowEssentials { get; set; }

    /// <summary>The app whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    public partial ProgramRow? Selected { get; set; }

    /// <summary>Whether a list is being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemove), nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    /// <summary>Whether a removal run is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemove), nameof(IsIdle))]
    public partial bool IsRemoving { get; set; }

    /// <summary>What the page is doing, or the count.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>How many of the run are done.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent))]
    public partial int Done { get; set; }

    /// <summary>How many are in the run.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent))]
    public partial int Total { get; set; }

    /// <summary>How far the run has got, 0 to 100.</summary>
    public double Percent => Total == 0 ? 0 : 100.0 * Done / Total;

    /// <summary>Whether details are shown.</summary>
    public bool HasSelected => Selected is not null;

    /// <summary>Whether nothing is running.</summary>
    public bool IsIdle => !IsBusy && !IsRemoving;

    /// <summary>The ticked apps, including any the filters hide.</summary>
    public IReadOnlyList<ProgramRow> Ticked => [.. _all.Where(r => r.IsTicked && r.CanTick)];

    /// <summary>Whether the Uninstall button can be pressed.</summary>
    public bool CanRemove => IsIdle && Ticked.Count > 0;

    /// <summary>The Uninstall button's face.</summary>
    public string RemoveLabel => Ticked.Count switch
    {
        0 => "Uninstall",
        1 => "Uninstall 1 app…",
        var n => $"Uninstall {n} apps…",
    };

    /// <summary>The counts under the title.</summary>
    public string CountText
    {
        get
        {
            var shown = Rows.Count;
            var size = Rows.Sum(r => r.Program.SizeBytes ?? 0);
            var text = shown == _all.Count ? $"{shown} apps" : $"{shown} of {_all.Count} apps";
            return size > 0 ? $"{text} · {InfoFormat.Bytes(size)} that their installers declared" : text;
        }
    }

    /// <inheritdoc/>
    public string ReportTitle => "Installed apps";

    /// <inheritdoc/>
    public string ReportSlug => "installed-apps";

    /// <summary>Reads the list the first time the page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded && !IsBusy)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads the list again, keeping ticks on apps still there.</summary>
    public async Task RefreshAsync()
    {
        if (IsBusy || IsRemoving)
        {
            return;
        }

        IsBusy = true;
        Status = "Reading installed apps…";

        try
        {
            var ticked = _all.Where(r => r.IsTicked).Select(r => r.Program.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var selected = Selected?.Program.Key;
            var (programs, problems) = await _inventory.ReadAsync();

            foreach (var row in _all)
            {
                row.PropertyChanged -= OnRowChanged;
            }

            _all = [.. programs.Select(p => new ProgramRow(p) { Unlocked = AllowEssentials, IsTicked = ticked.Contains(p.Key) && p.CanRemove })];

            foreach (var row in _all)
            {
                row.PropertyChanged += OnRowChanged;
            }

            _loaded = true;
            ApplyFilter();
            Selected = Rows.FirstOrDefault(r => r.Program.Key == selected);
            Status = problems.Count > 0 ? $"Could not read: {string.Join("; ", problems)}" : string.Empty;
        }
        finally
        {
            IsBusy = false;
            OnSelectionChanged();
        }
    }

    /// <summary>What the confirmation says before anything is removed.</summary>
    public string ConfirmText(IReadOnlyList<ProgramRow> rows)
    {
        var lines = new List<string>();
        var admin = rows.Count(r => r.Program.NeedsAdministrator);
        var windowed = rows.Count(r => r.Program.Source == ProgramSource.Desktop && UninstallPlan.For(r.Program) is { Silent: false });

        lines.AddRange(rows.Take(12).Select(r => $"• {r.Name}{(r.Program.Version is { Length: > 0 } v ? $" {v}" : string.Empty)}"));

        if (rows.Count > 12)
        {
            lines.Add($"• and {rows.Count - 12} more");
        }

        var flagged = rows.Where(r => r.Caution != CautionLevel.None).ToList();

        if (flagged.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add(flagged.Count == 1 ? "Look again at this one:" : $"Look again at these {flagged.Count}:");
            lines.AddRange(flagged.Select(r => $"⚠ {r.Name}: {r.CautionReason}"));
        }

        lines.Add(string.Empty);
        lines.Add("They are removed one at a time, Store apps and your own programs first.");

        if (admin > 0)
        {
            lines.Add(admin == 1
                ? "1 is installed for every user: Windows asks once for administrator rights."
                : $"{admin} are installed for every user: Windows asks once for administrator rights for all of them.");
        }

        if (windowed > 0)
        {
            lines.Add(windowed == 1
                ? "1 has no quiet way to uninstall: its own uninstaller opens, and waits for you to finish its steps."
                : $"{windowed} have no quiet way to uninstall: their own uninstallers open, one at a time, and wait for you to finish their steps.");
        }

        lines.Add("Close these apps first, and save any work in them.");
        lines.Add(string.Empty);
        lines.Add("Uninstalling cannot be undone from History: to get an app back, install it again.");

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Removes the apps, showing each outcome on its row as it lands.</summary>
    public async Task RemoveAsync(IReadOnlyList<ProgramRow> rows)
    {
        if (rows.Count == 0 || !IsIdle)
        {
            return;
        }

        IsRemoving = true;
        Done = 0;
        Total = rows.Count;
        _stop = new CancellationTokenSource();

        var byKey = rows.ToDictionary(r => r.Program.Key, StringComparer.OrdinalIgnoreCase);
        var finished = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var outcomes = new List<UpdateOutcome>();

        foreach (var row in rows)
        {
            row.Outcome = null;
            row.Activity = UpdateActivity.Waiting;
        }

        void Finish(UpdateOutcome outcome)
        {
            if (!finished.Add(outcome.Id) || !byKey.TryGetValue(outcome.Id, out var row))
            {
                return;
            }

            Done = finished.Count;
            outcomes.Add(outcome);
            row.Activity = UpdateActivity.None;
            row.Outcome = outcome;

            if (outcome.Succeeded)
            {
                row.IsTicked = false;
            }

            _log.Append(new UpdateLogEntry(_clock.GetUtcNow(), row.Name, row.Program.Key,
                row.Program.Source == ProgramSource.Store ? UpdateKind.Store : UpdateKind.App,
                row.Program.Source == ProgramSource.Store ? "store" : "desktop",
                row.Program.Version, "removed", outcome.Status, outcome.Message));
        }

        var progress = new Progress<UpdateOutcome>(outcome =>
        {
            if (outcome.Status != UpdateStatus.Running)
            {
                Finish(outcome);
                return;
            }

            if (byKey.TryGetValue(outcome.Id, out var row) && !finished.Contains(outcome.Id))
            {
                Status = $"Uninstalling {row.Name} ({finished.Count + 1} of {Total})…";
                row.Activity = UpdateActivity.Running;
                row.Phase = outcome.Message;
            }
        });

        try
        {
            static UpdateJob Job(ProgramRow row) => new(UpdateJobKind.Uninstall, row.Program.Key, null, row.Name);

            var mine = rows.Where(r => !r.Program.NeedsAdministrator).Select(Job).ToList();
            var machine = rows.Where(r => r.Program.NeedsAdministrator).Select(Job).ToList();

            foreach (var outcome in await _local.InstallAsync(mine, progress, _stop.Token))
            {
                Finish(outcome);
            }

            if (machine.Count > 0 && !_stop.IsCancellationRequested)
            {
                foreach (var outcome in await _admin.InstallAsync(machine, progress, _stop.Token))
                {
                    Finish(outcome);
                }
            }

            foreach (var job in machine.Where(j => !finished.Contains(j.Id)))
            {
                Finish(new UpdateOutcome(job.Id, UpdateStatus.Skipped, "Not started: you stopped the run."));
            }

            Status = Result(outcomes);
            _notifier.Notify(NotifyTopic.UninstallRun, "Uninstalls finished", Status);
        }
        finally
        {
            foreach (var row in rows.Where(r => r.Activity != UpdateActivity.None))
            {
                row.Activity = UpdateActivity.None;
            }

            _stop.Dispose();
            _stop = null;
            IsRemoving = false;
        }

        // What is gone drops out of the list; the rows keep their outcome
        // until then, so the user sees it first.
        await RefreshAsync();
        Status = Result(outcomes);
    }

    /// <summary>Stops after the app under way; the rest are skipped.</summary>
    public void Stop()
    {
        _stop?.Cancel();
        Status = "Stopping after the app under way…";
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Installed apps",
        "Desktop programs from the Uninstall registries and Store apps for this user. Sizes are what the installers declared.",
        ["Name", "Publisher", "Version", "Installed", "Size", "Source", "For", "Location"],
        [.. Rows.Select(r => (IReadOnlyList<string>)[r.Name, r.Publisher, r.VersionText, r.InstalledText, r.SizeText, r.SourceText, r.ForText, r.Program.Location ?? string.Empty])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnSourceIndexChanged(int value) => ApplyFilter();

    partial void OnSortIndexChanged(int value) => ApplyFilter();

    partial void OnHideWindowsPartsChanged(bool value) => ApplyFilter();

    // Locking essentials again unticks them, so nothing locked stays queued.
    partial void OnAllowEssentialsChanged(bool value)
    {
        foreach (var row in _all)
        {
            row.Unlocked = value;

            if (!value && row.Caution == CautionLevel.Essential)
            {
                row.IsTicked = false;
            }
        }

        OnSelectionChanged();
    }

    partial void OnIsRemovingChanged(bool value) => OnSelectionChanged();

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProgramRow.IsTicked))
        {
            OnSelectionChanged();
        }
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(Ticked));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(RemoveLabel));
    }

    private void ApplyFilter()
    {
        var text = Search.Trim();

        IEnumerable<ProgramRow> rows = _all.Where(r =>
            (!HideWindowsParts || !r.Program.IsWindowsPart)
            && SourceIndex switch
            {
                1 => r.Program.Source == ProgramSource.Desktop,
                2 => r.Program.Source == ProgramSource.Store,
                _ => true,
            }
            && (text.Length == 0
                || r.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || r.Publisher.Contains(text, StringComparison.CurrentCultureIgnoreCase)));

        rows = (ProgramSort)SortIndex switch
        {
            ProgramSort.Size => rows.OrderByDescending(r => r.Program.SizeBytes ?? -1).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            ProgramSort.Installed => rows.OrderByDescending(r => r.Program.InstalledOn ?? DateOnly.MinValue).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            ProgramSort.Publisher => rows.OrderBy(r => r.Publisher, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
        };

        Rows.Clear();

        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(CountText));
    }

    private static string Result(IReadOnlyList<UpdateOutcome> outcomes)
    {
        var parts = new List<string>();

        void Add(int count, string one, string many)
        {
            if (count > 0)
            {
                parts.Add(count == 1 ? one : string.Format(CultureInfo.CurrentCulture, many, count));
            }
        }

        Add(outcomes.Count(o => o.Status == UpdateStatus.Updated), "1 uninstalled", "{0} uninstalled");
        Add(outcomes.Count(o => o.Status == UpdateStatus.RestartNeeded), "1 needs a restart to finish", "{0} need a restart to finish");
        Add(outcomes.Count(o => o.Status == UpdateStatus.Started), "1 still has its uninstaller open", "{0} still have their uninstallers open");
        Add(outcomes.Count(o => o.Status == UpdateStatus.Failed), "1 failed", "{0} failed");
        Add(outcomes.Count(o => o.Status == UpdateStatus.Skipped), "1 skipped", "{0} skipped");

        return parts.Count == 0 ? "Nothing was uninstalled." : string.Join(", ", parts) + ".";
    }
}

/// <summary>One installed app as a row: ticked or not, and what happened to it.</summary>
public sealed partial class ProgramRow(InstalledProgram program) : ObservableObject
{
    /// <summary>The app.</summary>
    public InstalledProgram Program { get; } = program;

    /// <summary>Whether it is to be uninstalled.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; }

    /// <summary>What happened to it in the last run, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutcomeText), nameof(OutcomeTone), nameof(HasOutcome), nameof(CanTick))]
    public partial UpdateOutcome? Outcome { get; set; }

    /// <summary>What it is doing in the run under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutcomeText), nameof(OutcomeTone), nameof(RowTone), nameof(HasOutcome), nameof(IsRunning))]
    public partial UpdateActivity Activity { get; set; }

    /// <summary>Whether it is being removed now.</summary>
    public bool IsRunning => Activity == UpdateActivity.Running;

    /// <summary>The step it is at while it runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutcomeText))]
    public partial string Phase { get; set; } = string.Empty;

    private readonly (CautionLevel Level, string Reason) _caution = ProgramCaution.Assess(program);

    /// <summary>Whether essential apps may be ticked, as the page's switch says.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTick), nameof(Note))]
    public partial bool Unlocked { get; set; }

    /// <summary>Whether it can be ticked: it can be removed, was not just removed, and is not a locked essential.</summary>
    public bool CanTick => Program.CanRemove && Outcome?.Succeeded != true && (_caution.Level != CautionLevel.Essential || Unlocked);

    /// <summary>How careful to be with it.</summary>
    public CautionLevel Caution => _caution.Level;

    /// <summary>Why, or empty.</summary>
    public string CautionReason => _caution.Reason;

    /// <summary>Whether it is flagged at all.</summary>
    public bool HasCaution => _caution.Level != CautionLevel.None;

    /// <summary>A lock for essentials, a warning for the rest.</summary>
    public string CautionGlyph => _caution.Level == CautionLevel.Essential ? "\uE72E" : "\uE7BA";

    /// <summary>"Essential" or "Take care".</summary>
    public string CautionLabel => _caution.Level == CautionLevel.Essential ? "Essential" : "Take care";

    /// <summary>Its name.</summary>
    public string Name => Program.Name;

    /// <summary>Its publisher, or empty.</summary>
    public string Publisher => Program.Publisher ?? string.Empty;

    /// <summary>Its version, or empty.</summary>
    public string VersionText => Program.Version ?? string.Empty;

    /// <summary>When it was installed, or empty.</summary>
    public string InstalledText => Program.InstalledOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Its declared size, or empty.</summary>
    public string SizeText => Program.SizeBytes is { } bytes ? InfoFormat.Bytes(bytes) : string.Empty;

    /// <summary>Desktop or Store.</summary>
    public string SourceText => Program.Source == ProgramSource.Store ? "Store" : "Desktop";

    /// <summary>Who it is installed for.</summary>
    public string ForText => Program.Source == ProgramSource.Store ? "You" : Program.ForAllUsers ? "Everyone" : "You";

    /// <summary>Why it cannot be ticked, or empty.</summary>
    public string Note => Program.IsWindowsPart ? "Part of Windows"
        : Program.NoRemove ? "Its installer blocks removal"
        : !Program.CanRemove ? "No uninstaller registered"
        : _caution.Level == CautionLevel.Essential && !Unlocked ? "Essential: kept unless you allow it"
        : string.Empty;

    /// <summary>How it is removed, in words, for the details pane.</summary>
    public string HowRemoved => Program.Source == ProgramSource.Store
        ? "Removed by Windows' package manager, for you only."
        : UninstallPlan.For(Program) is not { } plan ? "No uninstaller registered."
        : (plan.Silent ? "Quietly: " : "Its own uninstaller opens: ") + $"{plan.FileName} {plan.Arguments}".Trim();

    /// <summary>What to search the web for.</summary>
    public string SearchQuery => $"{Name} {Publisher}".Trim();

    /// <summary>Whether a run said anything about it.</summary>
    public bool HasOutcome => Outcome is not null || Activity != UpdateActivity.None;

    /// <summary>How the whole row is drawn while a run is under way.</summary>
    public StateTone? RowTone => Activity switch
    {
        UpdateActivity.Waiting => StateTone.Caution,
        UpdateActivity.Running => StateTone.Neutral,
        _ => null,
    };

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
        _ => Outcome?.Status switch
        {
            UpdateStatus.Updated => StateTone.Positive,
            UpdateStatus.RestartNeeded or UpdateStatus.Started => StateTone.Caution,
            UpdateStatus.Failed => StateTone.Negative,
            _ => StateTone.Muted,
        },
    };

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => Name;
}

/// <summary>The Removed page: every app WinLevers uninstalled, newest first.</summary>
public sealed partial class RemovedAppsViewModel(IUpdateLog log) : ObservableObject, IReportable
{
    /// <summary>The entries, newest first.</summary>
    public ObservableCollection<RemovedRow> Entries { get; } = [];

    /// <summary>Whether there are none.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    /// <inheritdoc/>
    public string ReportTitle => "Uninstalled apps";

    /// <inheritdoc/>
    public string ReportSlug => "uninstalled-apps";

    /// <summary>Reads the log again.</summary>
    public void Refresh()
    {
        Entries.Clear();

        foreach (var entry in log.Read().Reverse())
        {
            Entries.Add(new RemovedRow(entry));
        }

        IsEmpty = Entries.Count == 0;
    }

    /// <summary>When it finished, in local time.</summary>
    public static string WhenText(DateTimeOffset finishedUtc) => finishedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"Uninstalled", "Failed" and so on.</summary>
    public static string StatusText(UpdateStatus status) => status switch
    {
        UpdateStatus.Updated => "Uninstalled",
        UpdateStatus.RestartNeeded => "Needs a restart",
        UpdateStatus.Started => "Left to its uninstaller",
        UpdateStatus.Failed => "Failed",
        UpdateStatus.Skipped => "Skipped",
        _ => status.ToString(),
    };

    /// <summary>How a status is drawn.</summary>
    public static StateTone StatusTone(UpdateStatus status) => status switch
    {
        UpdateStatus.Updated => StateTone.Positive,
        UpdateStatus.RestartNeeded or UpdateStatus.Started => StateTone.Caution,
        UpdateStatus.Failed => StateTone.Negative,
        _ => StateTone.Muted,
    };

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Uninstalled apps",
        "Every app WinLevers uninstalled, newest first.",
        ["When (UTC)", "Name", "Version", "Source", "Result", "Message"],
        [
            .. Entries.Select(e => (IReadOnlyList<string>)
            [
                e.Entry.FinishedUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), e.Entry.Name, e.Entry.FromVersion ?? string.Empty,
                e.Entry.Source, e.StatusText, e.Entry.Message,
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];
}

/// <summary>One uninstall, as a row on the Removed page.</summary>
public sealed record RemovedRow(UpdateLogEntry Entry)
{
    /// <summary>When it finished, in local time.</summary>
    public string WhenText => RemovedAppsViewModel.WhenText(Entry.FinishedUtc);

    /// <summary>What happened, in words.</summary>
    public string StatusText => RemovedAppsViewModel.StatusText(Entry.Status);

    /// <summary>How that is drawn.</summary>
    public StateTone StatusTone => RemovedAppsViewModel.StatusTone(Entry.Status);

    /// <summary>The version removed, or empty.</summary>
    public string VersionText => Entry.FromVersion ?? string.Empty;
}
