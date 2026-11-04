namespace WinLevers.Core.Defender;

/// <summary>Microsoft Defender Antivirus as it reports itself.</summary>
public sealed record DefenderStatus
{
    /// <summary>"Normal", "Passive" (another antivirus is in charge), "EDR Block" or "Not running".</summary>
    public string Mode { get; init; } = string.Empty;

    /// <summary>Whether the antivirus is on.</summary>
    public bool AntivirusEnabled { get; init; }

    /// <summary>Whether files are checked as they are opened.</summary>
    public bool RealTimeProtection { get; init; }

    /// <summary>Whether behaviour monitoring is on.</summary>
    public bool BehaviorMonitor { get; init; }

    /// <summary>Whether downloads and attachments are checked.</summary>
    public bool DownloadProtection { get; init; }

    /// <summary>Whether network inspection is on.</summary>
    public bool NetworkInspection { get; init; }

    /// <summary>Whether tamper protection stops other programs switching Defender off.</summary>
    public bool TamperProtection { get; init; }

    /// <summary>The security intelligence version.</summary>
    public string SignatureVersion { get; init; } = string.Empty;

    /// <summary>When the security intelligence was last updated.</summary>
    public DateTimeOffset? SignaturesUpdated { get; init; }

    /// <summary>Whether Defender itself says its intelligence is out of date.</summary>
    public bool SignaturesOutOfDate { get; init; }

    /// <summary>When a quick scan last finished.</summary>
    public DateTimeOffset? QuickScanEnded { get; init; }

    /// <summary>When a full scan last finished.</summary>
    public DateTimeOffset? FullScanEnded { get; init; }

    /// <summary>The engine version.</summary>
    public string EngineVersion { get; init; } = string.Empty;

    /// <summary>The platform version.</summary>
    public string ProductVersion { get; init; } = string.Empty;
}

/// <summary>One threat Defender found, joined with what it knows about that threat.</summary>
public sealed record DefenderDetection
{
    /// <summary>Defender's id for the threat.</summary>
    public long ThreatId { get; init; }

    /// <summary>"Trojan:Win32/Wacatac.B!ml".</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Low, Moderate, High or Severe.</summary>
    public string Severity { get; init; } = "Unknown";

    /// <summary>Trojan, Adware, Potentially unwanted software and so on.</summary>
    public string Category { get; init; } = "Unknown";

    /// <summary>When it was first detected.</summary>
    public DateTimeOffset? Detected { get; init; }

    /// <summary>What it was found in: files, processes, registry keys, downloads.</summary>
    public IReadOnlyList<string> Resources { get; init; } = [];

    /// <summary>The program that brought it in, when known.</summary>
    public string? Process { get; init; }

    /// <summary>Who was signed in.</summary>
    public string? User { get; init; }

    /// <summary>How it was found: real-time protection, a scan, a download.</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>What became of it: quarantined, removed, allowed, failed.</summary>
    public string Outcome { get; init; } = string.Empty;

    /// <summary>Whether Defender's action worked.</summary>
    public bool ActionSucceeded { get; init; }

    /// <summary>Whether it is still active on the PC.</summary>
    public bool IsActive { get; init; }

    /// <summary>Whether it ran before it was caught.</summary>
    public bool DidRun { get; init; }

    /// <summary>The first prefix of the name: "Trojan", "PUA", "HackTool".</summary>
    public string Family => Name.IndexOf(':') is > 0 and var colon ? Name[..colon] : Category;

    /// <summary>The names Defender gives severities and categories, by their ids.</summary>
    public static string SeverityName(int id) => id switch
    {
        1 => "Low",
        2 => "Moderate",
        4 => "High",
        5 => "Severe",
        _ => "Unknown",
    };

    /// <summary>Defender's threat categories, by id.</summary>
    public static string CategoryName(int id) => id switch
    {
        1 => "Adware",
        2 => "Spyware",
        3 => "Password stealer",
        4 => "Trojan downloader",
        5 => "Worm",
        6 => "Backdoor",
        8 => "Trojan",
        9 => "Email flooder",
        11 => "Dialer",
        12 => "Monitoring software",
        13 => "Browser modifier",
        16 => "Joke program",
        17 => "Exploit",
        19 => "Tool",
        21 => "Remote control software",
        22 => "Trojan clicker",
        23 => "Trojan dropper",
        25 => "Trojan proxy",
        27 => "Virus",
        30 => "Potentially unwanted software",
        32 => "Trojan notifier",
        34 => "Software bundler",
        36 => "Ransomware",
        37 => "Hacking tool",
        42 => "Behaviour",
        43 => "Vulnerability",
        46 => "Enterprise unwanted software",
        _ => "Other",
    };

    /// <summary>How a detection was found, by DetectionSourceTypeID.</summary>
    public static string SourceName(int id) => id switch
    {
        1 => "Signed in user's scan",
        2 => "Scan",
        3 => "Real-time protection",
        4 => "Real-time protection",
        5 => "Download",
        6 => "Network inspection",
        7 => "Antimalware scan interface",
        8 => "Early launch",
        _ => "Unknown",
    };

    /// <summary>What became of a detection, by ThreatStatusID.</summary>
    public static string StatusName(int id) => id switch
    {
        1 => "Detected",
        2 => "Cleaned",
        3 => "Quarantined",
        4 => "Removed",
        5 => "Allowed",
        6 => "Blocked",
        102 or 103 or 104 or 105 or 106 or 107 => "Action failed",
        _ => "Unknown",
    };
}

