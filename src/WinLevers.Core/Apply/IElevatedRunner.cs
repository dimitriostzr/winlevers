using WinLevers.Core.Levers;

namespace WinLevers.Core.Apply;

/// <summary>Makes machine-scope changes with administrator rights, from a process that has none.</summary>
/// <remarks>
/// The app itself never runs elevated. It hands the machine-scope ops of a
/// batch to a short-lived administrator copy of itself, behind one UAC prompt,
/// and gets back what became of each. Snapshot and journal stay in the app's
/// own process, under the signed-in user's profile: an administrator prompt
/// answered with another account's credentials would otherwise put the
/// journal, and any HKCU write, in that account's profile instead.
///
/// An implementation never throws. A declined prompt, a helper that would not
/// start or one that stopped part way are all reported as failed outcomes, so
/// the batch closes with every op accounted for.
/// </remarks>
public interface IElevatedRunner
{
    /// <summary>Makes the changes in order and returns one outcome per op, in the same order.</summary>
    IReadOnlyList<OpOutcome> Run(IReadOnlyList<WriteOp> ops);
}
