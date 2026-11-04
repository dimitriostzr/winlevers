using System.Runtime.InteropServices;

namespace WinLevers.Windows.Elevation;

/// <summary>Whether WinLevers is being used over Remote Desktop.</summary>
public static partial class RemoteSession
{
    private const int SmRemoteSession = 0x1000;

    /// <summary>True when this session is a Remote Desktop session rather than the PC's own screen.</summary>
    public static bool IsRemote => GetSystemMetrics(SmRemoteSession) != 0;

    /// <summary>The sentence that opens every warning about cutting the session off.</summary>
    public const string Lead =
        "You are connected to this PC over Remote Desktop. These changes may end this session, and undoing them then needs someone at the PC:";

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);
}
