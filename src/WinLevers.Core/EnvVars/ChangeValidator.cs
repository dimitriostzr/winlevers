
namespace WinLevers.Core.EnvVars;

/// <summary>Rejects changes that Windows would not accept or that this app must never make.</summary>
public static class ChangeValidator
{
    /// <summary>The largest value an environment variable can hold.</summary>
    public const int MaxValueLength = 32767;

    /// <summary>The longest name an environment variable can have.</summary>
    public const int MaxNameLength = 255;

    /// <exception cref="ArgumentException">The plan contains an invalid change.</exception>
    public static void Validate(IReadOnlyList<VariableChange> changes, IReadOnlyCollection<EnvScope>? allowedScopes = null)
    {
        var seen = new HashSet<(EnvScope, string)>();
        foreach (var change in changes)
        {
            if (change.Scope is not (EnvScope.Machine or EnvScope.User))
            {
                throw new ArgumentException($"{change.Scope} variables cannot be changed.", nameof(changes));
            }

            if (allowedScopes is not null && !allowedScopes.Contains(change.Scope))
            {
                throw new ArgumentException($"{change.Scope} variables are not allowed here.", nameof(changes));
            }

            if (change.Before is null && change.After is null)
            {
                throw new ArgumentException("A change needs a before or an after value.", nameof(changes));
            }

            foreach (var v in new[] { change.Before, change.After })
            {
                if (v is not null && v.Scope != change.Scope)
                {
                    throw new ArgumentException($"{v.Name} is in the wrong scope.", nameof(changes));
                }
            }

            if (change.After is { } after)
            {
                if (!IsValidName(after.Name))
                {
                    throw new ArgumentException($"\"{after.Name}\" is not a valid variable name.", nameof(changes));
                }

                if (after.RawValue.Length > MaxValueLength)
                {
                    throw new ArgumentException($"{after.Name} is longer than {MaxValueLength} characters.", nameof(changes));
                }
            }

            foreach (var name in new[] { change.Before?.Name, change.After?.Name }.OfType<string>().Distinct(EnvNames.Comparer))
            {
                if (!seen.Add((change.Scope, name.ToUpperInvariant())))
                {
                    throw new ArgumentException($"{name} is changed more than once in the same plan.", nameof(changes));
                }
            }
        }
    }

    /// <summary>Non-empty, no '=', no control characters, no leading or trailing spaces.</summary>
    public static bool IsValidName(string name) =>
        name.Length is > 0 and <= MaxNameLength
        && !name.Contains('=')
        && name.Trim().Length == name.Length
        && !name.Any(char.IsControl);
}

/// <summary>Optimistic concurrency: a change may only be applied to the value it was prepared from.</summary>
public static class ChangeVerifier
{
    /// <exception cref="EnvironmentConflictException">The stored value no longer matches.</exception>
    public static void EnsureUnchanged(IReadOnlyList<EnvVariable> current, VariableChange change)
    {
        var name = change.Before?.Name ?? change.After!.Name;
        var now = Find(current, name);
        if (!Same(now, change.Before))
        {
            throw new EnvironmentConflictException(change.Scope, name);
        }

        // A rename must not overwrite a variable that already has the new name.
        if (change is { Before: not null, After: not null }
            && !EnvNames.Comparer.Equals(change.Before.Name, change.After.Name)
            && Find(current, change.After.Name) is not null)
        {
            throw new EnvironmentConflictException(change.Scope, change.After.Name);
        }
    }

    private static EnvVariable? Find(IReadOnlyList<EnvVariable> variables, string name) =>
        variables.FirstOrDefault(v => EnvNames.Comparer.Equals(v.Name, name));

    private static bool Same(EnvVariable? a, EnvVariable? b) =>
        a is null ? b is null : b is not null && a.RawValue == b.RawValue && a.Kind == b.Kind;
}
