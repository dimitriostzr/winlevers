namespace WinLevers.Core.EnvVars.Analysis.Rules;

/// <summary>Entries that reference a %VAR% that is not defined where the entry is expanded.</summary>
public sealed class UnresolvedReferenceRule : IPathRule
{
    /// <inheritdoc/>
    public IEnumerable<Finding> Evaluate(PathContext context)
    {
        foreach (var entry in context.Entries.Where(e => e.HasUnresolvedVariables))
        {
            var names = entry.UnresolvedVariables.Distinct(EnvNames.Comparer).ToList();
            var references = Text.List(names.Select(n => $"%{n}%").ToList());
            var one = names.Count == 1;
            var isAre = one ? "is" : "are";
            var it = one ? "it" : "them";

            // Windows builds the machine PATH before it loads user variables.
            var definedForUser = entry.Scope == EnvScope.Machine
                && names.All(n => context.State.Find(EnvScope.User, n) is not null);

            if (definedForUser)
            {
                var firstUserEntry = context.ForScope(EnvScope.User).FirstOrDefault();
                yield return new Finding(
                    RuleIds.Unresolved,
                    Severity.Error,
                    $"The machine PATH can't use your variable {references}",
                    $"{references} {isAre} defined in your user variables, but Windows builds the machine PATH before it " +
                    "loads them, so this entry points nowhere. Moving it to your user PATH makes it work.",
                    [entry],
                    new ProposedFix(
                        "Move this entry to the top of your user PATH",
                        [new MoveEntry(entry.Scope, entry.ScopeIndex, EnvScope.User, firstUserEntry?.ScopeIndex)]));
            }
            else
            {
                yield return new Finding(
                    RuleIds.Unresolved,
                    Severity.Error,
                    $"Unknown variable in PATH: {entry.Raw}",
                    $"{references} {isAre} not defined, so Windows can't fill {it} in and this entry points nowhere. " +
                    $"Define {it}, or remove the entry if the program that needed {it} is gone.",
                    [entry]);
            }
        }
    }
}
