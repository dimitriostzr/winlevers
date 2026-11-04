using WinLevers.Core.Apps;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Levers;

/// <summary>One change to one setting, shaped so it can become one journal row.</summary>
/// <param name="LeverId">The lever that produced this op.</param>
/// <param name="AppKey">The app, or other subject, the op belongs to.</param>
/// <param name="AppDisplayName">The subject's name, copied so history survives its uninstall.</param>
/// <param name="Scope">Whether this needs elevation; Machine ops run in the administrator helper.</param>
/// <param name="Target">The package family name, executable path or item written for.</param>
/// <param name="Address">The setting to change.</param>
/// <param name="OldValue">What is there now; null means absent.</param>
/// <param name="NewValue">What to write; null means delete, reverting to Not set.</param>
/// <remarks>
/// One op per setting written, never one per app-lever pair. A lever that fans
/// out across four executables produces four ops with four different previous
/// values, and a revert has to put each one back where it came from.
///
/// <paramref name="AppDisplayName"/> and <paramref name="Scope"/> are copied
/// rather than looked up later. A journal row has to render in History after
/// its app has been uninstalled and its lever has been retired, and a revert
/// has to know whether it needs elevation without re-reading the lever table.
/// </remarks>
public sealed record WriteOp(
    string LeverId,
    AppKey AppKey,
    string AppDisplayName,
    LeverScope Scope,
    string Target,
    SettingAddress Address,
    RegistryValue? OldValue,
    RegistryValue? NewValue)
{
    /// <summary>Whether the write is refused when the setting no longer holds <see cref="OldValue"/>.</summary>
    /// <remarks>
    /// Off for levers. A permission read at scan time and changed since is
    /// still the user's to set, and the journal records what was really
    /// replaced. On for a value the user edited by hand, such as PATH: an
    /// installer may have added to it since, and writing the user's older
    /// copy over that would quietly undo the install.
    /// </remarks>
    public bool RequireUnchanged { get; init; }
}
