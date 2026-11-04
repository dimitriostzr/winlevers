
namespace WinLevers.Core.EnvVars;

/// <summary>
/// The environment a newly started program would get, built from an <see cref="EnvironmentState"/> in the
/// order Windows uses at logon: session variables, volatile variables, Machine variables, then User variables.
/// Within each scope REG_SZ values are set first, then REG_EXPAND_SZ values are expanded and set.
/// User PATH is appended to Machine PATH rather than replacing it.
/// </summary>
public sealed class ExpandedEnvironment
{
    private ExpandedEnvironment(
        Dictionary<string, string> variables,
        Dictionary<string, string> machineContext,
        Dictionary<string, string> userContext)
    {
        Variables = variables;
        MachineContext = machineContext;
        UserContext = userContext;
    }

    /// <summary>The final, effective variables.</summary>
    public IReadOnlyDictionary<string, string> Variables { get; }

    /// <summary>The variables visible while Machine values are expanded. User variables are not loaded yet.</summary>
    public IReadOnlyDictionary<string, string> MachineContext { get; }

    /// <summary>The variables visible once User values are applied.</summary>
    public IReadOnlyDictionary<string, string> UserContext { get; }

    /// <summary>The PATH a newly started program gets: machine entries, then user entries.</summary>
    public string EffectivePath => Variables.GetValueOrDefault(EnvNames.Path, "");

    /// <summary>The machine part of PATH on its own.</summary>
    public string MachinePath => MachineContext.GetValueOrDefault(EnvNames.Path, "");

    /// <summary>The variables a scope's %VAR% references expand against.</summary>
    public IReadOnlyDictionary<string, string> ContextFor(EnvScope scope) =>
        scope == EnvScope.Machine ? MachineContext : UserContext;

    /// <summary>Builds the environment the way Windows does at sign-in.</summary>
    public static ExpandedEnvironment Build(EnvironmentState state)
    {
        var env = new Dictionary<string, string>(state.Session, EnvNames.Comparer);
        Apply(env, state.Volatile, concatenate: false);
        Apply(env, state.Machine, concatenate: false);
        var machineContext = new Dictionary<string, string>(env, EnvNames.Comparer);
        Apply(env, state.User, concatenate: true);
        return new ExpandedEnvironment(env, machineContext, new Dictionary<string, string>(env, EnvNames.Comparer));
    }

    private static void Apply(Dictionary<string, string> env, IReadOnlyList<EnvVariable> variables, bool concatenate)
    {
        foreach (var v in variables.Where(v => !v.IsExpandable))
        {
            Set(env, v.Name, v.RawValue, concatenate);
        }

        foreach (var v in variables.Where(v => v.IsExpandable))
        {
            Set(env, v.Name, EnvExpander.Expand(v.RawValue, env).Value, concatenate);
        }
    }

    private static void Set(Dictionary<string, string> env, string name, string value, bool concatenate)
    {
        if (concatenate && EnvNames.IsConcatenated(name) && env.TryGetValue(name, out var existing) && existing.Length > 0)
        {
            env[name] = value.Length == 0 ? existing : existing.TrimEnd(PathList.Separator) + PathList.Separator + value;
        }
        else
        {
            env[name] = value;
        }
    }
}
