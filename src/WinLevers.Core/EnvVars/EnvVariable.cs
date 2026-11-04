namespace WinLevers.Core.EnvVars;

/// <summary>A single environment variable as stored, before expansion.</summary>
public sealed record EnvVariable(EnvScope Scope, string Name, string RawValue, EnvValueKind Kind)
{
    /// <summary>Whether %VAR% references in the value are replaced when the environment is built.</summary>
    public bool IsExpandable => Kind == EnvValueKind.ExpandString;

    /// <summary>The registry type's own name, as regedit shows it.</summary>
    public string KindDisplay => Kind == EnvValueKind.ExpandString ? "REG_EXPAND_SZ" : "REG_SZ";
}
