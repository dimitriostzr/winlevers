namespace WinLevers.Core.EnvVars;

/// <summary>Where an environment variable lives.</summary>
public enum EnvScope
{
    /// <summary>HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment. Writing requires elevation.</summary>
    Machine,

    /// <summary>HKCU\Environment.</summary>
    User,

    /// <summary>HKCU\Volatile Environment. Set by Windows per logon session; read-only.</summary>
    Volatile,

    /// <summary>The live environment block of this process; read-only.</summary>
    Process,
}
