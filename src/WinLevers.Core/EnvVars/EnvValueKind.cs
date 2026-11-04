namespace WinLevers.Core.EnvVars;

/// <summary>Registry value type of an environment variable.</summary>
public enum EnvValueKind
{
    /// <summary>REG_SZ: stored and used literally; %VAR% references are not expanded.</summary>
    String,

    /// <summary>REG_EXPAND_SZ: %VAR% references are expanded when the environment is built.</summary>
    ExpandString,
}
