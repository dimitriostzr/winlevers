using WinLevers.Core.Apply;

namespace WinLevers.Data.Journal;

/// <summary>One write in the journal, with the batch it belongs to.</summary>
/// <param name="Id">Its row id: the order writes were made in.</param>
/// <param name="AppliedUtc">When it was made.</param>
/// <param name="BatchId">Its batch.</param>
/// <param name="BatchKind">Whether the batch applied, reverted or restored.</param>
/// <param name="BatchReverted">Whether a later batch has put the batch back.</param>
/// <param name="Change">What was written and how it went.</param>
public sealed record JournalEntry(long Id, DateTimeOffset AppliedUtc, Guid BatchId, BatchKind BatchKind, bool BatchReverted, ChangeResult Change);
