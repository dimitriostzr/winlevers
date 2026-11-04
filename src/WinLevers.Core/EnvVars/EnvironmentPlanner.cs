using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;

namespace WinLevers.Core.EnvVars;

/// <summary>Turns variable changes into an ordinary batch, so they are snapshotted, journaled and undone like any lever.</summary>
/// <remarks>
/// A variable is one registry value, so a change to it is one write, or two
/// for a rename. Every op is marked <see cref="WriteOp.RequireUnchanged"/>:
/// unlike a permission, a variable such as PATH is something installers
/// change too, and a save must never put the user's older copy over theirs.
///
/// Machine changes run first and the user changes only if they all landed.
/// Moving a PATH entry from the user PATH to the machine PATH is a removal
/// from one and an addition to the other; declining the administrator prompt
/// must leave both as they were rather than drop the entry from both.
/// </remarks>
public static class EnvironmentPlanner
{
    /// <summary>The lever id every environment write is journaled under.</summary>
    public const string LeverId = "environment.variable";

    /// <summary>The journal's subject for a scope's variables.</summary>
    public static AppKey KeyFor(EnvScope scope) =>
        new(scope == EnvScope.Machine ? "environment:machine" : "environment:user");

    /// <summary>What History calls a scope's variables.</summary>
    public static string DisplayNameFor(EnvScope scope) =>
        scope == EnvScope.Machine ? "Machine variables" : "User variables";

    /// <summary>The batch that makes a set of variable changes.</summary>
    /// <exception cref="ArgumentException">The plan holds a change Windows would refuse.</exception>
    public static BatchPlan Plan(ChangePlan plan)
    {
        ChangeValidator.Validate(plan.Changes);

        var ops = plan.Changes
            .OrderBy(c => c.Scope == EnvScope.Machine ? 0 : 1)
            .SelectMany(OpsFor)
            .ToList();

        return new BatchPlan(ops, [], new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Select(op => op.AppKey).Distinct().Count(),
            NotApplicableAppCount: 0,
            AlreadyAtTargetCount: 0,
            UnrecognisedCount: 0,
            SystemComponentAppCount: 0))
        {
            MachineFirst = true,
        };
    }

    /// <summary>The registry value that stores a variable, or null for a variable that does not exist.</summary>
    public static RegistryValue? ValueOf(EnvVariable? variable) => variable switch
    {
        null => null,
        { IsExpandable: true } => RegistryValue.ExpandString(variable.RawValue),
        _ => RegistryValue.String(variable.RawValue),
    };

    private static IEnumerable<WriteOp> OpsFor(VariableChange change)
    {
        var (before, after) = (change.Before, change.After);

        if (before is not null && after is not null && !EnvNames.Comparer.Equals(before.Name, after.Name))
        {
            // The new name first. If the second write then fails, the user is
            // left with the variable twice rather than not at all.
            yield return Op(change.Scope, after.Name, null, after);
            yield return Op(change.Scope, before.Name, before, null);
            yield break;
        }

        // Registry value names ignore case, and Windows keeps a name as it was
        // first written, so a change of case alone is written to the name as
        // it already is.
        yield return Op(change.Scope, before?.Name ?? after!.Name, before, after);
    }

    private static WriteOp Op(EnvScope scope, string name, EnvVariable? from, EnvVariable? to) => new(
        LeverId,
        KeyFor(scope),
        DisplayNameFor(scope),
        scope == EnvScope.Machine ? LeverScope.Machine : LeverScope.User,
        name,
        EnvironmentKeys.Address(scope, name),
        ValueOf(from),
        ValueOf(to))
    {
        RequireUnchanged = true,
    };
}
