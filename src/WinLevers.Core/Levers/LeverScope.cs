namespace WinLevers.Core.Levers;

/// <summary>Whether a change is per-user or machine-wide.</summary>
public enum LeverScope
{
    /// <summary>Writable without elevation. Runs in the app's own process.</summary>
    User,

    /// <summary>
    /// Needs an administrator. When the app is not elevated, these run in the
    /// administrator helper, behind one UAC prompt per batch.
    /// </summary>
    Machine,
}
