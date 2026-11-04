using WinLevers.Core.Registry;

namespace WinLevers.Core.Apply;

/// <summary>What happened to one op, without the op itself.</summary>
/// <param name="Status">Whether it took effect.</param>
/// <param name="ReplacedValue">What was actually there immediately before, null if absent.</param>
/// <param name="FailureReason">Why it failed, null when it did not.</param>
/// <remarks>
/// The shape the administrator helper sends back: it already has the ops, in
/// order, so it only needs to say what became of each one.
/// </remarks>
public sealed record OpOutcome(
    ChangeStatus Status,
    RegistryValue? ReplacedValue,
    string? FailureReason);
