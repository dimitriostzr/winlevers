namespace WinLevers.Core.EnvVars;

/// <summary>Tells running programs that the stored environment changed.</summary>
/// <remarks>
/// Explorer rebuilds the environment it hands to new programs only when told,
/// so without this a saved PATH would not reach a terminal opened from the
/// Start menu until the next sign-in. Programs already running keep their own
/// copy either way.
/// </remarks>
public interface IEnvironmentBroadcast
{
    /// <summary>Sends the notification. Never throws.</summary>
    void Broadcast();
}
