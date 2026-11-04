using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinLevers.Windows.Tools;

/// <summary>Deletes a file or an empty folder only if it is still where it was found, through one handle.</summary>
/// <remarks>
/// Cleanup lists a folder, then deletes what it listed, and the system
/// categories do that as an administrator in folders ordinary users can
/// create things in, such as C:\Windows\Temp. Deleting by path would let
/// someone swap a listed folder for a link to anywhere between the listing
/// and the delete, and have the administrator delete a file of their
/// choosing. So each item is opened without following links, its real path
/// is checked to be under the cleanup folder, its age is read from that same
/// handle, and the delete goes through that handle: there is no second look
/// at the path for anyone to race.
/// </remarks>
public static partial class SafeDelete
{
    private const uint Delete = 0x00010000;
    private const uint ReadAttributes = 0x80;
    private const uint ShareAll = 0x1 | 0x2 | 0x4;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;
    private const uint AttributeDirectory = 0x10;
    private const uint AttributeReparsePoint = 0x400;
    private const int FileBasicInfoClass = 0;
    private const int FileStandardInfoClass = 1;
    private const int FileDispositionInfoClass = 4;
    private const int FileDispositionInfoExClass = 21;
    private const uint DispositionDelete = 0x1;
    private const uint DispositionPosix = 0x2;
    private const uint DispositionIgnoreReadOnly = 0x10;

    /// <summary>What became of one item.</summary>
    public enum Result
    {
        /// <summary>Deleted.</summary>
        Deleted,

        /// <summary>Left: newer than the cut-off.</summary>
        TooNew,

        /// <summary>Left: in use, not allowed, gone, not empty, or no longer under the folder.</summary>
        Left,
    }

    /// <summary>A folder's real path, as handles under it report theirs; null when it cannot be opened or when any part of the path is a link.</summary>
    /// <remarks>
    /// A cleanup root has to be the folder it is named as. One reached
    /// through a link (a junction where an ordinary user could make one) is
    /// skipped, not cleaned wherever it leads.
    /// </remarks>
    public static string? FinalPathOf(string folder)
    {
        using var handle = CreateFileW(folder, ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);

        if (handle.IsInvalid
            || !GetFileInformationByHandleEx(handle, FileBasicInfoClass, out BasicInfo basic, Marshal.SizeOf<BasicInfo>())
            || (basic.Attributes & AttributeReparsePoint) != 0
            || FinalPath(handle) is not { } final)
        {
            return null;
        }

        var named = LongPath(Path.GetFullPath(folder)).TrimEnd('\\');
        return string.Equals(final.TrimEnd('\\'), named, StringComparison.OrdinalIgnoreCase) ? final : null;
    }

    // C:\Users\DIMITR~1\... as C:\Users\dimitriostzortzis\...: a short
    // name is not a link, and must not look like one.
    private static unsafe string LongPath(string path)
    {
        var buffer = new char[1024];

        fixed (char* chars = buffer)
        {
            var length = GetLongPathNameW(path, chars, (uint)buffer.Length);
            return length == 0 || length >= buffer.Length ? path : new string(chars, 0, (int)length);
        }
    }

    /// <summary>Deletes a file if it is a plain file under the root, older than the cut-off.</summary>
    /// <param name="path">The file, as listed.</param>
    /// <param name="rootFinalPath">The cleanup folder's real path, from <see cref="FinalPathOf"/>.</param>
    /// <param name="cutoffUtc">Files written after this are left; null for no age limit.</param>
    /// <param name="bytes">Its size, when deleted.</param>
    public static Result File(string path, string rootFinalPath, DateTime? cutoffUtc, out long bytes) =>
        Remove(path, rootFinalPath, cutoffUtc, directory: false, out bytes);

    /// <summary>Deletes a folder if it is a plain, empty folder under the root.</summary>
    public static Result EmptyFolder(string path, string rootFinalPath) =>
        Remove(path, rootFinalPath, null, directory: true, out _);

    private static Result Remove(string path, string rootFinalPath, DateTime? cutoffUtc, bool directory, out long bytes)
    {
        bytes = 0;

        using var handle = CreateFileW(path, Delete | ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting,
            OpenReparsePoint | (directory ? BackupSemantics : 0), IntPtr.Zero);

        if (handle.IsInvalid)
        {
            return Result.Left;
        }

        if (!GetFileInformationByHandleEx(handle, FileBasicInfoClass, out BasicInfo basic, Marshal.SizeOf<BasicInfo>()))
        {
            return Result.Left;
        }

        // A link is never followed and never removed: what it points at is
        // not this cleanup's to touch.
        if ((basic.Attributes & AttributeReparsePoint) != 0 || ((basic.Attributes & AttributeDirectory) != 0) != directory)
        {
            return Result.Left;
        }

        if (FinalPath(handle) is not { } final
            || !final.StartsWith(rootFinalPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Left;
        }

        if (cutoffUtc is { } cutoff && DateTime.FromFileTimeUtc(basic.LastWriteTime) > cutoff)
        {
            return Result.TooNew;
        }

        if (!directory && GetFileInformationByHandleEx(handle, FileStandardInfoClass, out StandardInfo standard, Marshal.SizeOf<StandardInfo>()))
        {
            bytes = standard.EndOfFile;
        }

        // Windows 10 1809 and later delete at once, read-only or not; the
        // older form is the fallback for file systems that refuse it.
        var ex = new DispositionInfoEx { Flags = DispositionDelete | DispositionPosix | DispositionIgnoreReadOnly };

        if (SetFileInformationByHandle(handle, FileDispositionInfoExClass, ref ex, Marshal.SizeOf<DispositionInfoEx>()))
        {
            return Result.Deleted;
        }

        var plain = new DispositionInfo { DeleteFile = 1 };
        return SetFileInformationByHandle(handle, FileDispositionInfoClass, ref plain, Marshal.SizeOf<DispositionInfo>())
            ? Result.Deleted
            : Result.Left;
    }

    private static unsafe string? FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[1024];

        fixed (char* chars = buffer)
        {
            var length = GetFinalPathNameByHandleW(handle, chars, (uint)buffer.Length, 0);

            if (length == 0 || length >= buffer.Length)
            {
                return null;
            }

            var path = new string(chars, 0, (int)length);
            return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInfo
    {
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public long ChangeTime;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StandardInfo
    {
        public long AllocationSize;
        public long EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending;
        public byte Directory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispositionInfoEx
    {
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispositionInfo
    {
        public byte DeleteFile;
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out BasicInfo info, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out StandardInfo info, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref DispositionInfoEx info, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref DispositionInfo info, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static unsafe partial uint GetFinalPathNameByHandleW(SafeFileHandle handle, char* path, uint length, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint GetLongPathNameW(string shortPath, char* longPath, uint length);
}
