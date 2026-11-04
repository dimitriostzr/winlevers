using System.Diagnostics;
using System.Runtime.InteropServices;
using WinLevers.Core.Tools;

namespace WinLevers.Windows.Tools;

/// <summary>Measures and empties cleanup categories: files deleted one by one, anything in use or too new left alone.</summary>
/// <remarks>
/// Links are never followed, so a junction inside a temp folder cannot lead a
/// cleanup somewhere else. The Recycle Bin goes through the shell, which
/// empties every drive's bin.
/// </remarks>
public sealed partial class WindowsCleaner : ICleaner
{
    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <inheritdoc/>
    public Task<(long Bytes, int Files)?> MeasureAsync(CleanupCategory category, CancellationToken cancellationToken) =>
        Task.Run<(long, int)?>(() =>
        {
            if (category.IsRecycleBin)
            {
                var info = new RecycleBinInfo { Size = Marshal.SizeOf<RecycleBinInfo>() };
                return SHQueryRecycleBinW(null, ref info) == 0 ? (info.Bytes, (int)info.Items) : null;
            }

            long bytes = 0;
            var files = 0;
            var readable = false;

            foreach (var file in Files(category))
            {
                cancellationToken.ThrowIfCancellationRequested();
                readable = true;

                try
                {
                    bytes += file.Length;
                    files++;
                }
                catch (IOException)
                {
                    // Gone since it was listed.
                }
            }

            // A folder that exists but lists nothing may simply be unreadable
            // without administrator rights.
            return readable || !category.NeedsAdmin || Roots(category).All(r => !Directory.Exists(r) && !File.Exists(r)) ? (bytes, files) : null;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<CleanupResult> CleanAsync(CleanupCategory category, CancellationToken cancellationToken) =>
        Task.Run(() => Clean(category, cancellationToken), cancellationToken);

    /// <summary>Empties a category in this process: the app's for your own, the helper's for the system's.</summary>
    public static CleanupResult Clean(CleanupCategory category, CancellationToken cancellationToken = default)
    {
        if (category.IsRecycleBin)
        {
            var info = new RecycleBinInfo { Size = Marshal.SizeOf<RecycleBinInfo>() };
            SHQueryRecycleBinW(null, ref info);
            const uint NoConfirmation = 0x1, NoProgress = 0x2, NoSound = 0x4;
            var result = SHEmptyRecycleBinW(IntPtr.Zero, null, NoConfirmation | NoProgress | NoSound);
            return result == 0 ? new CleanupResult(info.Bytes, (int)info.Items, 0) : new CleanupResult(0, 0, (int)info.Items);
        }

        long freed = 0;
        int deleted = 0, skipped = 0;
        DateTime? cutoff = category.MinAgeHours > 0 ? DateTime.UtcNow.AddHours(-category.MinAgeHours) : null;

        void Count(SafeDelete.Result result, long bytes)
        {
            if (result == SafeDelete.Result.Deleted)
            {
                freed += bytes;
                deleted++;
            }
            else
            {
                skipped++;
            }
        }

        // Each item is deleted through a handle that is checked to still be
        // under its root, never by its listed path: see SafeDelete.
        foreach (var root in Roots(category))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(root))
            {
                if (Path.GetDirectoryName(root) is { } parent && SafeDelete.FinalPathOf(parent) is { } parentFinal)
                {
                    Count(SafeDelete.File(root, parentFinal, cutoff, out var size), size);
                }

                continue;
            }

            if (!Directory.Exists(root) || SafeDelete.FinalPathOf(root) is not { } rootFinal)
            {
                continue;
            }

            List<string> files;

            try
            {
                files = [.. Directory.EnumerateFiles(root, "*", Walk)];
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Count(SafeDelete.File(file, rootFinal, cutoff, out var size), size);
            }

            // Empty folders left behind go too, deepest first; the root stays.
            List<string> folders;

            try
            {
                folders = [.. Directory.EnumerateDirectories(root, "*", Walk).OrderByDescending(f => f.Length)];
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var folder in folders)
            {
                // Not empty, in use or not ours to remove: it costs nothing to leave.
                SafeDelete.EmptyFolder(folder, rootFinal);
            }
        }

        return new CleanupResult(freed, deleted, skipped);
    }

