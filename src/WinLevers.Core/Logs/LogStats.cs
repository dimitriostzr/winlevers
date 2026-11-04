namespace WinLevers.Core.Logs;

/// <summary>One bar of the events-over-time chart.</summary>
/// <param name="StartUtc">The start of its slice of time.</param>
/// <param name="EndUtc">The end of it.</param>
/// <param name="Count">Events in it.</param>
/// <param name="Problems">Of those, critical events, errors and warnings.</param>
public sealed record TimeBucket(DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Count, int Problems);

/// <summary>A name and how often it came up.</summary>
/// <param name="Name">The source or event.</param>
/// <param name="Count">How many events.</param>
/// <param name="Share">Its share of all events, 0 to 1.</param>
public sealed record Tally(string Name, int Count, double Share);

/// <summary>Statistics over a set of events.</summary>
public static class LogStats
{
    /// <summary>How many events at each level.</summary>
    public static IReadOnlyDictionary<LogLevel, int> ByLevel(IEnumerable<LogEntry> entries) =>
        entries.GroupBy(e => e.Level).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>The sources that wrote the most, most first.</summary>
    public static IReadOnlyList<Tally> TopSources(IReadOnlyCollection<LogEntry> entries, int take) =>
        Top(entries, e => e.Source, take);

    /// <summary>The events that came up most, as "Source 1234", most first.</summary>
    public static IReadOnlyList<Tally> TopEvents(IReadOnlyCollection<LogEntry> entries, int take) =>
        Top(entries, e => $"{e.Source} {e.EventId}", take);

    /// <summary>The events counted into equal slices of time from the first to the last.</summary>
    /// <param name="entries">The events.</param>
    /// <param name="fromUtc">The start of the range, or null for the earliest event.</param>
    /// <param name="toUtc">The end, or null for the latest event.</param>
    /// <param name="buckets">How many slices.</param>
    public static IReadOnlyList<TimeBucket> Histogram(IReadOnlyCollection<LogEntry> entries, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int buckets)
    {
        if (entries.Count == 0 || buckets < 1)
        {
            return [];
        }

        var from = fromUtc ?? entries.Min(e => e.TimeUtc);
        var to = toUtc ?? entries.Max(e => e.TimeUtc);

        if (to <= from)
        {
            to = from.AddMinutes(1);
        }

        var width = (to - from) / buckets;
        var counts = new int[buckets];
        var problems = new int[buckets];

        foreach (var entry in entries)
        {
            if (entry.TimeUtc < from || entry.TimeUtc > to)
            {
                continue;
            }

            var index = Math.Min(buckets - 1, (int)((entry.TimeUtc - from) / width));
            counts[index]++;

            if (entry.Level is LogLevel.Critical or LogLevel.Error or LogLevel.Warning)
            {
                problems[index]++;
            }
        }

        return [.. Enumerable.Range(0, buckets).Select(i => new TimeBucket(from + (width * i), from + (width * (i + 1)), counts[i], problems[i]))];
    }

    private static List<Tally> Top(IReadOnlyCollection<LogEntry> entries, Func<LogEntry, string> key, int take)
    {
        var total = Math.Max(1, entries.Count);

        return
        [
            .. entries.GroupBy(key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new Tally(g.Key, g.Count(), (double)g.Count() / total))
                .OrderByDescending(t => t.Count)
                .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Take(take),
        ];
    }
}
