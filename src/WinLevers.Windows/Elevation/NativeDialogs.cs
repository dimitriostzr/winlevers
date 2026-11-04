using System.Runtime.InteropServices;

namespace WinLevers.Windows.Elevation;

/// <summary>Plain Windows message boxes, for a process with no window of its own, such as the administrator helper.</summary>
public static partial class NativeDialogs
{
    private const uint OkCancel = 0x1;
    private const uint IconWarning = 0x30;
    private const uint DefaultSecondButton = 0x100;
    private const uint SetForeground = 0x10000;
    private const uint Topmost = 0x40000;
    private const int IdOk = 1;

    /// <summary>Asks OK or Cancel, with Cancel as the default button, and says whether OK was chosen.</summary>
    public static bool OkCancelWarning(string text, string caption) =>
        MessageBoxW(IntPtr.Zero, text, caption, OkCancel | IconWarning | DefaultSecondButton | SetForeground | Topmost) == IdOk;

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
