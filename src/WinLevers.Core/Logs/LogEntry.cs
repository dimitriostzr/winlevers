using System.Globalization;
using System.Text;

namespace WinLevers.Core.Logs;

/// <summary>How serious an event is, numbered as Windows numbers it.</summary>
public enum LogLevel
{
    /// <summary>Critical: the system or an app stopped working.</summary>
    Critical = 1,

    /// <summary>Error: something failed.</summary>
    Error = 2,

    /// <summary>Warning: something may go wrong.</summary>
    Warning = 3,

    /// <summary>Information: something happened.</summary>
    Information = 4,

    /// <summary>Verbose: detail for troubleshooting.</summary>
    Verbose = 5,
}

/// <summary>One event from a Windows event log.</summary>
/// <param name="Log">The log it is in, such as System.</param>
/// <param name="Source">The provider that wrote it, such as Microsoft-Windows-Kernel-Power.</param>
/// <param name="EventId">Its event id.</param>
/// <param name="Level">How serious it is.</param>
/// <param name="TimeUtc">When it happened.</param>
/// <param name="Message">Its text, as Event Viewer shows it.</param>
public sealed record LogEntry(string Log, string Source, int EventId, LogLevel Level, DateTimeOffset TimeUtc, string Message)
{
    /// <summary>Its record number in the log.</summary>
    public long? RecordId { get; init; }

    /// <summary>The task category, or empty.</summary>
    public string Task { get; init; } = string.Empty;

    /// <summary>The account it ran as, or empty.</summary>
    public string User { get; init; } = string.Empty;

    /// <summary>The process that wrote it, or null.</summary>
    public int? ProcessId { get; init; }

    /// <summary>The computer it came from.</summary>
    public string Computer { get; init; } = string.Empty;
}

/// <summary>A Windows event log that can be read.</summary>
/// <param name="Name">Its name, such as System or Microsoft-Windows-PowerShell/Operational.</param>
/// <param name="IsCommon">Whether it is one of the logs people read most, listed first.</param>
public sealed record LogInfo(string Name, bool IsCommon);

