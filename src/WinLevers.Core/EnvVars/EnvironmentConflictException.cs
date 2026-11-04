namespace WinLevers.Core.EnvVars;

/// <summary>A variable was changed by something else after a change to it was prepared.</summary>
/// <remarks>
/// Thrown before anything is written. An installer that adds itself to PATH
/// while the user has the editor open must not have that entry silently
/// replaced by the user's older copy of the value.
/// </remarks>
public sealed class EnvironmentConflictException(EnvScope scope, string name)
    : Exception($"The {scope.ToString().ToLowerInvariant()} variable {name} was changed by something else after this change was prepared. " +
                "Nothing was written. Refresh and try again.")
{
    /// <summary>Where the variable lives.</summary>
    public EnvScope Scope { get; } = scope;

    /// <summary>The variable that changed.</summary>
    public string Name { get; } = name;
}
