using WinLevers.Core.Levers;

namespace WinLevers.Core.Apply;

/// <summary>Every write one bulk edit intends, across all its apps and levers.</summary>
/// <param name="Ops">The writes to perform, in the order they will run.</param>
/// <param name="Rejections">Everything deliberately not planned.</param>
/// <param name="Preview">The counts that gate Apply.</param>
public sealed record BatchPlan(
    IReadOnlyList<WriteOp> Ops,
    IReadOnlyList<PlanRejection> Rejections,
    BatchPreview Preview)
{
    /// <summary>A batch that does nothing.</summary>
    public static BatchPlan Empty { get; } = new([], [], BatchPreview.Empty);

    /// <summary>Whether the machine-scope ops run first, and the user-scope ops only if they all land.</summary>
    /// <remarks>
    /// For a batch whose two halves depend on each other, such as a PATH entry
    /// moved between the user and machine PATH. Without it, a declined UAC
    /// prompt would leave the user half removed and the machine half never
    /// added.
    /// </remarks>
    public bool MachineFirst { get; init; }
}
