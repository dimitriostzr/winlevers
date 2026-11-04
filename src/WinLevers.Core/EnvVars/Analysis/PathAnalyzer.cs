using WinLevers.Core.EnvVars.Analysis.Rules;

namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>One check the PATH health check runs.</summary>
public interface IPathRule
{
    /// <summary>What this rule finds. Reads only; it never changes anything.</summary>
    IEnumerable<Finding> Evaluate(PathContext context);
}

/// <summary>Runs every rule over one captured environment.</summary>
public interface IPathAnalyzer
{
    /// <summary>Checks the PATH of a captured environment.</summary>
    PathAnalysis Analyze(EnvironmentState state);
}

/// <summary>What one run of the health check found.</summary>
/// <param name="State">The stored variables that were checked.</param>
/// <param name="Environment">The environment a newly started program would get from them.</param>
/// <param name="Entries">Every machine and user PATH entry, in the order Windows searches them.</param>
/// <param name="Findings">The problems found, most severe first.</param>
public sealed record PathAnalysis(
    EnvironmentState State,
    ExpandedEnvironment Environment,
    IReadOnlyList<PathEntry> Entries,
    IReadOnlyList<Finding> Findings)
{
    /// <summary>The length of the PATH a new program gets, machine and user parts together.</summary>
    public int EffectiveLength => Environment.EffectivePath.Length;
}

/// <summary>Runs the PATH doctor rules. Read-only: it never changes anything.</summary>
public sealed class PathAnalyzer : IPathAnalyzer
{
    private readonly IFileSystem _fileSystem;
    private readonly IReadOnlyList<IPathRule> _rules;

    /// <summary>Creates an analyzer over a file system, with the built-in rules unless told otherwise.</summary>
    public PathAnalyzer(IFileSystem fileSystem, IReadOnlyList<IPathRule>? rules = null)
    {
        _fileSystem = fileSystem;
        _rules = rules ?? CreateDefaultRules();
    }

    /// <summary>The built-in rules. The length rule comes last because it uses the other rules' fixes.</summary>
    public static IReadOnlyList<IPathRule> CreateDefaultRules(LengthLimits? limits = null) =>
    [
        new PathKindRule(),
        new UnresolvedReferenceRule(),
        new MalformedEntryRule(),
        new DeadEntryRule(),
        new DuplicateRule(),
        new ShadowingRule(),
        new LengthRule(limits ?? LengthLimits.Default),
    ];

    /// <inheritdoc/>
    public PathAnalysis Analyze(EnvironmentState state)
    {
        var expanded = ExpandedEnvironment.Build(state);
        var entries = PathContext.BuildEntries(state, expanded);
        var context = new PathContext(state, expanded, entries, _fileSystem);
        foreach (var rule in _rules)
        {
            context.Add(rule.Evaluate(context));
        }

        var findings = context.FindingsSoFar
            .OrderByDescending(f => f.Severity)
            .ThenBy(f => f.Entries.Count > 0 ? f.Entries.Min(e => e.Index) : int.MaxValue)
            .ToList();
        return new PathAnalysis(state, expanded, entries, findings);
    }
}
