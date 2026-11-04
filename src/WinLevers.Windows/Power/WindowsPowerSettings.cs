using System.Runtime.InteropServices;
using WinLevers.Core.Settings;

namespace WinLevers.Windows.Power;

/// <summary>The power plan in use, through the Power Management API that Settings and powercfg use.</summary>
/// <remarks>
/// Reads and writes the active plan's AC and DC values, then makes the plan
/// active again, which is how a change takes effect at once. A standard user
/// may change the plan in use, as Settings → Power lets them, so no
/// administrator rights are needed.
/// </remarks>
public sealed partial class WindowsPowerSettings : IPowerSettings
{
    private const uint Success = 0;

    /// <inheritdoc/>
    public uint? Read(Guid subgroup, Guid setting, bool pluggedIn)
    {
        if (ActiveScheme() is not { } scheme)
        {
            return null;
        }

        var result = pluggedIn
            ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out var ac)
            : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out ac);

        return result == Success ? ac : null;
    }

    /// <inheritdoc/>
    public void Write(Guid subgroup, Guid setting, bool pluggedIn, uint value)
    {
        var scheme = ActiveScheme() ?? throw new SettingAccessException("Windows did not say which power plan is in use.");

        var result = pluggedIn
            ? PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, value)
            : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, value);

        if (result != Success)
        {
            throw new SettingAccessException($"Windows refused the power setting (error {result}).");
        }

        // Writing changes the stored plan; making it active again is what
        // makes the running system pick the new value up.
        result = PowerSetActiveScheme(IntPtr.Zero, ref scheme);

        if (result != Success)
        {
            throw new SettingAccessException($"The power setting was saved but not applied (error {result}).");
        }
    }

    private static Guid? ActiveScheme()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out var pointer) != Success || pointer == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStructure<Guid>(pointer);
        }
        finally
        {
            LocalFree(pointer);
        }
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerReadACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subgroup, ref Guid setting, out uint value);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerReadDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subgroup, ref Guid setting, out uint value);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerWriteACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subgroup, ref Guid setting, uint value);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerWriteDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subgroup, ref Guid setting, uint value);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr LocalFree(IntPtr memory);
}
