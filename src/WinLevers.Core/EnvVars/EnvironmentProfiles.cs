namespace WinLevers.Core.EnvVars;

/// <summary>A named copy of the environment variables, to load again later or on another PC.</summary>
/// <param name="Name">What the user called it.</param>
/// <param name="SavedUtc">When it was saved.</param>
/// <param name="Variables">The user's variables, and the machine's when they were included.</param>
public sealed record EnvironmentProfile(string Name, DateTimeOffset SavedUtc, IReadOnlyList<EnvVariable> Variables)
{
    /// <summary>Whether it holds machine variables as well as the user's.</summary>
    public bool HasMachine => Variables.Any(v => v.Scope == EnvScope.Machine);
}

/// <summary>The environment as WinLevers last saw it, to tell what changed since.</summary>
/// <param name="SeenUtc">When.</param>
/// <param name="Variables">The user's and the machine's variables.</param>
public sealed record EnvironmentSeen(DateTimeOffset SeenUtc, IReadOnlyList<EnvVariable> Variables);

/// <summary>Keeps profiles and the last-seen copy.</summary>
public interface IEnvironmentProfileStore
{
    /// <summary>The saved profiles.</summary>
    IReadOnlyList<EnvironmentProfile> LoadProfiles();

    /// <summary>Replaces them. A failure is swallowed.</summary>
    void SaveProfiles(IReadOnlyList<EnvironmentProfile> profiles);

    /// <summary>The environment as last seen, or null the first time.</summary>
    EnvironmentSeen? LoadSeen();

    /// <summary>Records the environment as seen now.</summary>
    void SaveSeen(EnvironmentSeen seen);
}

/// <summary>One list variable's entries that came and went, such as folders added to PATH.</summary>
/// <param name="Added">Entries now there that were not.</param>
/// <param name="Removed">Entries gone that were there.</param>
public sealed record ListChange(IReadOnlyList<string> Added, IReadOnlyList<string> Removed);

/// <summary>Comparing environments, and turning profiles and changes into plans.</summary>
public static class EnvironmentDiff
{
    /// <summary>What changed from one set of variables to another, user and machine, by name.</summary>
    public static IReadOnlyList<VariableChange> Between(IReadOnlyList<EnvVariable> before, IReadOnlyList<EnvVariable> after)
    {
        var changes = new List<VariableChange>();

        foreach (var scope in new[] { EnvScope.User, EnvScope.Machine })
        {
            var old = before.Where(v => v.Scope == scope).GroupBy(v => v.Name, EnvNames.Comparer).ToDictionary(g => g.Key, g => g.First(), EnvNames.Comparer);
            var now = after.Where(v => v.Scope == scope).GroupBy(v => v.Name, EnvNames.Comparer).ToDictionary(g => g.Key, g => g.First(), EnvNames.Comparer);

            foreach (var (name, variable) in now)
            {
                if (!old.TryGetValue(name, out var was))
                {
                    changes.Add(new VariableChange(scope, name, null, variable));
                }
                else if (was.RawValue != variable.RawValue || was.Kind != variable.Kind)
                {
                    changes.Add(new VariableChange(scope, name, was, variable));
                }
            }

            changes.AddRange(old.Where(o => !now.ContainsKey(o.Key)).Select(o => new VariableChange(scope, o.Key, o.Value, null)));
        }

        return [.. changes.OrderBy(c => c.Scope).ThenBy(c => c.Name, EnvNames.Comparer)];
    }

    /// <summary>For a list variable such as PATH, the entries that came and went; null for any other.</summary>
    public static ListChange? Entries(VariableChange change)
    {
        if (!EnvNames.IsListVariable(change.Name))
        {
            return null;
        }

        var before = PathList.Split(change.Before?.RawValue).Parts;
        var after = PathList.Split(change.After?.RawValue).Parts;

        return new ListChange(
            [.. after.Where(a => !before.Contains(a, StringComparer.OrdinalIgnoreCase))],
            [.. before.Where(b => !after.Contains(b, StringComparer.OrdinalIgnoreCase))]);
    }

    /// <summary>A plan that puts each change back: what was added goes, what was removed returns, what changed reverts.</summary>
    /// <remarks>Each step's "before" is the variable as it is now, so the save refuses to run if it moved again meanwhile.</remarks>
    public static ChangePlan PutBack(IEnumerable<VariableChange> changes) =>
        new([.. changes.Select(c => new VariableChange(c.Scope, c.Name, c.After, c.Before))]);

    /// <summary>The plan that makes the environment match a profile.</summary>
    /// <param name="profile">What to load.</param>
    /// <param name="current">The environment now.</param>
    /// <param name="exact">Whether variables the profile does not have are removed too; otherwise they are left alone.</param>
    /// <param name="includeMachine">Whether machine variables are touched; needs administrator rights.</param>
    public static ChangePlan Load(EnvironmentProfile profile, EnvironmentState current, bool exact, bool includeMachine)
    {
        var scopes = includeMachine ? new[] { EnvScope.User, EnvScope.Machine } : [EnvScope.User];
        var wanted = profile.Variables.Where(v => scopes.Contains(v.Scope)).ToList();
        var now = scopes.SelectMany(current.Get).ToList();

        // A profile without machine variables says nothing about them, so even
        // an exact load leaves them alone.
        var changes = Between(now, wanted)
            .Where(c => c.After is not null || (exact && profile.Variables.Any(v => v.Scope == c.Scope)))
            .ToList();

        return new ChangePlan(changes);
    }
}
