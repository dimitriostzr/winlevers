using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Apply;

/// <summary>Stages three, four and five of the apply pipeline.</summary>
/// <remarks>
/// Snapshot, then execute, then report. Ops run sequentially and in plan order,
/// and a failure never stops the ones after it: a bulk edit across four hundred
/// apps that abandoned everything because of one locked key would be worse than
/// useless, because the user would not know how far it got.
///
/// With an <see cref="IElevatedRunner"/>, machine-scope ops are handed to it
/// after the user-scope ops have run, all in one go so the user sees one UAC
/// prompt per batch. Plan order is kept within each scope, and that is the
/// order that matters: a user-scope and a machine-scope op never address the
/// same setting. Without a runner, the process is taken to be elevated already
/// and every op runs here.
///
/// A plan marked <see cref="BatchPlan.MachineFirst"/> turns that order round
/// and makes the user-scope half depend on the machine-scope half.
/// </remarks>
public sealed class BatchExecutor
{
    private readonly ISettingStore _store;
    private readonly ISnapshotStore _snapshots;
    private readonly IApplyJournal _journal;
    private readonly IElevatedRunner? _elevated;
    private readonly TimeProvider _clock;

    /// <summary>Creates an executor over the machine's settings and its supporting seams.</summary>
    /// <param name="store">Every setting the batch may read and write.</param>
    /// <param name="snapshots">Where the pre-batch snapshot goes.</param>
    /// <param name="journal">Where each change is recorded.</param>
    /// <param name="elevated">Runs machine-scope ops; null when this process is already elevated.</param>
    /// <param name="clock">The time source, for tests.</param>
    public BatchExecutor(
        ISettingStore store,
        ISnapshotStore snapshots,
        IApplyJournal journal,
        IElevatedRunner? elevated = null,
        TimeProvider? clock = null)
    {
        _store = store;
        _snapshots = snapshots;
        _journal = journal;
        _elevated = elevated;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Creates an executor for registry ops only, all run in this process.</summary>
    public BatchExecutor(
        IRegistry registry,
        ISnapshotStore snapshots,
        IApplyJournal journal,
        TimeProvider? clock = null)
        : this(new MachineSettings(registry), snapshots, journal, null, clock)
    {
    }

    /// <summary>Applies every op in a plan and reports what happened.</summary>
    public BatchResult Execute(BatchPlan plan, BatchKind kind = BatchKind.Apply)
    {
        var batchId = Guid.NewGuid();
        var started = _clock.GetUtcNow();

        if (plan.Ops.Count == 0)
        {
            // No writes, so nothing to protect and nothing to journal. Taking a
            // snapshot here would fill the snapshot folder with empty files.
            return new BatchResult(batchId, kind, started, started, null, []);
        }

        var snapshotPath = _snapshots.Save(new Snapshot(batchId, started, Capture(plan.Ops)));

        _journal.BeginBatch(batchId, kind, started, snapshotPath);

        var changes = new List<ChangeResult>(plan.Ops.Count);

        if (plan.MachineFirst)
        {
            Run(batchId, changes, [.. plan.Ops.Where(op => op.Scope == LeverScope.Machine)]);

            var user = plan.Ops.Where(op => op.Scope != LeverScope.Machine).ToList();

            if (changes.Any(c => c.Status == ChangeStatus.Failed))
            {
                // Journaled as failed, so the batch still accounts for every
                // op and a revert knows there is nothing of these to undo.
                foreach (var op in user)
                {
                    Record(batchId, changes, op, new OpOutcome(ChangeStatus.Failed, null,
                        "Not changed, because the machine-wide changes in the same batch did not all go through."));
                }
            }
            else
            {
                Run(batchId, changes, user);
            }
        }
        else
        {
            Run(batchId, changes, plan.Ops);
        }

        var result = new BatchResult(
            batchId, kind, started, _clock.GetUtcNow(), snapshotPath, changes);

        _journal.CompleteBatch(batchId, result.FinishedUtc, result.OkCount, result.FailCount);

        return result;
    }

    // The ops this process can make, then the ones the helper makes, each in plan order.
    private void Run(Guid batchId, List<ChangeResult> changes, IReadOnlyList<WriteOp> ops)
    {
        var here = ops.Where(op => !NeedsHelper(op)).ToList();
        var helper = ops.Where(NeedsHelper).ToList();

        foreach (var op in here)
        {
            Record(batchId, changes, op, OpRunner.Run(_store, op));
        }

        if (helper.Count > 0)
        {
            var outcomes = _elevated!.Run(helper);

            for (var i = 0; i < helper.Count; i++)
            {
                // A runner that answered for fewer ops than it was given has
                // broken its contract; the ops it said nothing about are not
                // known to have happened, and are recorded as not having.
                var outcome = i < outcomes.Count
                    ? outcomes[i]
                    : new OpOutcome(ChangeStatus.Failed, null, "The administrator helper did not report this change.");

                Record(batchId, changes, helper[i], outcome);
            }
        }
    }

    private bool NeedsHelper(WriteOp op) => _elevated is not null && op.Scope == LeverScope.Machine;

    private void Record(Guid batchId, List<ChangeResult> changes, WriteOp op, OpOutcome outcome)
    {
        var change = new ChangeResult(op, outcome.Status, outcome.ReplacedValue, outcome.FailureReason);
        changes.Add(change);

        // Recorded before moving on, so a crash leaves a journal describing
        // the writes that already landed.
        _journal.RecordChange(batchId, change);
    }

    private IReadOnlyList<SnapshotEntry> Capture(IReadOnlyList<WriteOp> ops)
    {
        var entries = new List<SnapshotEntry>(ops.Count);

        foreach (var op in ops)
        {
            // A setting that cannot be read cannot be captured, and a snapshot
            // that silently omitted it would look complete while being unable
            // to restore that value. Recorded as absent is wrong too, so the
            // entry is left out and the write itself will fail anyway.
            RegistryValue? value;

            try
            {
                value = _store.Read(op.Address);
            }
            catch (SettingAccessException)
            {
                continue;
            }

            entries.Add(new SnapshotEntry(op.Address, value));
        }

        return entries;
    }
}
