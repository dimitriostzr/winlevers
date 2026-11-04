using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Updates;

/// <summary>The update log: every update WinLevers ran, from which version to which, and how it went.</summary>
public sealed partial class UpdateLogViewModel(IUpdateLog log) : ObservableObject, IReportable
{
    private List<UpdateLogRow> _all = [];

    /// <summary>The entries the filters let through, newest first.</summary>
    public ObservableCollection<UpdateLogRow> Rows { get; } = [];

    /// <summary>Narrows the log to names and ids that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether only updates that failed or were skipped are listed.</summary>
    [ObservableProperty]
    public partial bool OnlyProblems { get; set; }

    /// <summary>What the log holds.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Whether the log is empty.</summary>
    public bool IsEmpty => _all.Count == 0;

    /// <inheritdoc/>
    public string ReportTitle => "Update log";

    /// <inheritdoc/>
    public string ReportSlug => "update-log";

    /// <summary>Reads the log again; it grows with every run, so this is done whenever the page is shown.</summary>
    public async Task RefreshAsync()
    {
        var entries = await Task.Run(log.Read);

        _all = [.. entries.Reverse().Select(e => new UpdateLogRow(e))];
        ApplyFilter();
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => Table("Update log", "Every update WinLevers ran, newest first.", [.. Rows.Select(r => r.Entry)]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    /// <summary>A table of log entries, shared with the Updates page's report.</summary>
    public static ReportTable Table(string title, string intro, IReadOnlyList<UpdateLogEntry> entries) => new(
        title,
        intro,
        ["When", "Name", "Kind", "From", "To", "Result", "Took", "Message", "Id"],
        [
            .. entries.Select(e => (IReadOnlyList<string>)
            [
                Report.Date(e.FinishedUtc), e.Name, e.Kind.ToString(), e.FromVersion ?? string.Empty, e.ToVersion,
                UpdateLogRow.ResultOf(e.Status), UpdateLogRow.Duration(e.Took), e.Message, e.Id,
            ]),
        ]);

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnOnlyProblemsChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var row in _all)
        {
            if ((!OnlyProblems || row.Entry.Status is UpdateStatus.Failed or UpdateStatus.Skipped)
                && (text.Length == 0
                    || row.Entry.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                    || row.Entry.Id.Contains(text, StringComparison.OrdinalIgnoreCase)))
            {
                Rows.Add(row);
            }
        }

        var failed = _all.Count(r => r.Entry.Status == UpdateStatus.Failed);
        Status = _all.Count == 0
            ? "Nothing updated yet"
            : (_all.Count == 1 ? "1 update" : $"{_all.Count} updates") + (failed > 0 ? $" · {failed} failed" : string.Empty)
              + $" · since {_all[^1].WhenText}";
    }
}

/// <summary>One log entry as a row.</summary>
public sealed class UpdateLogRow(UpdateLogEntry entry)
{
    /// <summary>The entry.</summary>
    public UpdateLogEntry Entry { get; } = entry;

    /// <summary>When it finished, in local time.</summary>
    public string WhenText => Entry.FinishedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);

    /// <summary>Its name.</summary>
    public string Name => Entry.Name;

    /// <summary>What to search the web for: the failure's message when it failed, else the version.</summary>
    public string SearchQuery => Entry.Status == UpdateStatus.Failed ? $"{Entry.Name} update failed {Entry.Message}" : $"{Entry.Name} {Entry.ToVersion}";

    /// <summary>App, Store or Windows, and the id.</summary>
    public string DetailText => $"{Entry.Kind} · {(Entry.Kind == UpdateKind.Windows ? "Windows Update" : Entry.Id)}";

    /// <summary>"8.8.8 → 8.9.8.1", or the target alone when there was no version before.</summary>
    public string VersionText => Entry.FromVersion is { Length: > 0 } from ? $"{from} → {Entry.ToVersion}" : Entry.ToVersion;

    /// <summary>How the versions are drawn, as on the Updates page.</summary>
    public StateTone? VersionTone => VersionGaps.Of(Entry.FromVersion, Entry.ToVersion) switch
    {
        VersionGap.Major => StateTone.Negative,
        VersionGap.Minor => StateTone.Caution,
        _ => null,
    };

    /// <summary>The result in a word or two.</summary>
    public string ResultText => ResultOf(Entry.Status);

    /// <summary>How the result is drawn.</summary>
    public StateTone ResultTone => Entry.Status switch
    {
        UpdateStatus.Updated or UpdateStatus.Started => StateTone.Positive,
        UpdateStatus.RestartNeeded => StateTone.Caution,
        UpdateStatus.Failed => StateTone.Negative,
        _ => StateTone.Muted,
    };

    /// <summary>What was said, and how long it took.</summary>
    public string MessageText => Entry.Took is { } took ? $"{Entry.Message} ({Duration(took)})" : Entry.Message;

    /// <summary>A result in words.</summary>
    public static string ResultOf(UpdateStatus status) => status switch
    {
        UpdateStatus.Updated => "Updated",
        UpdateStatus.RestartNeeded => "Needs restart",
        UpdateStatus.Started => "Started",
        UpdateStatus.Failed => "Failed",
        UpdateStatus.Skipped => "Skipped",
        _ => status.ToString(),
    };

    /// <summary>"42 s", "3 min 5 s", or empty.</summary>
    public static string Duration(TimeSpan? took) => took switch
    {
        null => string.Empty,
        { TotalSeconds: < 60 } t => $"{Math.Max(1, (int)t.TotalSeconds)} s",
        var t => $"{(int)t.Value.TotalMinutes} min {t.Value.Seconds} s",
    };

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => $"{Name}, {ResultText}";
}
