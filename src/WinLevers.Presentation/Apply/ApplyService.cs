using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Journal;

namespace WinLevers.Presentation.Apply;

/// <summary>The one route from a plan to the machine, and back out again.</summary>
/// <remarks>
/// Wraps the executor, the journal and the revert planner so the shell holds no
/// apply logic of its own. Everything here is synchronous and slow enough to
/// need a background thread: a batch is hundreds of round trips, a machine-scope
/// batch waits on a UAC prompt, and running either on the UI thread would
/// freeze the window mid-write.
///
/// The journal is supplied rather than opened per call. The shell keeps one for
/// the life of the process, so History does not reopen the database on every
/// refresh.
/// </remarks>
public sealed class ApplyService
{
    private readonly ISettingStore _store;
    private readonly SqliteApplyJournal _journal;
    private readonly ISnapshotStore _snapshots;
    private readonly IElevatedRunner? _elevated;
    private readonly IEnvironmentBroadcast? _broadcast;

    /// <summary>Creates the service over the machine's settings.</summary>
    /// <param name="store">Every setting a batch may read and write.</param>
    /// <param name="journal">The journal, kept open by the caller.</param>
    /// <param name="snapshots">Where pre-batch snapshots go.</param>
    /// <param name="elevated">Runs machine-scope changes; null when this process is already elevated.</param>
    /// <param name="broadcast">Tells running programs when a batch changed an environment variable.</param>
    public ApplyService(
        ISettingStore store,
        SqliteApplyJournal journal,
        ISnapshotStore snapshots,
        IElevatedRunner? elevated,
        IEnvironmentBroadcast? broadcast = null)
    {
        _store = store;
        _journal = journal;
        _snapshots = snapshots;
        _elevated = elevated;
        _broadcast = broadcast;
    }

    /// <summary>Creates the service for registry changes only, all made in this process.</summary>
    public ApplyService(IRegistry registry, SqliteApplyJournal journal, ISnapshotStore snapshots)
        : this(new MachineSettings(registry), journal, snapshots, null)
    {
    }

    /// <summary>Snapshots, writes and journals a plan.</summary>
    public BatchResult Apply(BatchPlan plan) => Notify(Executor().Execute(plan));

    /// <summary>The recent batches, newest first.</summary>
    public IReadOnlyList<BatchSummary> Recent(int limit = 50) => _journal.RecentBatches(limit);

    /// <summary>Every app the journal has written to.</summary>
    public IReadOnlySet<AppKey> ModifiedApps() => _journal.AppKeysTouched();

    /// <summary>What a batch recorded, in the order it was applied.</summary>
    public IReadOnlyList<ChangeResult> ChangesOf(Guid batchId) => _journal.ChangesOf(batchId);

    /// <summary>The latest writes across every batch, newest first.</summary>
    public IReadOnlyList<WinLevers.Data.Journal.JournalEntry> JournalEntries(int limit = 5000) => _journal.Entries(limit);

    /// <summary>Works out what putting a batch back would do. Writes nothing.</summary>
    /// <remarks>
    /// Re-reads the machine, so a value changed outside WinLevers since the
    /// batch ran comes back as a skip rather than being silently overwritten.
    /// </remarks>
    public RevertPlan PlanRevert(Guid batchId) =>
        new RevertPlanner(_store).Plan(_journal.ChangesOf(batchId));

    /// <summary>Puts a batch back, journaling the revert as a batch of its own.</summary>
    public BatchResult Revert(Guid batchId, RevertPlan plan)
    {
        var result = Executor().Execute(plan.AsBatch(), BatchKind.Revert);

        // Linked only once the revert has actually run. Marking it beforehand
        // would leave an abandoned revert showing the original as undone.
        _journal.MarkReverted(batchId, result.BatchId);

        return Notify(result);
    }

    /// <summary>Raised after every batch, applied or reverted, from any page.</summary>
    public event EventHandler<BatchResult>? BatchFinished;

    private BatchExecutor Executor() => new(_store, _snapshots, _journal, _elevated);

    // Here rather than in the Environment pages, so undoing a variable from
    // History reaches Explorer exactly as saving it did.
    private BatchResult Notify(BatchResult result)
    {
        if (_broadcast is not null
            && result.Changes.Any(c => c.Status == ChangeStatus.Applied && EnvironmentKeys.IsVariable(c.Op.Address)))
        {
            _broadcast.Broadcast();
        }

        BatchFinished?.Invoke(this, result);
        return result;
    }
}
