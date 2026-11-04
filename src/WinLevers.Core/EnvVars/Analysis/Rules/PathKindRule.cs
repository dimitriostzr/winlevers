namespace WinLevers.Core.EnvVars.Analysis.Rules;

/// <summary>A PATH stored as REG_SZ: Windows uses its %VAR% references literally, so those entries are broken.</summary>
public sealed class PathKindRule : IPathRule
{
    private static readonly EnvScope[] s_scopes = [EnvScope.Machine, EnvScope.User];

    /// <inheritdoc/>
    public IEnumerable<Finding> Evaluate(PathContext context)
    {
        foreach (var scope in s_scopes)
        {
            var path = context.State.Find(scope, EnvNames.Path);
            if (path is null || path.IsExpandable)
            {
                continue;
            }

            var affected = context.ForScope(scope).Where(e => e.HasLiteralReferences).ToList();
            if (affected.Count == 0)
            {
                continue;
            }

            var name = Text.ScopeName(scope);
            var broken = affected.Count == 1 ? "1 entry points" : $"{affected.Count} entries point";
            yield return new Finding(
                RuleIds.PathKind,
                Severity.Error,
                $"The {name} PATH can't use %VARIABLES%",
                $"It's saved as plain text (REG_SZ) instead of REG_EXPAND_SZ, so Windows reads entries like " +
                $"%SystemRoot% literally. Because of that, {broken} nowhere. Scripts and tools like setx often cause this.",
                affected,
                new ProposedFix($"Save the {name} PATH as REG_EXPAND_SZ again", [new SetPathKind(scope, EnvValueKind.ExpandString)]));
        }
    }
}