/// <summary>What to read: which logs, which levels, when, which events.</summary>
/// <param name="Logs">The logs to read.</param>
/// <param name="Levels">The levels to keep.</param>
/// <param name="FromUtc">The earliest time, or null for the beginning of the log.</param>
/// <param name="ToUtc">The latest time, or null for now.</param>
/// <param name="EventIds">The event ids to keep, or none for all.</param>
/// <param name="Sources">The providers to keep, or none for all.</param>
/// <param name="Max">The most events to read across all logs, newest first.</param>
public sealed record LogQuery(
    IReadOnlyList<string> Logs,
    IReadOnlyCollection<LogLevel> Levels,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    IReadOnlyList<int> EventIds,
    IReadOnlyList<string> Sources,
    int Max)
{
    /// <summary>The filter Windows applies while reading, in the XPath subset event logs accept.</summary>
    /// <remarks>
    /// Filtering in the query rather than after reading is what makes a
    /// month of a busy System log readable in seconds: Windows skips what
    /// does not match before any message is formatted. Level 0 is what
    /// some providers write for information, so it rides along with it.
    /// </remarks>
    public string XPath()
    {
        var parts = new List<string>();
        var levels = Levels.Distinct().Order().ToList();

        if (levels.Count is > 0 and < 5)
        {
            var terms = levels.Select(l => $"Level={(int)l}").ToList();

            if (levels.Contains(LogLevel.Information))
            {
                terms.Add("Level=0");
            }

            parts.Add("(" + string.Join(" or ", terms) + ")");
        }

        if (FromUtc is { } from)
        {
            parts.Add($"TimeCreated[@SystemTime>='{Stamp(from)}']");
        }

        if (ToUtc is { } to)
        {
            parts.Add($"TimeCreated[@SystemTime<='{Stamp(to)}']");
        }

        if (EventIds.Count > 0)
        {
            parts.Add("(" + string.Join(" or ", EventIds.Distinct().Select(id => $"EventID={id}")) + ")");
        }

        if (Sources.Count > 0)
        {
            parts.Add("Provider[" + string.Join(" or ", Sources.Distinct().Select(s => $"@Name='{s.Replace("'", string.Empty, StringComparison.Ordinal)}'")) + "]");
        }

        return parts.Count == 0 ? "*" : $"*[System[{string.Join(" and ", parts)}]]";
    }

    /// <summary>Event ids typed as "41, 6008 7000-7002"; anything else is ignored.</summary>
    public static IReadOnlyList<int> ParseIds(string text)
    {
        var ids = new List<int>();

        foreach (var part in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var dash = part.IndexOf('-');

            if (dash > 0
                && int.TryParse(part[..dash], NumberStyles.None, CultureInfo.InvariantCulture, out var low)
                && int.TryParse(part[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var high)
                && high >= low && high - low < 1000)
            {
                ids.AddRange(Enumerable.Range(low, high - low + 1));
            }
            else if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
}

/// <summary>What a read found, and what it could not read.</summary>
/// <param name="Entries">The events, newest first.</param>
/// <param name="Problems">Logs that could not be read, and why.</param>
/// <param name="Truncated">Whether there were more events than the query's maximum.</param>
public sealed record LogReadResult(IReadOnlyList<LogEntry> Entries, IReadOnlyList<string> Problems, bool Truncated);

/// <summary>Reads Windows event logs.</summary>
public interface ILogReader
{
    /// <summary>Every log on this PC, the common ones first. Never throws.</summary>
    IReadOnlyList<LogInfo> Logs();

    /// <summary>Reads the events a query asks for, newest first. Never throws: unreadable logs are in the problems.</summary>
    /// <param name="query">What to read.</param>
    /// <param name="progress">Told how many events have been read so far.</param>
    /// <param name="cancel">Stops the read; what was read so far is returned.</param>
    Task<LogReadResult> ReadAsync(LogQuery query, IProgress<int>? progress, CancellationToken cancel);
}

/// <summary>Ready-made filters for what people usually look for in the logs.</summary>
/// <param name="Name">What it finds.</param>
/// <param name="Why">What it means when it turns something up.</param>
/// <param name="Logs">The logs it reads.</param>
/// <param name="EventIds">The events it keeps, or none for any.</param>
/// <param name="Sources">The providers it keeps, or none for any.</param>
/// <param name="Levels">The levels it keeps.</param>
public sealed record LogPreset(string Name, string Why, IReadOnlyList<string> Logs, IReadOnlyList<int> EventIds, IReadOnlyList<string> Sources, IReadOnlyList<LogLevel> Levels)
{
    private static readonly LogLevel[] All = [LogLevel.Critical, LogLevel.Error, LogLevel.Warning, LogLevel.Information, LogLevel.Verbose];
    private static readonly LogLevel[] Problems = [LogLevel.Critical, LogLevel.Error, LogLevel.Warning];

    /// <summary>The presets offered.</summary>
    public static IReadOnlyList<LogPreset> Highlights { get; } =
    [
        new("Unexpected shutdowns", "The PC turned off or restarted without shutting down: a crash, a power cut or a held power button.",
            ["System"], [41, 6008], ["Microsoft-Windows-Kernel-Power", "EventLog"], All),
        new("Blue screens", "Windows stopped with a bug check. The message names the code, which is the thing to search for.",
            ["System"], [1001], ["Microsoft-Windows-WER-SystemErrorReporting", "BugCheck"], All),
        new("App crashes and hangs", "Programs that crashed or stopped responding, with the module that failed.",
            ["Application"], [1000, 1002, 1001], ["Application Error", "Application Hang", "Windows Error Reporting"], All),
        new("Service failures", "Services that failed to start, stopped unexpectedly or were restarted by Windows.",
            ["System"], [7000, 7001, 7009, 7011, 7022, 7023, 7024, 7031, 7034], ["Service Control Manager"], All),
        new("Disk and file system", "Bad blocks, controller resets and file system corruption: worth a backup before anything else.",
            ["System"], [], ["disk", "Ntfs", "Microsoft-Windows-Ntfs", "stornvme", "storahci", "volmgr"], Problems),
        new("Windows Update problems", "Updates that failed to download or install.",
            ["System"], [20, 25, 31], ["Microsoft-Windows-WindowsUpdateClient"], All),
        new("Restarts and shutdowns", "Who or what restarted or shut down the PC, and when it started again.",
            ["System"], [1074, 6005, 6006, 12, 13], ["User32", "EventLog", "Microsoft-Windows-Kernel-General"], All),
        new("Failed sign-ins", "Wrong passwords and blocked accounts. The Security log needs WinLevers started as administrator.",
            ["Security"], [4625, 4740], [], All),
        new("Errors this week", "Every critical event and error in System and Application.",
            ["System", "Application"], [], [], [LogLevel.Critical, LogLevel.Error]),
    ];
}
