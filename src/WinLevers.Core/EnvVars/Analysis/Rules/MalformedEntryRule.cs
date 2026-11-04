namespace WinLevers.Core.EnvVars.Analysis.Rules;

/// <summary>Empty, quoted, padded or relative entries.</summary>
public sealed class MalformedEntryRule : IPathRule
{
    private static readonly EnvScope[] s_scopes = [EnvScope.Machine, EnvScope.User];

    /// <inheritdoc/>
    public IEnumerable<Finding> Evaluate(PathContext context)
    {
        foreach (var scope in s_scopes)
        {
            var empties = context.ForScope(scope).Where(e => e.IsEmpty).ToList();
            if (empties.Count > 0)
            {
                var one = empties.Count == 1;
                yield return new Finding(
                    RuleIds.Malformed,
                    Severity.Info,
                    one ? $"Empty entry in the {Text.ScopeName(scope)} PATH" : $"Empty entries in the {Text.ScopeName(scope)} PATH",
                    one
                        ? "There are two semicolons in a row. The empty spot between them does nothing and can be removed."
                        : $"There are {empties.Count} empty spots (two semicolons in a row). They do nothing and can be removed.",
                    empties,
                    new ProposedFix(
                        one ? "Remove the empty entry" : "Remove the empty entries",
                        empties.Select(e => (PathEdit)new RemoveEntry(e.Scope, e.ScopeIndex)).ToList()));
            }
        }

        foreach (var entry in context.Entries.Where(e => !e.IsEmpty))
        {
            if (entry.IsQuoted)
            {
                yield return new Finding(
                    RuleIds.Malformed,
                    Severity.Warning,
                    $"Quotes around {entry.Raw}",
                    "PATH entries never need quotes, even when the folder name has spaces. Some programs read the " +
                    "quotes as part of the name and then can't find the folder.",
                    [entry],
                    new ProposedFix("Remove the quotes", [new ReplaceEntry(entry.Scope, entry.ScopeIndex, entry.Raw.Replace("\"", "").Trim())]));
            }
            else if (entry.Raw != entry.Raw.Trim())
            {
                yield return new Finding(
                    RuleIds.Malformed,
                    Severity.Info,
                    $"Extra spaces around \"{entry.Raw}\"",
                    "This entry starts or ends with a space. Windows usually copes, but some programs don't.",
                    [entry],
                    new ProposedFix("Remove the spaces", [new ReplaceEntry(entry.Scope, entry.ScopeIndex, entry.Raw.Trim())]));
            }
            else if (!entry.HasUnresolvedVariables && !entry.HasLiteralReferences && !entry.IsFullyQualified)
            {
                yield return new Finding(
                    RuleIds.Malformed,
                    Severity.Warning,
                    $"Not a full path: {entry.Raw}",
                    "Entries should start with a drive or a network share, like C:\\Tools. This one points somewhere " +
                    "different depending on the current folder, which can make Windows run the wrong program.",
                    [entry],
                    new ProposedFix("Remove this entry", [new RemoveEntry(entry.Scope, entry.ScopeIndex)]));
            }
        }
    }
}
