using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Logs;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Logs;

/// <summary>The Logs page: Windows' event logs, read with filters, searched, counted and charted.</summary>
/// <remarks>
/// A read asks Windows for exactly what the filters describe: logs, levels,
/// time range, event ids and sources, newest first up to a maximum. The
/// search box then narrows what was read, live, without reading again.
/// Statistics describe what the search leaves.
/// </remarks>
public sealed partial class LogsViewModel : ObservableObject, IReportable
{
    /// <summary>How many bars the events-over-time chart has.</summary>
    public const int Buckets = 48;

    private readonly ILogReader _reader;
    private readonly TimeProvider _clock;
    private List<LogRow> _all = [];
    private CancellationTokenSource? _cancel;
    private DateTimeOffset? _readFrom;
    private DateTimeOffset? _readTo;

    /// <summary>Creates the page.</summary>
    public LogsViewModel(ILogReader reader, TimeProvider? clock = null)
    {
        _reader = reader;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Every log on this PC, common ones first, for the "other log" box.</summary>
    public ObservableCollection<string> OtherLogs { get; } = [];

    /// <summary>The ready-made filters.</summary>
    public IReadOnlyList<LogPreset> Presets => LogPreset.Highlights;

    /// <summary>The events the search lets through, newest first.</summary>
    public ObservableCollection<LogRow> Rows { get; } = [];

    /// <summary>The chart's bars, oldest first.</summary>
    public ObservableCollection<BarItem> Bars { get; } = [];

    /// <summary>The sources that wrote most.</summary>
    public ObservableCollection<Tally> TopSources { get; } = [];

    /// <summary>The events that came up most.</summary>
    public ObservableCollection<Tally> TopEvents { get; } = [];

    /// <summary>Whether System is read.</summary>
    [ObservableProperty]
    public partial bool ReadSystem { get; set; } = true;

    /// <summary>Whether Application is read.</summary>
    [ObservableProperty]
    public partial bool ReadApplication { get; set; } = true;

    /// <summary>Whether Security is read; it needs administrator rights.</summary>
    [ObservableProperty]
    public partial bool ReadSecurity { get; set; }

    /// <summary>Whether Setup is read.</summary>
    [ObservableProperty]
    public partial bool ReadSetup { get; set; }

    /// <summary>One more log by name, or empty.</summary>
    [ObservableProperty]
    public partial string OtherLog { get; set; } = string.Empty;

    /// <summary>Whether critical events are read.</summary>
    [ObservableProperty]
    public partial bool Critical { get; set; } = true;

    /// <summary>Whether errors are read.</summary>
    [ObservableProperty]
    public partial bool Errors { get; set; } = true;

    /// <summary>Whether warnings are read.</summary>
    [ObservableProperty]
    public partial bool Warnings { get; set; } = true;

    /// <summary>Whether information events are read.</summary>
    [ObservableProperty]
    public partial bool Information { get; set; }

    /// <summary>Whether verbose events are read.</summary>
    [ObservableProperty]
    public partial bool Verbose { get; set; }

    /// <summary>0 last hour, 1 last 24 hours, 2 last 7 days, 3 last 30 days, 4 between two dates.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomPeriod))]
    public partial int Period { get; set; } = 1;

    /// <summary>Whether the period is two chosen dates.</summary>
    public bool IsCustomPeriod => Period == 4;

    /// <summary>The first day of a chosen period.</summary>
    [ObservableProperty]
    public partial DateTimeOffset? FromDate { get; set; }

    /// <summary>The last day of a chosen period, included.</summary>
    [ObservableProperty]
    public partial DateTimeOffset? ToDate { get; set; }

    /// <summary>Event ids to keep, as typed: "41, 6008, 7000-7002".</summary>
    [ObservableProperty]
    public partial string EventIds { get; set; } = string.Empty;

    /// <summary>Sources to keep, comma-separated, as Windows names them.</summary>
    [ObservableProperty]
    public partial string Sources { get; set; } = string.Empty;

    /// <summary>0 for 1,000, 1 for 5,000, 2 for 20,000 events at most.</summary>
    [ObservableProperty]
    public partial int MaxChoice { get; set; } = 1;

    /// <summary>Narrows what was read to messages, sources and ids that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    public partial bool IsReading { get; set; }

    /// <summary>What the page holds or is doing.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = "Choose what to read and press Read, or pick a highlight.";

    /// <summary>What could not be read, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblems))]
    public partial string Problems { get; set; } = string.Empty;

    /// <summary>Whether something could not be read.</summary>
    public bool HasProblems => Problems.Length > 0;

    /// <summary>The highlight the last read came from, with what it means, or empty.</summary>
    [ObservableProperty]
    public partial string PresetNote { get; set; } = string.Empty;

    /// <summary>The event whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial LogRow? Selected { get; set; }

    /// <summary>Whether an event's details are shown.</summary>
    public bool HasDetails => Selected is not null;

    /// <summary>Events listed now.</summary>
    [ObservableProperty]
    public partial string TotalText { get; set; } = "0";

    /// <summary>Critical events listed now.</summary>
    [ObservableProperty]
    public partial string CriticalText { get; set; } = "0";

    /// <summary>Errors listed now.</summary>
    [ObservableProperty]
    public partial string ErrorText { get; set; } = "0";

    /// <summary>Warnings listed now.</summary>
    [ObservableProperty]
    public partial string WarningText { get; set; } = "0";

    /// <summary>The chart's time span and scale, in words.</summary>
    [ObservableProperty]
    public partial string ChartCaption { get; set; } = string.Empty;

    /// <summary>The chart's first time label.</summary>
    [ObservableProperty]
    public partial string ChartStart { get; set; } = string.Empty;

    /// <summary>The chart's last time label.</summary>
    [ObservableProperty]
    public partial string ChartEnd { get; set; } = string.Empty;

    /// <summary>Whether anything has been read.</summary>
    public bool HasResults => _all.Count > 0;

    /// <inheritdoc/>
    public string ReportTitle => "Windows event logs";

    /// <inheritdoc/>
    public string ReportSlug => "event-logs";

    private int Max => MaxChoice switch { 0 => 1000, 2 => 20000, _ => 5000 };

    /// <summary>Fills the list of logs the first time the page is shown.</summary>
    public async Task ShowAsync()
    {
        if (OtherLogs.Count == 0)
        {
            var logs = await Task.Run(_reader.Logs);

            foreach (var log in logs)
            {
                OtherLogs.Add(log.Name);
            }
        }
    }

    /// <summary>The query the filters describe.</summary>
    public LogQuery BuildQuery()
    {
        var logs = new List<string>();

        if (ReadSystem) logs.Add("System");
        if (ReadApplication) logs.Add("Application");
        if (ReadSecurity) logs.Add("Security");
        if (ReadSetup) logs.Add("Setup");
        if (OtherLog.Trim() is { Length: > 0 } other) logs.Add(other);

        var levels = new List<LogLevel>();

        if (Critical) levels.Add(LogLevel.Critical);
        if (Errors) levels.Add(LogLevel.Error);
        if (Warnings) levels.Add(LogLevel.Warning);
        if (Information) levels.Add(LogLevel.Information);
        if (Verbose) levels.Add(LogLevel.Verbose);

        var now = _clock.GetUtcNow();
        var (from, to) = Period switch
        {
            0 => (now.AddHours(-1), (DateTimeOffset?)null),
            2 => (now.AddDays(-7), null),
            3 => (now.AddDays(-30), null),
            4 => (FromDate?.Date is { } f ? new DateTimeOffset(f, _clock.LocalTimeZone.GetUtcOffset(f)).ToUniversalTime() : (DateTimeOffset?)null,
                  ToDate?.Date is { } t ? new DateTimeOffset(t.AddDays(1), _clock.LocalTimeZone.GetUtcOffset(t)).ToUniversalTime() : (DateTimeOffset?)null),
            _ => ((DateTimeOffset?)now.AddDays(-1), (DateTimeOffset?)null),
        };

        var sources = Sources.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return new LogQuery(logs, levels, from, to, LogQuery.ParseIds(EventIds), sources, Max);
    }

    /// <summary>Reads what the filters describe.</summary>
    public async Task ReadAsync()
    {
        var query = BuildQuery();

        if (query.Logs.Count == 0 || query.Levels.Count == 0)
        {
            Status = query.Logs.Count == 0 ? "Choose at least one log." : "Choose at least one level.";
            return;
        }

        _cancel?.Cancel();
        _cancel = new CancellationTokenSource();
        IsReading = true;
        Status = "Reading…";
        Selected = null;

        var progress = new Progress<int>(n => Status = $"Reading… {n.ToString("N0", CultureInfo.CurrentCulture)} events so far");

        try
        {
            var result = await _reader.ReadAsync(query, progress, _cancel.Token);

            _all = [.. result.Entries.Select(e => new LogRow(e))];
            _readFrom = query.FromUtc ?? (result.Entries.Count > 0 ? result.Entries[^1].TimeUtc : null);
            _readTo = query.ToUtc ?? _clock.GetUtcNow();
            Problems = string.Join(Environment.NewLine, result.Problems);
            ApplyFilter();

            Status = $"{result.Entries.Count.ToString("N0", CultureInfo.CurrentCulture)} events read from {string.Join(", ", query.Logs)}"
                     + (result.Truncated ? $" · stopped at the newest {query.Max.ToString("N0", CultureInfo.CurrentCulture)}; narrow the filters or raise the limit to see more" : string.Empty)
                     + (_cancel.IsCancellationRequested ? " · stopped" : string.Empty);
        }
        finally
        {
            IsReading = false;
            OnPropertyChanged(nameof(HasResults));
        }
    }

    /// <summary>Stops a read; what was read so far is kept.</summary>
    public void Cancel() => _cancel?.Cancel();

    /// <summary>Sets the filters to a highlight and reads.</summary>
    public async Task ApplyPresetAsync(LogPreset preset)
    {
        ReadSystem = preset.Logs.Contains("System");
        ReadApplication = preset.Logs.Contains("Application");
        ReadSecurity = preset.Logs.Contains("Security");
        ReadSetup = preset.Logs.Contains("Setup");
        OtherLog = string.Empty;
        Critical = preset.Levels.Contains(LogLevel.Critical);
        Errors = preset.Levels.Contains(LogLevel.Error);
        Warnings = preset.Levels.Contains(LogLevel.Warning);
        Information = preset.Levels.Contains(LogLevel.Information);
        Verbose = preset.Levels.Contains(LogLevel.Verbose);
        EventIds = string.Join(", ", preset.EventIds);
        Sources = string.Join(", ", preset.Sources);
        Search = string.Empty;

        if (Period < 2)
        {
            Period = 3;
        }

        PresetNote = $"{preset.Name}: {preset.Why}";
        await ReadAsync();
    }

    /// <summary>Clears every filter back to the defaults.</summary>
    public void ResetFilters()
    {
        ReadSystem = ReadApplication = true;
        ReadSecurity = ReadSetup = false;
        OtherLog = EventIds = Sources = Search = PresetNote = string.Empty;
        Critical = Errors = Warnings = true;
        Information = Verbose = false;
        Period = 1;
    }

    /// <summary>Narrows the list to one source, from the top-sources list.</summary>
    public void FilterTo(string text) => Search = text;

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Events",
        "Windows events as read and searched on the Logs page, newest first.",
        ["Time", "Level", "Log", "Source", "Event ID", "Task", "Message"],
        [
            .. Rows.Select(r => (IReadOnlyList<string>)
            [
                r.TimeText, r.LevelText, r.Entry.Log, r.Entry.Source, r.Entry.EventId.ToString(CultureInfo.InvariantCulture), r.Entry.Task, r.Entry.Message,
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        new("Summary", Status, ["Level", "Events"],
        [
            ["All", TotalText], ["Critical", CriticalText], ["Error", ErrorText], ["Warning", WarningText],
        ]),
        new("Top sources", null, ["Source", "Events", "Share"],
            [.. TopSources.Select(t => (IReadOnlyList<string>)[t.Name, t.Count.ToString(CultureInfo.InvariantCulture), t.Share.ToString("P0", CultureInfo.InvariantCulture)])]),
        new("Top events", null, ["Event", "Events", "Share"],
            [.. TopEvents.Select(t => (IReadOnlyList<string>)[t.Name, t.Count.ToString(CultureInfo.InvariantCulture), t.Share.ToString("P0", CultureInfo.InvariantCulture)])]),
        CsvTable(),
    ];

    partial void OnSearchChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var row in _all)
        {
            if (text.Length == 0
                || row.Entry.Source.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.Entry.Message.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || row.Entry.EventId.ToString(CultureInfo.InvariantCulture) == text
                || $"{row.Entry.Source} {row.Entry.EventId}".Equals(text, StringComparison.OrdinalIgnoreCase))
            {
                Rows.Add(row);
            }
        }

        Describe();
    }

    private void Describe()
    {
        var entries = Rows.Select(r => r.Entry).ToList();
        var levels = LogStats.ByLevel(entries);

        TotalText = entries.Count.ToString("N0", CultureInfo.CurrentCulture);
        CriticalText = levels.GetValueOrDefault(LogLevel.Critical).ToString("N0", CultureInfo.CurrentCulture);
        ErrorText = levels.GetValueOrDefault(LogLevel.Error).ToString("N0", CultureInfo.CurrentCulture);
        WarningText = levels.GetValueOrDefault(LogLevel.Warning).ToString("N0", CultureInfo.CurrentCulture);

        TopSources.Clear();

        foreach (var tally in LogStats.TopSources(entries, 8))
        {
            TopSources.Add(tally);
        }

        TopEvents.Clear();

        foreach (var tally in LogStats.TopEvents(entries, 8))
        {
            TopEvents.Add(tally);
        }

        var buckets = LogStats.Histogram(entries, _readFrom, _readTo, Buckets);
        var peak = Math.Max(1, buckets.Count == 0 ? 1 : buckets.Max(b => b.Count));
        var span = buckets.Count == 0 ? TimeSpan.Zero : buckets[^1].EndUtc - buckets[0].StartUtc;
        var format = span <= TimeSpan.FromDays(1.5) ? "HH:mm" : "d MMM HH:mm";

        Bars.Clear();

        foreach (var bucket in buckets)
        {
            Bars.Add(new BarItem(
                (double)bucket.Count / peak,
                $"{bucket.StartUtc.ToLocalTime().ToString(format, CultureInfo.CurrentCulture)} – {bucket.EndUtc.ToLocalTime().ToString(format, CultureInfo.CurrentCulture)}: "
                + $"{bucket.Count} event{(bucket.Count == 1 ? string.Empty : "s")}, {bucket.Problems} critical, errors or warnings"));
        }

        ChartStart = buckets.Count == 0 ? string.Empty : buckets[0].StartUtc.ToLocalTime().ToString(format, CultureInfo.CurrentCulture);
        ChartEnd = buckets.Count == 0 ? string.Empty : buckets[^1].EndUtc.ToLocalTime().ToString(format, CultureInfo.CurrentCulture);
        ChartCaption = buckets.Count == 0 ? string.Empty : $"Events over time · each bar is {Width(buckets[0].EndUtc - buckets[0].StartUtc)} · tallest {peak.ToString("N0", CultureInfo.CurrentCulture)}";
    }

    private static string Width(TimeSpan span) =>
        span.TotalMinutes < 90 ? $"{Math.Max(1, Math.Round(span.TotalMinutes))} minutes"
        : span.TotalHours < 36 ? $"{Math.Round(span.TotalHours, 1).ToString(CultureInfo.CurrentCulture)} hours"
        : $"{Math.Round(span.TotalDays, 1).ToString(CultureInfo.CurrentCulture)} days";
}

/// <summary>One bar of the chart.</summary>
/// <param name="Fraction">Its height as a share of the tallest, 0 to 1.</param>
/// <param name="Tooltip">What it counts, in words.</param>
public sealed record BarItem(double Fraction, string Tooltip);

/// <summary>One event as a row.</summary>
public sealed class LogRow(LogEntry entry)
{
    /// <summary>The event.</summary>
    public LogEntry Entry { get; } = entry;

