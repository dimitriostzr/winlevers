namespace WinLevers.Core.EnvVars;

/// <summary>A point-in-time capture of the stored (unexpanded) environment.</summary>
public sealed record EnvironmentState
{
    /// <summary>The variables for everyone on the machine.</summary>
    public required IReadOnlyList<EnvVariable> Machine { get; init; }

    /// <summary>The signed-in user's own variables.</summary>
    public required IReadOnlyList<EnvVariable> User { get; init; }

    /// <summary>The variables Windows sets for this sign-in, such as the logon server.</summary>
    public IReadOnlyList<EnvVariable> Volatile { get; init; } = [];

    /// <summary>
    /// Variables Windows defines for the logon session before it reads the registry
    /// (SystemRoot, USERPROFILE, ProgramFiles, ...). Needed to expand %VAR% references the way Windows does.
    /// </summary>
    public IReadOnlyDictionary<string, string> Session { get; init; } = new Dictionary<string, string>();

    /// <summary>When it was read.</summary>
    public DateTimeOffset CapturedAt { get; init; }

    /// <summary>The variables of one scope; empty for a scope that is not stored.</summary>
    public IReadOnlyList<EnvVariable> Get(EnvScope scope) => scope switch
    {
        EnvScope.Machine => Machine,
        EnvScope.User => User,
        EnvScope.Volatile => Volatile,
        _ => [],
    };

    /// <summary>One variable by name, ignoring case as Windows does.</summary>
    public EnvVariable? Find(EnvScope scope, string name) =>
        Get(scope).FirstOrDefault(v => EnvNames.Comparer.Equals(v.Name, name));
}