/// <summary>One line of Defender's own event log, read into words.</summary>
/// <param name="When">When it happened.</param>
/// <param name="Id">The event id.</param>
/// <param name="Kind">Scan, Detection, Update, Protection or Health.</param>
/// <param name="Title">What happened, in words.</param>
/// <param name="Message">Defender's own text.</param>
public sealed record DefenderEvent(DateTimeOffset When, int Id, string Kind, string Title, string Message)
{
    /// <summary>The kind and title Defender's event ids mean.</summary>
    public static (string Kind, string Title) Describe(int id) => id switch
    {
        1000 => ("Scan", "Scan started"),
        1001 => ("Scan", "Scan finished"),
        1002 => ("Scan", "Scan stopped before it finished"),
        1005 => ("Scan", "Scan failed"),
        1006 or 1116 => ("Detection", "Malware or unwanted software found"),
        1007 or 1117 => ("Detection", "Action taken to protect the PC"),
        1008 or 1118 or 1119 => ("Detection", "Action against a threat failed"),
        1009 => ("Detection", "Item restored from quarantine"),
        1011 => ("Detection", "Item deleted from quarantine"),
        1013 => ("Detection", "Detection history deleted"),
        1015 => ("Detection", "Suspicious behaviour found"),
        1121 or 1122 => ("Detection", "Blocked by an attack surface reduction rule"),
        1123 or 1124 => ("Detection", "Blocked by controlled folder access"),
        2000 => ("Update", "Security intelligence updated"),
        2001 => ("Update", "Security intelligence update failed"),
        2002 => ("Update", "Engine updated"),
        2003 => ("Update", "Engine update failed"),
        2010 => ("Update", "Cloud intelligence used"),
        2011 => ("Update", "Dynamic intelligence removed"),
        3002 => ("Protection", "Real-time protection hit a problem"),
        5000 => ("Protection", "Real-time protection turned on"),
        5001 => ("Protection", "Real-time protection turned off"),
        5004 => ("Protection", "Real-time protection settings changed"),
        5007 => ("Protection", "Settings changed"),
        5008 => ("Protection", "Engine failed"),
        5010 => ("Protection", "Scanning for spyware turned off"),
        5012 => ("Protection", "Scanning for viruses turned off"),
        5013 => ("Protection", "Tamper protection blocked a change"),
        1150 => ("Health", "Running and healthy"),
        1151 => ("Health", "Health report"),
        1152 => ("Health", "Running and healthy"),
        _ => ("Other", $"Event {id}"),
    };
}

/// <summary>Which scan to run.</summary>
public enum DefenderScan
{
    /// <summary>The places malware usually hides; a few minutes.</summary>
    Quick = 1,

    /// <summary>Every file on every drive; can take an hour or more.</summary>
    Full = 2,

    /// <summary>One file or folder.</summary>
    Custom = 3,
}

/// <summary>Reads and drives Microsoft Defender Antivirus, without administrator rights.</summary>
public interface IDefender
{
    /// <summary>Its status, or null when Defender is not there to ask. Never throws.</summary>
    Task<DefenderStatus?> StatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Every detection Defender still remembers, newest first. Never throws.</summary>
    Task<(IReadOnlyList<DefenderDetection> Detections, string? Problem)> DetectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Its event log since a moment, newest first. Never throws.</summary>
    Task<(IReadOnlyList<DefenderEvent> Events, string? Problem)> EventsAsync(DateTimeOffset since, CancellationToken cancellationToken = default);

    /// <summary>Runs a scan to the end, passing on each line Defender prints. Returns whether it found anything and what it said.</summary>
    Task<(bool Clean, string Summary)> ScanAsync(DefenderScan scan, string? path, IProgress<string> output, CancellationToken cancellationToken);

    /// <summary>Asks Defender for the latest security intelligence.</summary>
    Task<(bool Ok, string Summary)> UpdateSignaturesAsync(CancellationToken cancellationToken);

    /// <summary>Asks Defender to stop the scan it is running, whoever started it.</summary>
    Task CancelScanAsync() => Task.CompletedTask;
}

/// <summary>Reads a scan still under way from Defender's log.</summary>
public static class DefenderScans
{
    /// <summary>The most recent scan that started and has not finished, stopped or failed since, or null.</summary>
    /// <remarks>
    /// A scan runs in Defender's service, not in the program that asked for
    /// it, so it carries on after that program closes; the log is where it
    /// can still be seen. A restart cuts a scan off without logging its end,
    /// so one that started before the PC last booted, or more than a day ago,
    /// is taken as interrupted rather than still running.
    /// </remarks>
    public static DefenderEvent? Running(IEnumerable<DefenderEvent> events, DateTimeOffset now, DateTimeOffset? booted = null)
    {
        var scans = events.Where(e => e.Id is 1000 or 1001 or 1002 or 1005).OrderByDescending(e => e.When).ToList();
        return scans.FirstOrDefault() is { Id: 1000 } started && now - started.When < TimeSpan.FromDays(1) && (booted is null || started.When > booted)
            ? started
            : null;
    }

    /// <summary>"Full Scan", "Quick Scan", from a start event's text, or "A scan".</summary>
    public static string Kind(DefenderEvent started)
    {
        var line = started.Message.Split('\n').FirstOrDefault(l => l.Contains("Scan Parameters", StringComparison.OrdinalIgnoreCase));
        var value = line?[(line.IndexOf(':') + 1)..].Trim();
        return value is { Length: > 0 } ? value : "A scan";
    }
}
