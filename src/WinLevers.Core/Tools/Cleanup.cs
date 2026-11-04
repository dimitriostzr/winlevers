namespace WinLevers.Core.Tools;

/// <summary>Something WinLevers can clean: what it is, where it lives, and whether it needs administrator rights.</summary>
/// <param name="Key">The name the administrator helper is given: never a path.</param>
/// <param name="Name">"Windows Update downloads".</param>
/// <param name="Description">What it is and what removing it costs.</param>
/// <param name="NeedsAdmin">Whether it is in a folder only administrators can empty.</param>
/// <param name="Paths">Folders or files, with environment variables; a "*" segment matches every folder at that level, such as each browser profile.</param>
public sealed record CleanupCategory(string Key, string Name, string Description, bool NeedsAdmin, IReadOnlyList<string> Paths)
{
    /// <summary>Files newer than this are left alone, so nothing a running program just made disappears under it.</summary>
    public int MinAgeHours { get; init; }

    /// <summary>A program that must be closed first, such as a browser whose cache this is.</summary>
    public string? MustBeClosed { get; init; }

    /// <summary>Whether this is the Recycle Bin, which is emptied through the shell rather than by deleting files.</summary>
    public bool IsRecycleBin => Key == "recycle-bin";
}

/// <summary>The fixed list of what can be cleaned. The helper resolves keys against it, so it can only ever clean these places.</summary>
public static class CleanupCatalog
{
    /// <summary>Every category, yours first, then the system's.</summary>
    public static IReadOnlyList<CleanupCategory> All { get; } =
    [
        new("recycle-bin", "Recycle Bin", "Files you deleted. Emptying it removes them for good.", false, []),
        new("user-temp", "Your temporary files", "Left behind by installers and programs. Files from the last day are kept, in case something is still using them.", false, [@"%TEMP%"]) { MinAgeHours = 24 },
        new("crash-dumps", "Your crash dumps", "Memory snapshots taken when a program crashed; only useful to its developer.", false, [@"%LOCALAPPDATA%\CrashDumps"]),
        new("user-wer", "Your error reports", "Reports Windows kept about programs that failed.", false, [@"%LOCALAPPDATA%\Microsoft\Windows\WER"]),
        new("edge-cache", "Microsoft Edge cache", "Copies of pages and images Edge keeps to load sites faster; they come back as you browse. Close Edge first.", false,
            [@"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\Cache", @"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\Code Cache", @"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\GPUCache"]) { MustBeClosed = "msedge" },
        new("chrome-cache", "Google Chrome cache", "Copies of pages and images Chrome keeps to load sites faster; they come back as you browse. Close Chrome first.", false,
            [@"%LOCALAPPDATA%\Google\Chrome\User Data\*\Cache", @"%LOCALAPPDATA%\Google\Chrome\User Data\*\Code Cache", @"%LOCALAPPDATA%\Google\Chrome\User Data\*\GPUCache"]) { MustBeClosed = "chrome" },
        new("windows-temp", "Windows temporary files", "Windows' own temporary folder. Files from the last day are kept.", true, [@"%WINDIR%\Temp"]) { MinAgeHours = 24 },
        new("update-cache", "Windows Update downloads", "Updates already downloaded and installed. Windows downloads again anything it still needs.", true, [@"%WINDIR%\SoftwareDistribution\Download"]),
        new("delivery-optimization", "Delivery Optimization cache", "Update pieces Windows keeps to share with other PCs.", true,
            [@"%WINDIR%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"]),
        new("system-wer", "Windows error reports", "Reports Windows kept about crashes and failures, for every user.", true,
            [@"%PROGRAMDATA%\Microsoft\Windows\WER\ReportArchive", @"%PROGRAMDATA%\Microsoft\Windows\WER\ReportQueue"]),
        new("system-dumps", "Windows crash dumps", "Memory dumps from blue screens; only useful to diagnose them.", true, [@"%WINDIR%\Minidump", @"%WINDIR%\MEMORY.DMP"]),
    ];

    /// <summary>The keys the administrator helper accepts.</summary>
    public static IReadOnlySet<string> AdminKeys { get; } = All.Where(c => c.NeedsAdmin).Select(c => c.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>A category by key, or null.</summary>
    public static CleanupCategory? Find(string key) => All.FirstOrDefault(c => c.Key == key);
}

/// <summary>What cleaning a category did.</summary>
/// <param name="FreedBytes">Space given back.</param>
/// <param name="Deleted">Files deleted.</param>
/// <param name="Skipped">Files left because they were in use, too new or not allowed.</param>
public sealed record CleanupResult(long FreedBytes, int Deleted, int Skipped);

/// <summary>Measures and empties cleanup categories in this process.</summary>
public interface ICleaner
{
    /// <summary>How much a category holds, or null when it cannot be read without administrator rights. Never throws.</summary>
    Task<(long Bytes, int Files)?> MeasureAsync(CleanupCategory category, CancellationToken cancellationToken);

    /// <summary>Empties a category. Never throws.</summary>
    Task<CleanupResult> CleanAsync(CleanupCategory category, CancellationToken cancellationToken);

    /// <summary>Whether a program the category needs closed is running.</summary>
    bool IsBlocked(CleanupCategory category);
}

/// <summary>One folder or file in a space scan, with everything under it added up.</summary>
/// <param name="Path">Its full path.</param>
/// <param name="Name">Its name.</param>
/// <param name="Bytes">Its size, with everything under it.</param>
/// <param name="Files">How many files are under it.</param>
/// <param name="IsFolder">Whether it is a folder.</param>
public sealed record SpaceItem(string Path, string Name, long Bytes, int Files, bool IsFolder);

/// <summary>Adds up what folders hold.</summary>
public interface ISpaceScanner
{
    /// <summary>Every folder and file directly in a folder, each with everything under it added up, largest first; and the largest files found anywhere under it.</summary>
    /// <param name="folder">Where to look.</param>
    /// <param name="progress">Told the number of folders read so far.</param>
    /// <param name="cancellationToken">Stops the scan.</param>
    Task<(IReadOnlyList<SpaceItem> Children, IReadOnlyList<SpaceItem> LargestFiles, int Unreadable)> ScanAsync(string folder, IProgress<int> progress, CancellationToken cancellationToken);
}
