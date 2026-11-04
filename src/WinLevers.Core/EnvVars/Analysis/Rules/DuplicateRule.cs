namespace WinLevers.Core.EnvVars.Analysis.Rules;

/// <summary>
/// The same folder more than once, compared after %VAR% expansion, case-insensitively, ignoring trailing slashes.
/// Folders that do not exist are left to <see cref="DeadEntryRule"/>.
/// </summary>
public sealed class DuplicateRule : IPathRule
{
    /// <inheritdoc/>
    public IEnumerable<Finding> Evaluate(PathContext context)
    {
        var groups = context.Entries
            .Where(e => !e.IsEmpty)
            .GroupBy(e => e.Normalized, PathNormalizer.Comparer)
            .Where(g => g.Count() > 1);

        foreach (var group in groups)
        {
            var entries = group.OrderBy(e => e.Index).ToList();
            var winner = entries[0];
            if (context.IsDead(winner))
            {
                continue;
            }

            var redundant = entries.Skip(1).ToList();
            var spellings = entries.Select(e => e.Raw.Trim()).Distinct(StringComparer.Ordinal).ToList();
            var spelledDifferently = spellings.Count > 1
                ? $" They are written differently ({Text.List(spellings)}) but point to the same folder."
                : "";

            yield return new Finding(
                RuleIds.Duplicate,
                Severity.Warning,
                entries.Count == 2 ? $"Listed twice: {winner.Expanded}" : $"Listed {entries.Count} times: {winner.Expanded}",
                $"Windows only uses the first one ({winner.Location}). The other " +
                $"{(redundant.Count == 1 ? "copy does" : "copies do")} nothing except make PATH longer.{spelledDifferently}",
                entries,
                new ProposedFix(
                    redundant.Count == 1 ? "Remove the extra copy" : $"Remove the {redundant.Count} extra copies",
                    redundant.Select(e => (PathEdit)new RemoveEntry(e.Scope, e.ScopeIndex)).ToList()));
        }
    }
}
