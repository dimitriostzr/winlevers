namespace WinLevers.Core.Updates;

/// <summary>One finished update, as the log keeps it.</summary>
/// <param name="FinishedUtc">When it ended.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Id">winget's package id, Windows Update's update id, or "*" for the Store request.</param>
/// <param name="Kind">Where it came from.</param>
/// <param name="Source">The catalogue: winget, msstore or Windows Update.</param>
/// <param name="FromVersion">The version before, or null when there is none (a Windows update, the Store request).</param>
/// <param name="ToVersion">The version it was updated to, or the KB number.</param>
/// <param name="Status">What happened.</param>
/// <param name="Message">What winget, Windows Update or the Store said, in words.</param>
public sealed record UpdateLogEntry(
    DateTimeOffset FinishedUtc,
    string Name,
    string Id,
    UpdateKind Kind,
    string Source,
    string? FromVersion,
    string ToVersion,
    UpdateStatus Status,
    string Message)
{
    /// <summary>How long it took, from its first progress report to its result; null when it never started.</summary>
    public TimeSpan? Took { get; init; }
}

/// <summary>Every update WinLevers has run, oldest first.</summary>
/// <remarks>
/// Written by the app as each update's result arrives, not at the end of a
/// run, so a run cut short still leaves a record of what it did.
/// </remarks>
public interface IUpdateLog
{
    /// <summary>Appends one entry. A failure is swallowed: losing it loses only the record.</summary>
    void Append(UpdateLogEntry entry);

    /// <summary>Every entry, oldest first. Never throws.</summary>
    IReadOnlyList<UpdateLogEntry> Read();
}

/// <summary>An in-memory <see cref="IUpdateLog"/> for tests.</summary>
public sealed class InMemoryUpdateLog : IUpdateLog
{
    private readonly List<UpdateLogEntry> _entries = [];

    /// <inheritdoc/>
    public void Append(UpdateLogEntry entry) => _entries.Add(entry);

    /// <inheritdoc/>
    public IReadOnlyList<UpdateLogEntry> Read() => [.. _entries];
}
