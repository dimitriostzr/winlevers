namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>How much a finding matters.</summary>
public enum Severity
{
    /// <summary>Worth knowing; nothing is wrong.</summary>
    Info,

    /// <summary>Works today, but is likely to cause trouble.</summary>
    Warning,

    /// <summary>Something is broken now.</summary>
    Error,
}

/// <summary>A problem the PATH health check found, explained in plain English.</summary>
/// <param name="RuleId">Stable identifier of the rule that produced it, see <see cref="RuleIds"/>.</param>
/// <param name="Severity">How much it matters.</param>
/// <param name="Title">One line saying what is wrong.</param>
/// <param name="Explanation">Why it matters and what the fix would do.</param>
/// <param name="Entries">The PATH entries involved, in effective order.</param>
/// <param name="Fix">A suggested fix, or null when only the user can decide what to do.</param>
public sealed record Finding(
    string RuleId,
    Severity Severity,
    string Title,
    string Explanation,
    IReadOnlyList<PathEntry> Entries,
    ProposedFix? Fix = null);

/// <summary>A fix the user can review and apply. Expressed as edits so several fixes can be combined.</summary>
/// <param name="Description">What applying it does, in a few words.</param>
/// <param name="Edits">The edits, by position in the analysed PATH.</param>
public sealed record ProposedFix(string Description, IReadOnlyList<PathEdit> Edits)
{
    /// <summary>Whether it changes the machine PATH, which needs administrator approval.</summary>
    public bool RequiresElevation => Edits.Any(e => e.Touches(EnvScope.Machine));
}

/// <summary>The identifiers of the built-in rules.</summary>
public static class RuleIds
{
    /// <summary>%VAR% references in a PATH stored as REG_SZ, which Windows never expands.</summary>
    public const string PathKind = "path-kind";

    /// <summary>A %VAR% that names no variable.</summary>
    public const string Unresolved = "unresolved";

    /// <summary>An empty, quoted or relative entry.</summary>
    public const string Malformed = "malformed";

    /// <summary>A folder that does not exist.</summary>
    public const string Dead = "dead";

    /// <summary>The same folder more than once.</summary>
    public const string Duplicate = "duplicate";

    /// <summary>A program found in an earlier folder hides one of the same name in a later one.</summary>
    public const string Shadowing = "shadowing";

    /// <summary>A user entry hidden by a machine entry, because the machine PATH is searched first.</summary>
    public const string ScopeOrder = "scope-order";

    /// <summary>PATH close to or past the length at which Windows cuts it off.</summary>
    public const string Length = "length";
}
