using System.Runtime.InteropServices;
using Microsoft.Win32;
using WinRegistry = Microsoft.Win32.Registry;
using WinLevers.Core.Programs;

namespace WinLevers.Windows.Programs;

/// <summary>Defaults read through the shell's association API, changed through Windows' own chooser.</summary>
public sealed partial class WindowsDefaultApps : IDefaultApps
{
    private const string FileExts = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";
    private const string UrlAssociations = @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations";

    private const uint IgnoreUnknown = 0x400;
    private const int Executable = 2;
    private const int FriendlyAppName = 4;

    private const uint AllowRegistration = 0x1;
    private const uint RegisterExtension = 0x2;
    private const uint ForceRegistration = 0x8;
    private const uint UrlProtocol = 0x40;

    /// <inheritdoc/>
    public IReadOnlyList<DefaultApp> Read(IEnumerable<(string Type, string Group)> types) =>
        [.. types.Select(t => One(t.Type, t.Group))];

    /// <inheritdoc/>
    public IReadOnlyList<string> ChosenTypes()
    {
        try
        {
            using var exts = WinRegistry.CurrentUser.OpenSubKey(FileExts);
            return exts is null ? [] : [.. exts.GetSubKeyNames().Where(e => e.StartsWith('.') && exts.OpenSubKey($@"{e}\UserChoice") is { } choice && Dispose(choice))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return [];
        }
    }

    /// <inheritdoc/>
    public bool Choose(string type, IntPtr owner)
    {
        var info = new OpenAsInfo
        {
            File = type.StartsWith('.') ? $"file{type}" : type,
            Class = null,
            Flags = type.StartsWith('.') ? AllowRegistration | RegisterExtension | ForceRegistration : AllowRegistration | ForceRegistration | UrlProtocol,
        };

        return SHOpenWithDialog(owner, ref info) == 0;
    }

    private static DefaultApp One(string type, string group)
    {
        var progId = ProgIdOf(type);
        var name = Query(type, FriendlyAppName);

        return new DefaultApp(type, group, progId, name is { Length: > 0 } ? name : progId is null ? "Not set" : progId, Query(type, Executable));
    }

    private static string? ProgIdOf(string type)
    {
        var key = type.StartsWith('.') ? $@"{FileExts}\{type}\UserChoice" : $@"{UrlAssociations}\{type}\UserChoice";

        try
        {
            using var choice = WinRegistry.CurrentUser.OpenSubKey(key);
            return choice?.GetValue("ProgId") as string;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static string? Query(string type, int what)
    {
        var buffer = new char[1024];
        var size = (uint)buffer.Length;
        var result = AssocQueryStringW(IgnoreUnknown, what, type, null, buffer, ref size);

        return result == 0 && size > 1 ? new string(buffer, 0, (int)size - 1) : null;
    }

    private static bool Dispose(RegistryKey key)
    {
        key.Dispose();
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OpenAsInfo
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string File;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Class;

        public uint Flags;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryStringW(uint flags, int str, string assoc, string? extra, [Out] char[] output, ref uint size);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHOpenWithDialog(IntPtr owner, ref OpenAsInfo info);
}