    /// <summary>When, in local time.</summary>
    public string TimeText => Entry.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);

    /// <summary>"Critical", "Error" and so on.</summary>
    public string LevelText => Entry.Level.ToString();

    /// <summary>An icon that says the level as well as the colour does.</summary>
    public string LevelGlyph => Entry.Level switch
    {
        LogLevel.Critical or LogLevel.Error => "",
        LogLevel.Warning => "",
        _ => "",
    };

    /// <summary>How the level is drawn.</summary>
    public StateTone LevelTone => Entry.Level switch
    {
        LogLevel.Critical or LogLevel.Error => StateTone.Negative,
        LogLevel.Warning => StateTone.Caution,
        _ => StateTone.Muted,
    };

    /// <summary>The source without the "Microsoft-Windows-" every other source starts with.</summary>
    public string SourceText => Entry.Source.StartsWith("Microsoft-Windows-", StringComparison.OrdinalIgnoreCase) ? Entry.Source[18..] : Entry.Source;

    /// <summary>The message's first line.</summary>
    public string Headline => Entry.Message.Split('\n', 2)[0].Trim();

    /// <summary>Everything else about it, for the details pane.</summary>
    public string FactsText =>
        $"Log: {Entry.Log}\nSource: {Entry.Source}\nEvent ID: {Entry.EventId}"
        + (Entry.Task.Length > 0 ? $"\nTask: {Entry.Task}" : string.Empty)
        + (Entry.User.Length > 0 ? $"\nUser: {Entry.User}" : string.Empty)
        + (Entry.ProcessId is { } pid ? $"\nProcess: {pid}" : string.Empty)
        + (Entry.RecordId is { } record ? $"\nRecord: {record}" : string.Empty)
        + (Entry.Computer.Length > 0 ? $"\nComputer: {Entry.Computer}" : string.Empty);

    /// <summary>What to search the web for: the event id and source, the way people write about them.</summary>
    public string SearchQuery => $"Event ID {Entry.EventId} {Entry.Source}";

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => $"{LevelText}, {SourceText} {Entry.EventId}, {TimeText}";
}
