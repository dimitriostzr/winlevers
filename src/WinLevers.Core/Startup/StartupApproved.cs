using WinLevers.Core.Registry;

namespace WinLevers.Core.Startup;

/// <summary>The switch Task Manager's Startup apps page flips for Run entries and Startup folder files.</summary>
/// <remarks>
/// Explorer skips an entry whose StartupApproved value has its lowest bit set,
/// and starts it otherwise, including when there is no value at all. Disabling
/// through it leaves the Run entry and the shortcut exactly where they were,
/// which is what makes it reversible: Task Manager, Settings and WinLevers all
/// read the same twelve bytes. The first byte is the state; the last eight are
/// when it was switched off, which Task Manager shows.
/// </remarks>
public static class StartupApproved
{
    private const string Root = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    /// <summary>The approval key for the 64-bit Run key.</summary>
    public const string Run = Root + @"\Run";

    /// <summary>The approval key for the 32-bit (WOW6432Node) Run key.</summary>
    public const string Run32 = Root + @"\Run32";

    /// <summary>The approval key for a Startup folder.</summary>
    public const string StartupFolder = Root + @"\StartupFolder";

    /// <summary>The value that switches an entry on, as Task Manager writes it.</summary>
    public static RegistryValue Enabled { get; } = RegistryValue.Binary([2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

    /// <summary>The value that switches an entry off, stamped with when.</summary>
    public static RegistryValue Disabled(DateTimeOffset at)
    {
        var bytes = new byte[12];
        bytes[0] = 3;
        BitConverter.TryWriteBytes(bytes.AsSpan(4), at.ToFileTime());
        return RegistryValue.Binary(bytes);
    }

    /// <summary>Whether a value means the entry is switched off. No value means on.</summary>
    public static bool IsDisabled(RegistryValue? value) =>
        value?.AsBinary() is { Length: > 0 } bytes && (bytes[0] & 1) == 1;
}
