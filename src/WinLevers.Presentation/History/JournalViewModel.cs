using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Settings;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.History;

/// <summary>The Journal page: every write WinLevers has made, one row each, to search and filter.</summary>
/// <remarks>
/// History shows batches; this shows what is inside all of them at once,
/// which answers "what did WinLevers ever do to the camera setting" or
/// "which writes failed last week" without opening batch after batch.
/// </remarks>
public sealed partial class JournalViewModel(ApplyService apply, TimeProvider? clock = null) : ObservableObject, IReportable
{
    /// <summary>The most writes read at once.</summary>
    public const int Limit = 5000;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private List<JournalRow> _all = [];

    /// <summary>The writes the filters let through, newest first.</summary>
    public ObservableCollection<JournalRow> Rows { get; } = [];

    /// <summary>Narrows to apps, settings, addresses and reasons that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>0 any time, 1 today, 2 the last 7 days, 3 the last 30 days.</summary>
    [ObservableProperty]
    public partial int Period { get; set; }

    /// <summary>0 everything, 1 registry, 2 startup, 3 firewall, 4 environment, 5 Bluetooth.</summary>
    [ObservableProperty]
    public partial int Area { get; set; }

    /// <summary>Whether only failed writes are listed.</summary>
    [ObservableProperty]
    public partial bool OnlyFailed { get; set; }

    /// <summary>The write whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial JournalRow? Selected { get; set; }

    /// <summary>Whether a write's details are shown.</summary>
    public bool HasDetails => Selected is not null;

    /// <summary>What the list holds.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Whether the journal is empty.</summary>
    public bool IsEmpty => _all.Count == 0;

    /// <inheritdoc/>
    public string ReportTitle => "Journal";

    /// <inheritdoc/>
    public string ReportSlug => "journal";

    /// <summary>Reads the journal again; done whenever the page is shown.</summary>
    public async Task RefreshAsync()
    {
        var entries = await Task.Run(() => apply.JournalEntries(Limit));

        _all = [.. entries.Select(e => new JournalRow(e))];
        ApplyFilter();
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Journal",
        "Every write WinLevers made, newest first, with the value it replaced and the value it wrote.",
        ["When", "Batch", "App or item", "Setting", "Where", "Before", "After", "Result", "Reason"],
        [
            .. Rows.Select(r => (IReadOnlyList<string>)
            [
                r.WhenText, r.BatchText, r.AppText, r.SettingText, r.WhereText, r.Before, r.After, r.ResultText, r.Reason,
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnPeriodChanged(int value) => ApplyFilter();

    partial void OnAreaChanged(int value) => ApplyFilter();

    partial void OnOnlyFailedChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        var text = Search.Trim();
        var now = _clock.GetUtcNow();
        DateTimeOffset? since = Period switch
        {
            1 => new DateTimeOffset(now.ToLocalTime().Date, now.ToLocalTime().Offset).ToUniversalTime(),
            2 => now.AddDays(-7),
            3 => now.AddDays(-30),
            _ => null,
        };

        Rows.Clear();

        foreach (var row in _all)
        {
            if ((since is { } from && row.Entry.AppliedUtc < from)
                || (OnlyFailed && row.Entry.Change.Status != ChangeStatus.Failed)
                || (Area != 0 && row.Area != Area))
            {
                continue;
            }

            if (text.Length == 0
                || row.AppText.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || row.SettingText.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || row.WhereText.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.Reason.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            {
                Rows.Add(row);
            }
        }

        var failed = Rows.Count(r => r.Entry.Change.Status == ChangeStatus.Failed);
        var batches = Rows.Select(r => r.Entry.BatchId).Distinct().Count();

        Status = _all.Count == 0
            ? "Nothing written yet"
            : $"{(Rows.Count == 1 ? "1 write" : $"{Rows.Count.ToString("N0", CultureInfo.CurrentCulture)} writes")} in {(batches == 1 ? "1 batch" : $"{batches} batches")}"
              + (failed > 0 ? $" · {failed} failed" : string.Empty)
              + (_all.Count >= Limit ? $" · the latest {Limit:N0} read" : string.Empty);

        if (Selected is not null && !Rows.Contains(Selected))
        {
            Selected = null;
        }
    }
}

/// <summary>One write as a row.</summary>
public sealed class JournalRow(JournalEntry entry)
{
    /// <summary>The write.</summary>
    public JournalEntry Entry { get; } = entry;

    private WinLevers.Core.Levers.WriteOp Op => Entry.Change.Op;

    /// <summary>When, in local time.</summary>
    public string WhenText => Entry.AppliedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);

    /// <summary>"Apply", "Revert" or "Restore", and whether it was put back since.</summary>
    public string BatchText => Entry.BatchKind + (Entry.BatchReverted ? ", undone since" : string.Empty);

    /// <summary>The app or item the write was for.</summary>
    public string AppText => Op.AppDisplayName;

    /// <summary>The setting, by its lever id.</summary>
    public string SettingText => Op.LeverId;

    /// <summary>Where it was written.</summary>
    public string WhereText => Op.Address.ToString();

    /// <summary>What it was, in words.</summary>
    public string Before => ChangeLabel.For(Op.LeverId, Entry.Change.ReplacedValue);

    /// <summary>What it became, in words.</summary>
    public string After => ChangeLabel.For(Op.LeverId, Op.NewValue);

    /// <summary>"Before → after".</summary>
    public string Transition => $"{Before} → {After}";

    /// <summary>"Written" or "Failed".</summary>
    public string ResultText => Entry.Change.Status == ChangeStatus.Applied ? "Written" : "Failed";

    /// <summary>How the result is drawn.</summary>
    public StateTone ResultTone => Entry.Change.Status == ChangeStatus.Applied ? StateTone.Positive : StateTone.Negative;

    /// <summary>Why it failed, or empty.</summary>
    public string Reason => Entry.Change.FailureReason ?? string.Empty;

    /// <summary>The raw values, for the details pane.</summary>
    public string RawText =>
        $"Before: {Entry.Change.ReplacedValue?.ToString() ?? "absent"}\nAfter: {Op.NewValue?.ToString() ?? "absent"}\nScope: {Op.Scope}\nTarget: {Op.Target}\nBatch: {Entry.BatchId}";

    /// <summary>1 registry, 2 startup, 3 firewall, 4 environment, 5 Bluetooth.</summary>
    public int Area => Op.Address.Store switch
    {
        SettingStore.FirewallRuleEnabled or SettingStore.FirewallOwnRule => 3,
        SettingStore.BluetoothName => 5,
        SettingStore.ScheduledTask or SettingStore.Service => 2,
        _ when Op.LeverId.StartsWith("startup.", StringComparison.Ordinal) => 2,
        _ when Op.LeverId.StartsWith("env", StringComparison.OrdinalIgnoreCase) => 4,
        _ => 1,
    };

    /// <summary>What to search the web for: the setting and where it lives.</summary>
    public string SearchQuery => Op.Address.IsRegistry ? $"{Op.Address.Path} {Op.Address.Name}" : $"{Op.AppDisplayName} {Op.LeverId}";

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => $"{AppText}, {SettingText}, {ResultText}";
}
