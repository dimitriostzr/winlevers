using System.Diagnostics.Eventing.Reader;
using WinLevers.Core.Logs;

namespace WinLevers.Windows.Logs;

/// <summary>Windows event logs through the Event Log API, the one Event Viewer uses.</summary>
/// <remarks>
/// The query's filter is applied by Windows while it reads, and logs are read
/// newest first, so a read stops at the maximum without touching older
/// events. Formatting each message is the slow part, done only for events
/// that are kept. Most logs are readable without administrator rights;
/// Security is not, and says so instead of failing the whole read.
/// </remarks>
public sealed class WindowsEventLogs : ILogReader
{
    private static readonly string[] Common =
    [
        "System", "Application", "Security", "Setup",
        "Microsoft-Windows-PowerShell/Operational",
        "Microsoft-Windows-Windows Defender/Operational",
        "Microsoft-Windows-TaskScheduler/Operational",
        "Microsoft-Windows-WindowsUpdateClient/Operational",
        "Microsoft-Windows-Windows Firewall With Advanced Security/Firewall",
        "Microsoft-Windows-Sysmon/Operational",
    ];

    /// <inheritdoc/>
    public IReadOnlyList<LogInfo> Logs()
    {
        try
        {
            var names = EventLogSession.GlobalSession.GetLogNames().ToHashSet(StringComparer.OrdinalIgnoreCase);

            return
            [
                .. Common.Where(names.Contains).Select(n => new LogInfo(n, true)),
                .. names.Where(n => !Common.Contains(n, StringComparer.OrdinalIgnoreCase))
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .Select(n => new LogInfo(n, false)),
            ];
        }
        catch (Exception exception) when (exception is EventLogException or UnauthorizedAccessException)
        {
            return [.. Common.Take(4).Select(n => new LogInfo(n, true))];
        }
    }

    /// <inheritdoc/>
    public Task<LogReadResult> ReadAsync(LogQuery query, IProgress<int>? progress, CancellationToken cancel) =>
        Task.Run(() => Read(query, progress, cancel), CancellationToken.None);

    private static LogReadResult Read(LogQuery query, IProgress<int>? progress, CancellationToken cancel)
    {
        var entries = new List<LogEntry>();
        var problems = new List<string>();
        var truncated = false;
        var xpath = query.XPath();

        foreach (var log in query.Logs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var read = 0;

            try
            {
                using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true });

                while (!cancel.IsCancellationRequested)
                {
                    using var record = reader.ReadEvent();

                    if (record is null)
                    {
                        break;
                    }

                    if (read >= query.Max)
                    {
                        truncated = true;
                        break;
                    }

                    entries.Add(ToEntry(log, record));
                    read++;

                    if (read % 200 == 0)
                    {
                        progress?.Report(entries.Count);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                problems.Add($"{log} needs administrator rights to read. Start WinLevers as administrator to include it.");
            }
            catch (EventLogNotFoundException)
            {
                problems.Add($"There is no log called {log} on this PC.");
            }
            catch (EventLogException exception)
            {
                problems.Add($"{log} could not be read: {exception.Message.Trim()}");
            }
        }

        // Several logs were each read newest first; together they are merged
        // the same way and cut to the maximum.
        var merged = entries.OrderByDescending(e => e.TimeUtc).ToList();

        if (merged.Count > query.Max)
        {
            merged = merged.Take(query.Max).ToList();
            truncated = true;
        }

        progress?.Report(merged.Count);
        return new LogReadResult(merged, problems, truncated);
    }

    private static LogEntry ToEntry(string log, EventRecord record)
    {
        string message;

        try
        {
            message = record.FormatDescription() ?? Fallback(record);
        }
        catch (EventLogException)
        {
            message = Fallback(record);
        }

        var level = record.Level switch
        {
            1 => LogLevel.Critical,
            2 => LogLevel.Error,
            3 => LogLevel.Warning,
            5 => LogLevel.Verbose,
            _ => LogLevel.Information,
        };

        string task;

        try
        {
            task = record.TaskDisplayName ?? string.Empty;
        }
        catch (EventLogException)
        {
            task = string.Empty;
        }

        return new LogEntry(
            log,
            record.ProviderName ?? string.Empty,
            record.Id,
            level,
            record.TimeCreated is { } created ? new DateTimeOffset(created.ToUniversalTime(), TimeSpan.Zero) : DateTimeOffset.MinValue,
            message.Trim())
        {
            RecordId = record.RecordId,
            Task = task,
            User = record.UserId?.Value ?? string.Empty,
            ProcessId = record.ProcessId,
            Computer = record.MachineName ?? string.Empty,
        };
    }

    // When the provider's message file is missing, Event Viewer shows "the
    // description cannot be found" and the raw values; the values are the
    // useful part.
    private static string Fallback(EventRecord record)
    {
        try
        {
            var values = record.Properties.Select(p => p.Value?.ToString()).Where(v => !string.IsNullOrWhiteSpace(v));
            return "(No description from the provider.) " + string.Join(" · ", values);
        }
        catch (EventLogException)
        {
            return "(No description from the provider.)";
        }
    }
}