    /// <inheritdoc/>
    public bool IsBlocked(CleanupCategory category) =>
        category.MustBeClosed is { } name && Process.GetProcessesByName(name).Length > 0;

    /// <summary>The category's folders and files, with variables expanded and "*" levels opened.</summary>
    public static IEnumerable<string> Roots(CleanupCategory category)
    {
        foreach (var template in category.Paths)
        {
            var path = TrustedPaths.Expand(template);
            var star = path.IndexOf(@"\*\", StringComparison.Ordinal);

            if (star < 0)
            {
                yield return path;
                continue;
            }

            var parent = path[..star];

            if (!Directory.Exists(parent))
            {
                continue;
            }

            foreach (var child in Directory.EnumerateDirectories(parent))
            {
                yield return child + path[(star + 2)..];
            }
        }
    }

    private static IEnumerable<FileInfo> Files(CleanupCategory category)
    {
        foreach (var root in Roots(category))
        {
            if (File.Exists(root))
            {
                yield return new FileInfo(root);
            }
            else if (Directory.Exists(root))
            {
                IEnumerable<FileInfo> files;

                try
                {
                    files = new DirectoryInfo(root).EnumerateFiles("*", Walk).ToList();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                foreach (var file in files)
                {
                    yield return file;
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct RecycleBinInfo
    {
        public int Size;
        public long Bytes;
        public long Items;
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBinW(string? rootPath, ref RecycleBinInfo info);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHEmptyRecycleBinW(IntPtr window, string? rootPath, uint flags);
}

/// <summary>Adds up folders, in parallel, without following links.</summary>
public sealed class WindowsSpaceScanner : ISpaceScanner
{
    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <inheritdoc/>
    public Task<(IReadOnlyList<SpaceItem> Children, IReadOnlyList<SpaceItem> LargestFiles, int Unreadable)> ScanAsync(string folder, IProgress<int> progress, CancellationToken cancellationToken) =>
        Task.Run<(IReadOnlyList<SpaceItem>, IReadOnlyList<SpaceItem>, int)>(() =>
        {
            var read = 0;
            var unreadable = 0;
            var largest = new PriorityQueue<SpaceItem, long>();
            var gate = new object();

            void Keep(FileInfo file)
            {
                lock (gate)
                {
                    largest.Enqueue(new SpaceItem(file.FullName, file.Name, file.Length, 1, false), file.Length);

                    if (largest.Count > 50)
                    {
                        largest.Dequeue();
                    }
                }
            }

            (long Bytes, int Files) Total(DirectoryInfo dir)
            {
                long bytes = 0;
                var files = 0;
                var stack = new Stack<DirectoryInfo>([dir]);

                while (stack.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var current = stack.Pop();

                    try
                    {
                        foreach (var entry in current.EnumerateFileSystemInfos("*", Walk))
                        {
                            if (entry is FileInfo file)
                            {
                                bytes += file.Length;
                                files++;
                                Keep(file);
                            }
                            else if (entry is DirectoryInfo sub)
                            {
                                stack.Push(sub);
                            }
                        }
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        Interlocked.Increment(ref unreadable);
                    }

                    progress.Report(Interlocked.Increment(ref read));
                }

                return (bytes, files);
            }

            var root = new DirectoryInfo(folder);
            var children = new System.Collections.Concurrent.ConcurrentBag<SpaceItem>();
            var entries = root.EnumerateFileSystemInfos("*", Walk).ToList();

            Parallel.ForEach(entries, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken }, entry =>
            {
                if (entry is FileInfo file)
                {
                    Keep(file);
                    children.Add(new SpaceItem(file.FullName, file.Name, file.Length, 1, false));
                }
                else if (entry is DirectoryInfo dir)
                {
                    var (bytes, files) = Total(dir);
                    children.Add(new SpaceItem(dir.FullName, dir.Name, bytes, files, true));
                }
            });

            var top = new List<SpaceItem>();

            while (largest.Count > 0)
            {
                top.Add(largest.Dequeue());
            }

            top.Reverse();
            return ([.. children.OrderByDescending(c => c.Bytes)], top, unreadable);
        }, cancellationToken);
}
