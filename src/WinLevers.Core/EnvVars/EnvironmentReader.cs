using WinLevers.Core.Registry;

namespace WinLevers.Core.EnvVars;

/// <summary>Reads the stored environment through the same registry seam as every lever.</summary>
/// <remarks>
/// Values are read without expanding them, so a REG_EXPAND_SZ PATH keeps its
/// %VAR% references and is written back with them. Values that are not text
/// (a DWORD someone put in the Environment key) are left out: Windows ignores
/// them when it builds the environment, and offering them for editing as text
/// would change their type.
/// </remarks>
public sealed class EnvironmentReader
{
    /// <summary>Variables Windows sets for the session before it applies the registry environment.</summary>
    private static readonly string[] SessionVariableNames =
    [
        "ALLUSERSPROFILE", "APPDATA", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432",
        "COMPUTERNAME", "HOMEDRIVE", "HOMEPATH", "LOCALAPPDATA", "LOGONSERVER", "ProgramData", "ProgramFiles",
        "ProgramFiles(x86)", "ProgramW6432", "PUBLIC", "SystemDrive", "SystemRoot", "USERDOMAIN",
        "USERDOMAIN_ROAMINGPROFILE", "USERNAME", "USERPROFILE",
    ];

    private readonly IRegistry _registry;
    private readonly IReadOnlyDictionary<string, string> _session;
    private readonly int? _sessionId;
    private readonly TimeProvider _clock;

    /// <summary>Creates a reader over a registry.</summary>
    /// <param name="registry">Where the variables are stored.</param>
    /// <param name="session">See <see cref="EnvironmentState.Session"/>; usually <see cref="SessionVariables"/>.</param>
    /// <param name="sessionId">The sign-in session, whose own subkey holds part of the volatile variables.</param>
    /// <param name="clock">The time source, for tests.</param>
    public EnvironmentReader(
        IRegistry registry,
        IReadOnlyDictionary<string, string> session,
        int? sessionId = null,
        TimeProvider? clock = null)
    {
        _registry = registry;
        _session = session;
        _sessionId = sessionId;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The session variables of this process, which are the ones Windows set at sign-in.</summary>
    /// <param name="lookup">Reads one variable; the process environment unless told otherwise.</param>
    public static IReadOnlyDictionary<string, string> SessionVariables(Func<string, string?>? lookup = null)
    {
        lookup ??= Environment.GetEnvironmentVariable;
        var result = new Dictionary<string, string>(EnvNames.Comparer);

        foreach (var name in SessionVariableNames)
        {
            if (lookup(name) is { } value)
            {
                result[name] = value;
            }
        }

        return result;
    }

    /// <summary>Reads the machine, user and volatile variables.</summary>
    /// <exception cref="RegistryAccessDeniedException">A key could not be read.</exception>
    public EnvironmentState Capture() => new()
    {
        Machine = Read(EnvScope.Machine),
        User = Read(EnvScope.User),
        Volatile = Read(EnvScope.Volatile),
        Session = _session,
        CapturedAt = _clock.GetUtcNow(),
    };

    /// <summary>Reads one scope's variables.</summary>
    /// <exception cref="RegistryAccessDeniedException">The key could not be read.</exception>
    public IReadOnlyList<EnvVariable> Read(EnvScope scope) => scope switch
    {
        EnvScope.Machine => ReadKey(RegistryHive.LocalMachine, EnvironmentKeys.Machine, scope),
        EnvScope.User => ReadKey(RegistryHive.CurrentUser, EnvironmentKeys.User, scope),

        // Top-level values plus the per-session subkey, which is named after the session id.
        EnvScope.Volatile => _sessionId is { } id
            ? [.. ReadKey(RegistryHive.CurrentUser, EnvironmentKeys.Volatile, scope),
               .. ReadKey(RegistryHive.CurrentUser, $@"{EnvironmentKeys.Volatile}\{id}", scope)]
            : ReadKey(RegistryHive.CurrentUser, EnvironmentKeys.Volatile, scope),

        _ => [],
    };

    private List<EnvVariable> ReadKey(RegistryHive hive, string path, EnvScope scope)
    {
        var result = new List<EnvVariable>();

        foreach (var name in _registry.GetValueNames(hive, path))
        {
            // The key's (Default) value is not a variable.
            if (name.Length == 0 || _registry.GetValue(hive, path, name) is not { } value || value.AsString() is not { } text)
            {
                continue;
            }

            var kind = value.Kind == RegistryValueKind.ExpandString ? EnvValueKind.ExpandString : EnvValueKind.String;
            result.Add(new EnvVariable(scope, name, text, kind));
        }

        return result;
    }
}
