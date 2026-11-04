namespace WinLevers.Core.Startup;

/// <summary>One item as WinLevers last saw it.</summary>
/// <param name="Name">What it was called.</param>
/// <param name="Kind">Where it started from.</param>
/// <param name="FirstSeenUtc">When WinLevers first saw it.</param>
public sealed record SeenItem(string Name, StartupKind Kind, DateTimeOffset FirstSeenUtc);

/// <summary>What WinLevers has seen of the startup items over time.</summary>
/// <param name="LastCheckUtc">When the items were last read, null before the first time.</param>
/// <param name="Items">Every item present at the last check, by id.</param>
/// <remarks>
/// Windows records when a task was registered and when a file was created,
/// but nothing for a Run entry or a shell extension. WinLevers' own record
/// fills the gap from the first time it looked: from then on, anything that
/// appears between two checks is shown as new, with the date it was first
/// seen, and anything that disappears is listed as gone.
/// </remarks>
public sealed record StartupHistory(DateTimeOffset? LastCheckUtc, IReadOnlyDictionary<string, SeenItem> Items)
{
    /// <summary>A history with nothing in it, before the first check.</summary>
    public static StartupHistory Empty { get; } = new(null, new Dictionary<string, SeenItem>());

    /// <summary>What a new check found against this history, and the history to keep.</summary>
    /// <param name="items">Everything present now.</param>
    /// <param name="now">When this check happened.</param>
    public StartupCheck Check(IReadOnlyList<StartupItem> items, DateTimeOffset now)
    {
        var next = new Dictionary<string, SeenItem>(StringComparer.Ordinal);
        var added = new List<StartupItem>();

        foreach (var item in items)
        {
            if (Items.TryGetValue(item.Id, out var seen))
            {
                next[item.Id] = seen with { Name = item.Name };
            }
            else
            {
                next[item.Id] = new SeenItem(item.Name, item.Kind, now);

                // The very first check finds everything; none of it is news.
                if (LastCheckUtc is not null)
                {
                    added.Add(item);
                }
            }
        }

        var removed = Items
            .Where(pair => !next.ContainsKey(pair.Key))
            .Select(pair => pair.Value)
            .OrderBy(seen => seen.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new StartupCheck(LastCheckUtc, added, removed, new StartupHistory(now, next));
    }

    /// <summary>When WinLevers first saw an item, or null if it never has.</summary>
    public DateTimeOffset? FirstSeen(string id) => Items.TryGetValue(id, out var seen) ? seen.FirstSeenUtc : null;
}

/// <summary>What changed between two checks.</summary>
/// <param name="PreviousCheckUtc">When the items were read before this, null on the first check.</param>
/// <param name="Added">Items that appeared since.</param>
/// <param name="Removed">Items that were there and are gone.</param>
/// <param name="History">The history including this check, to save.</param>
public sealed record StartupCheck(
    DateTimeOffset? PreviousCheckUtc,
    IReadOnlyList<StartupItem> Added,
    IReadOnlyList<SeenItem> Removed,
    StartupHistory History);

/// <summary>Where the startup history is kept between runs.</summary>
public interface IStartupHistoryStore
{
    /// <summary>The saved history, or an empty one if there is none or it cannot be read.</summary>
    StartupHistory Load();

    /// <summary>Saves the history. A failure is swallowed: losing it loses only the "new" marks.</summary>
    void Save(StartupHistory history);
}
