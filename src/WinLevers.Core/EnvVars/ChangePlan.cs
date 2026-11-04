namespace WinLevers.Core.EnvVars;

/// <summary>What a change does to its variable.</summary>
public enum ChangeKind
{
    /// <summary>The variable is created.</summary>
    Added,

    /// <summary>Its value, type or name changes.</summary>
    Modified,

    /// <summary>The variable is deleted.</summary>
    Removed,
}

/// <summary>One variable before and after a change. Null means the variable does not exist.</summary>
/// <param name="Scope">Where the variable lives; only User and Machine can change.</param>
/// <param name="Name">The variable's name, after the change if it has one.</param>
/// <param name="Before">The variable as it was read when the change was prepared.</param>
/// <param name="After">What it becomes.</param>
public sealed record VariableChange(EnvScope Scope, string Name, EnvVariable? Before, EnvVariable? After)
{
    /// <summary>Whether this creates, changes or deletes the variable.</summary>
    public ChangeKind Kind => Before is null ? ChangeKind.Added : After is null ? ChangeKind.Removed : ChangeKind.Modified;
}

/// <summary>A set of variable changes, shown to the user as a diff before anything is written.</summary>
/// <param name="Changes">The changes, at most one per variable.</param>
public sealed record ChangePlan(IReadOnlyList<VariableChange> Changes)
{
    /// <summary>A plan that changes nothing.</summary>
    public static ChangePlan Empty { get; } = new([]);

    /// <summary>Whether the plan changes nothing.</summary>
    public bool IsEmpty => Changes.Count == 0;

    /// <summary>Whether it changes a machine variable, which needs administrator approval.</summary>
    public bool RequiresElevation => Changes.Any(c => c.Scope == EnvScope.Machine);
}
