namespace WinLevers.Core.EnvVars.Analysis.Rules;

/// <summary>Entries whose folder does not exist. All copies of the same folder are reported together.</summary>
public sealed class DeadEntryRule : IPathRule
{
    /// <inheritdoc/>
    public IEnumerable<Finding> Evaluate(PathContext context)
    {
        var groups = context.Entries
            .Where(context.IsDead)
            .GroupBy(e => e.Normalized, PathNormalizer.Comparer);

        foreach (var group in groups)
        {
            var entries = group.ToList();
            var first = entries[0];
            var fix = new ProposedFix(
                entries.Count == 1 ? "Remove this entry" : $"Remove all {entries.Count} copies",
                entries.Select(e => (PathEdit)new RemoveEntry(e.Scope, e.ScopeIndex)).ToList());
            var copies = entries.Count > 1 ? $" It is listed {entries.Count} times." : "";

            var root = WindowsPaths.Root(first.Directories[0]);
            if (!string.IsNullOrEmpty(root) && !context.DirectoryExists(root))
            {
                yield return new Finding(
                    RuleIds.Dead,
                    Severity.Info,
                    $"Drive not connected: {first.Expanded}",
                    $"This folder is on {root.TrimEnd('\\')}, which isn't connected right now. Keep the entry if it's a " +
                    $"USB or network drive you still use; otherwise it can go.{copies}",
                    entries,
                    fix);
                continue;
            }

            var app = AppInference.Guess(first.Expanded);
            var leftBy = app is null ? "" : $" It was probably left behind when {app} was uninstalled or moved.";
            yield return new Finding(
                RuleIds.Dead,
                Severity.Warning,
                $"Folder not found: {first.Expanded}",
                $"This folder doesn't exist, so Windows skips it.{leftBy} Removing it is safe.{copies}",
                entries,
                fix);
        }
    }
}
