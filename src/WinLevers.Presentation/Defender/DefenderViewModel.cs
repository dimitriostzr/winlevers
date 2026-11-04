using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Defender;
using WinLevers.Presentation.Logs;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Defender;

/// <summary>One protection Defender reports, as a line: an icon and words, never colour alone.</summary>
/// <param name="Name">"Real-time protection".</param>
/// <param name="IsOn">Whether it is on.</param>
/// <param name="Detail">What it does.</param>
public sealed record ProtectionRow(string Name, bool IsOn, string Detail)
{
    /// <summary>"On" or "Off".</summary>
    public string State => IsOn ? "On" : "Off";

    /// <summary>A tick or a warning.</summary>
    public string Glyph => IsOn ? "" : "";

    /// <summary>Green or red.</summary>
    public StateTone Tone => IsOn ? StateTone.Positive : StateTone.Negative;
}

/// <summary>A count in the analysis: a name, how many, and its share for the bar.</summary>
public sealed record CountRow(string Name, int Count, double Fraction)
{
    /// <summary>The count as text.</summary>
    public string CountText => Count.ToString(CultureInfo.CurrentCulture);
}

/// <summary>The Defender area: status and scans, the detection history and its analysis, and Defender's own log.</summary>
/// <remarks>
/// Everything is read without administrator rights, and scans and updates run
/// the same way Windows Security runs them. Nothing here turns protection
/// off: Defender's switches belong to Windows Security and tamper protection.
/// </remarks>
public sealed partial class DefenderViewModel(IDefender defender, TimeProvider? clock = null) : ObservableObject, IReportable
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private List<DefenderEvent> _events = [];
    private CancellationTokenSource? _stop;
    private bool _loaded;

    /// <summary>Defender's status, or null when it could not be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Headline), nameof(HeadlineTone), nameof(HeadlineGlyph), nameof(SignaturesText), nameof(LastScanText), nameof(VersionsText))]
    public partial DefenderStatus? Status { get; set; }

    /// <summary>Each protection and whether it is on.</summary>
    public ObservableCollection<ProtectionRow> Protections { get; } = [];

    /// <summary>The detection history, newest first.</summary>
    public ObservableCollection<DefenderDetection> Detections { get; } = [];

    /// <summary>The detection selected for its details.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDetection), nameof(SelectedResources))]
    public partial DefenderDetection? SelectedDetection { get; set; }

    /// <summary>Detections by category, most first.</summary>
    public ObservableCollection<CountRow> ByCategory { get; } = [];

    /// <summary>Detections by severity, worst first.</summary>
    public ObservableCollection<CountRow> BySeverity { get; } = [];

    /// <summary>The files and processes detected most often.</summary>
    public ObservableCollection<CountRow> TopPlaces { get; } = [];

    /// <summary>Detections per week, from the event log, oldest first.</summary>
    public ObservableCollection<BarItem> Weeks { get; } = [];

    /// <summary>The event log rows the filters let through.</summary>
    public ObservableCollection<DefenderEvent> Events { get; } = [];

    /// <summary>The event selected for its full text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedEvent))]
    public partial DefenderEvent? SelectedEvent { get; set; }

    /// <summary>0 every kind; then Scan, Detection, Update, Protection, Health.</summary>
    [ObservableProperty]
    public partial int EventKindIndex { get; set; }

    /// <summary>Narrows the event log to lines containing this.</summary>
    [ObservableProperty]
    public partial string EventSearch { get; set; } = string.Empty;

    /// <summary>How far back the event log is read: 7, 30 or 90 days.</summary>
    [ObservableProperty]
    public partial int DaysIndex { get; set; } = 1;

    /// <summary>Whether anything is being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    /// <summary>Whether a scan or update is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsScanning { get; set; }

    /// <summary>What the running scan is doing, or how the last one ended.</summary>
    [ObservableProperty]
    public partial string ScanStatus { get; set; } = string.Empty;

    /// <summary>A scan Defender is still running that this page did not start, or that outlived the window that did; empty when none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRunningScan))]
    public partial string RunningScan { get; set; } = string.Empty;

    /// <summary>Whether such a scan is running.</summary>
    public bool HasRunningScan => RunningScan.Length > 0;

    /// <summary>What the last intelligence update did, or empty.</summary>
    [ObservableProperty]
    public partial string IntelligenceStatus { get; set; } = string.Empty;

    /// <summary>The path for a custom scan.</summary>
    [ObservableProperty]
    public partial string CustomPath { get; set; } = string.Empty;

    /// <summary>What got in the way of reading, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblems))]
    public partial string Problems { get; set; } = string.Empty;

    /// <summary>Whether anything could not be read.</summary>
    public bool HasProblems => Problems.Length > 0;

    /// <summary>A line summing up the detections.</summary>
    [ObservableProperty]
    public partial string DetectionSummary { get; set; } = string.Empty;

    /// <summary>A line summing up the event log.</summary>
    [ObservableProperty]
    public partial string EventSummary { get; set; } = string.Empty;

    /// <summary>Whether nothing is running.</summary>
    public bool IsIdle => !IsBusy && !IsScanning;

    /// <summary>Whether the history is empty.</summary>
    public bool HasNoDetections => _loaded && Detections.Count == 0;

    /// <summary>Whether a detection's details are shown.</summary>
    public bool HasSelectedDetection => SelectedDetection is not null;

    /// <summary>Whether an event's text is shown.</summary>
    public bool HasSelectedEvent => SelectedEvent is not null;

    /// <summary>The selected detection's files and processes, one per line.</summary>
    public string SelectedResources => SelectedDetection is { Resources.Count: > 0 } d ? string.Join(Environment.NewLine, d.Resources) : "Not recorded";

    /// <summary>Whether Defender is protecting the PC, in a few words.</summary>
    public string Headline => Status switch
    {
        null => "Defender could not be read",
        { Mode: "Passive" or "Passive Mode" } => "Another antivirus is in charge; Defender is standing by",
        { AntivirusEnabled: false } => "Defender antivirus is off",
        { RealTimeProtection: false } => "Real-time protection is off",
        { SignaturesOutOfDate: true } => "Protected, but the security intelligence is out of date",
        _ => "This PC is protected",
    };

    /// <summary>How the headline is drawn.</summary>
    public StateTone HeadlineTone => Status switch
    {
        null => StateTone.Muted,
        { AntivirusEnabled: false } or { RealTimeProtection: false } => StateTone.Negative,
        { SignaturesOutOfDate: true } or { Mode: "Passive" or "Passive Mode" } => StateTone.Caution,
        _ => StateTone.Positive,
    };

    /// <summary>The headline's icon: a shield with a tick, or a warning.</summary>
    public string HeadlineGlyph => HeadlineTone == StateTone.Positive ? "" : "";

    /// <summary>"Version 1.463.104.0, updated 2026-11-03 05:26 (9 hours ago)".</summary>
    public string SignaturesText => Status is null ? string.Empty
        : $"Version {Status.SignatureVersion}" + (Status.SignaturesUpdated is { } at ? $", updated {Local(at)} ({Ago(at)})" : string.Empty);

    /// <summary>When each kind of scan last finished.</summary>
    public string LastScanText => Status is null ? string.Empty
        : $"Quick scan {(Status.QuickScanEnded is { } q ? $"{Local(q)} ({Ago(q)})" : "never")} · full scan {(Status.FullScanEnded is { } f ? $"{Local(f)} ({Ago(f)})" : "never")}";

    /// <summary>The engine and platform versions.</summary>
    public string VersionsText => Status is null ? string.Empty : $"Engine {Status.EngineVersion} · platform {Status.ProductVersion} · mode {Status.Mode}";

    /// <inheritdoc/>
    public string ReportTitle => "Microsoft Defender";

    /// <inheritdoc/>
    public string ReportSlug => "defender";

    /// <summary>Reads everything the first time the area is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded && !IsBusy)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads the status, the detection history and the event log again.</summary>
    public async Task RefreshAsync()
    {
        IsBusy = true;

        try
        {
            var status = defender.StatusAsync();
            var detections = defender.DetectionsAsync();
            var events = defender.EventsAsync(_clock.GetUtcNow().AddDays(-Days));

            Status = await status;
            BuildProtections();

            var (found, detectionProblem) = await detections;
            var (log, eventProblem) = await events;
            _events = [.. log];

            Detections.Clear();

            foreach (var detection in found)
            {
                Detections.Add(detection);
            }

            Analyse();
            ApplyEventFilter();
            OnPropertyChanged(nameof(HasNoDetections));
            var booted = DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
            RunningScan = !IsScanning && DefenderScans.Running(_events, _clock.GetUtcNow(), booted) is { } running
                ? $"{DefenderScans.Kind(running)} started {Local(running.When)} is still running in Defender's service and keeps the processor busy until it finishes. It carries on whether or not WinLevers is open."
                : string.Empty;
            Problems = string.Join(" ", new[] { Status is null ? "Defender's status could not be read: it may be turned off or replaced by another antivirus." : null, detectionProblem, eventProblem }.OfType<string>());
            _loaded = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Runs a scan, showing what Defender prints as it goes, then reads everything again.</summary>
    public async Task ScanAsync(DefenderScan scan)
    {
        if (!IsIdle)
        {
            return;
        }

        IsScanning = true;
        _stop = new CancellationTokenSource();
        var started = _clock.GetUtcNow();
        ScanStatus = scan switch
        {
            DefenderScan.Quick => "Quick scan running: usually a few minutes…",
            DefenderScan.Full => "Full scan running: this can take an hour or more…",
            _ => $"Scanning {CustomPath}…",
        };

        try
        {
            var (_, summary) = await defender.ScanAsync(scan, scan == DefenderScan.Custom ? CustomPath : null, new Progress<string>(_ => { }), _stop.Token);
            ScanStatus = $"{summary} Took {Duration(_clock.GetUtcNow() - started)}.";
        }
        finally
        {
            _stop.Dispose();
            _stop = null;
            IsScanning = false;
        }

        await RefreshAsync();
    }

    /// <summary>Asks Defender for the latest security intelligence.</summary>
    public async Task UpdateSignaturesAsync()
    {
        if (!IsIdle)
        {
            return;
        }

        IsScanning = true;
        IntelligenceStatus = "Updating security intelligence…";

        try
        {
            var (_, summary) = await defender.UpdateSignaturesAsync(CancellationToken.None);
            IntelligenceStatus = summary;
        }
        finally
        {
            IsScanning = false;
        }

        await RefreshAsync();
    }

    /// <summary>Stops a scan Defender is running that this page is not waiting on.</summary>
    public async Task StopRunningAsync()
    {
        RunningScan = "Stopping the scan…";
        await defender.CancelScanAsync();
        await Task.Delay(3000);
        await RefreshAsync();

        if (HasRunningScan)
        {
            RunningScan += " It could not be stopped from here: a scan Windows started itself needs Windows Security (Virus & threat protection, then Cancel under the scan) or WinLevers run as administrator.";
        }
    }

    /// <summary>What a full scan costs, said before it starts.</summary>
    public static string FullScanWarning =>
        "A full scan reads every file on every drive. It usually takes an hour or more, and Defender keeps most of the processor busy until it is done, so the PC may feel slow."
        + Environment.NewLine + Environment.NewLine
        + "It runs in Defender's own service: it carries on if you close WinLevers. Stop here, or in Windows Security, cancels it.";

    /// <summary>Stops the running scan.</summary>
    public void Stop()
    {
        _stop?.Cancel();
        ScanStatus = "Stopping the scan…";
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Defender detections",
        "Every threat Microsoft Defender still has in its history, newest first.",
        ["Detected", "Threat", "Severity", "Category", "Outcome", "Found by", "Where"],
        [
            .. Detections.Select(d => (IReadOnlyList<string>)
            [
                d.Detected is { } at ? Local(at) : string.Empty, d.Name, d.Severity, d.Category, d.Outcome, d.Source, string.Join("; ", d.Resources),
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        new ReportTable("Protection", Headline, ["Protection", "State"], [.. Protections.Select(p => (IReadOnlyList<string>)[p.Name, p.State])]),
        CsvTable(),
        new ReportTable("Recent Defender events", $"The last {Days} days, newest first, at most 200.", ["When", "Kind", "What"],
            [.. _events.Take(200).Select(e => (IReadOnlyList<string>)[Local(e.When), e.Kind, e.Title])]),
    ];

    /// <summary>A moment that may be missing, in local time.</summary>
    public static string When(DateTimeOffset? at) => at is { } value ? Local(value) : "Unknown";

    /// <summary>A moment in local time, as the pages write it.</summary>
    public static string Local(DateTimeOffset at) => at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    partial void OnEventKindIndexChanged(int value) => ApplyEventFilter();

    partial void OnEventSearchChanged(string value) => ApplyEventFilter();

    partial void OnDaysIndexChanged(int value)
    {
        if (_loaded)
        {
            _ = RefreshAsync();
        }
    }

    private int Days => DaysIndex switch
    {
        0 => 7,
        2 => 90,
        _ => 30,
    };

    private string Ago(DateTimeOffset at)
    {
        var span = _clock.GetUtcNow() - at;
        return span.TotalMinutes < 2 ? "just now"
            : span.TotalHours < 1 ? $"{(int)span.TotalMinutes} minutes ago"
            : span.TotalDays < 1 ? $"{(int)span.TotalHours} hours ago"
            : span.TotalDays < 2 ? "yesterday"
            : $"{(int)span.TotalDays} days ago";
    }

    private static string Duration(TimeSpan span) =>
        span.TotalMinutes < 1 ? $"{Math.Max(1, (int)span.TotalSeconds)} s" : span.TotalHours < 1 ? $"{(int)span.TotalMinutes} min" : $"{(int)span.TotalHours} h {span.Minutes} min";

    private void BuildProtections()
    {
        Protections.Clear();

        if (Status is not { } s)
        {
            return;
        }

        Protections.Add(new ProtectionRow("Antivirus", s.AntivirusEnabled, "Defender's antivirus engine"));
        Protections.Add(new ProtectionRow("Real-time protection", s.RealTimeProtection, "Checks files as they are opened, run or saved"));
        Protections.Add(new ProtectionRow("Behaviour monitoring", s.BehaviorMonitor, "Watches what programs do, not just what they are"));
        Protections.Add(new ProtectionRow("Download protection", s.DownloadProtection, "Checks downloads and attachments"));
        Protections.Add(new ProtectionRow("Network inspection", s.NetworkInspection, "Blocks known exploits in network traffic"));
        Protections.Add(new ProtectionRow("Tamper protection", s.TamperProtection, "Stops other programs switching Defender off"));
        Protections.Add(new ProtectionRow("Security intelligence up to date", !s.SignaturesOutOfDate, "Defender's own judgement of its definitions"));
    }

    private void Analyse()
    {
        static void Fill(ObservableCollection<CountRow> target, IEnumerable<(string Name, int Count)> counts)
        {
            target.Clear();
            var list = counts.ToList();
            var max = list.Count == 0 ? 1 : Math.Max(1, list.Max(c => c.Count));

            foreach (var (name, count) in list)
            {
                target.Add(new CountRow(name, count, (double)count / max));
            }
        }

        string[] severityOrder = ["Severe", "High", "Moderate", "Low", "Unknown"];
        Fill(ByCategory, Detections.GroupBy(d => d.Category).OrderByDescending(g => g.Count()).Select(g => (g.Key, g.Count())));
        Fill(BySeverity, Detections.GroupBy(d => d.Severity).OrderBy(g => Array.IndexOf(severityOrder, g.Key)).Select(g => (g.Key, g.Count())));
        Fill(TopPlaces, Detections.SelectMany(d => d.Resources.Count > 0 ? d.Resources : [d.Process ?? "Not recorded"])
            .Select(r => r.StartsWith("file:_", StringComparison.OrdinalIgnoreCase) ? r[6..] : r)
            .GroupBy(r => r, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(8).Select(g => (g.Key, g.Count())));

        // Detections per week from the log, which keeps them after the
        // history has been cleared.
        Weeks.Clear();
        var now = _clock.GetUtcNow();
        var weeks = Math.Max(1, Days / 7);
        var found = _events.Where(e => e.Id is 1006 or 1116).ToList();
        var counts = Enumerable.Range(0, weeks).Select(w => found.Count(e => (now - e.When).TotalDays >= (weeks - 1 - w) * 7 && (now - e.When).TotalDays < (weeks - w) * 7)).ToList();
        var top = Math.Max(1, counts.Max());

        for (var w = 0; w < weeks; w++)
        {
            var from = now.AddDays(-(weeks - w) * 7).ToLocalTime();
            Weeks.Add(new BarItem((double)counts[w] / top, $"Week of {from:yyyy-MM-dd}: {(counts[w] == 1 ? "1 detection" : $"{counts[w]} detections")}"));
        }

        var active = Detections.Count(d => d.IsActive);
        var ran = Detections.Count(d => d.DidRun);
        DetectionSummary = Detections.Count == 0
            ? $"No threats in Defender's history. Its log shows {(found.Count == 1 ? "1 detection" : $"{found.Count} detections")} in the last {Days} days."
            : $"{Detections.Count} in the history · {active} still active · {ran} ran before they were caught · {found.Count} in the log over the last {Days} days";
    }

    private void ApplyEventFilter()
    {
        string? kind = EventKindIndex switch
        {
            1 => "Scan",
            2 => "Detection",
            3 => "Update",
            4 => "Protection",
            5 => "Health",
            _ => null,
        };
        var text = EventSearch.Trim();

        Events.Clear();

        foreach (var e in _events)
        {
            if ((kind is null || e.Kind == kind)
                && (text.Length == 0 || e.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) || e.Message.Contains(text, StringComparison.CurrentCultureIgnoreCase)))
            {
                Events.Add(e);
            }
        }

        EventSummary = $"{Events.Count} of {_events.Count} events in the last {Days} days · " + string.Join(" · ", _events.GroupBy(e => e.Kind).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key.ToLowerInvariant()}"));
    }
}
