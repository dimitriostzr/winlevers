namespace WinLevers.Core.Devices;

/// <summary>When each area of the app last looked at the machine.</summary>
/// <remarks>
/// WinLevers does nothing in the background, so "new since you last
/// looked" is measured from the previous time the area was opened. The
/// first visit has nothing before it, and calls nothing new.
/// </remarks>
public interface ILastCheckStore
{
    /// <summary>When the area last looked, or null if it never has.</summary>
    DateTimeOffset? Get(string area);

    /// <summary>Records that the area looked now. A failure is swallowed: losing it loses only the "new" marks.</summary>
    void Set(string area, DateTimeOffset at);
}
