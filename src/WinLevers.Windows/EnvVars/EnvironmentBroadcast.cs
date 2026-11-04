using System.Runtime.InteropServices;
using WinLevers.Core.EnvVars;

namespace WinLevers.Windows.EnvVars;

/// <summary>Sends WM_SETTINGCHANGE for "Environment", the way the System Properties dialog does.</summary>
public sealed partial class EnvironmentBroadcast : IEnvironmentBroadcast
{
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;

    /// <inheritdoc/>
    public void Broadcast()
    {
        var area = Marshal.StringToHGlobalUni("Environment");

        try
        {
            // Abort on hung windows and give up after five seconds, so one
            // frozen program cannot hold up the save.
            SendMessageTimeoutW(HwndBroadcast, WmSettingChange, IntPtr.Zero, area, SmtoAbortIfHung, 5000, out _);
        }
        finally
        {
            Marshal.FreeHGlobal(area);
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr SendMessageTimeoutW(
        IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
}
