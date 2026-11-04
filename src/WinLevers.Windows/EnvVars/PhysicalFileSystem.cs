using WinLevers.Core.EnvVars;

namespace WinLevers.Windows.EnvVars;

/// <summary>The real file system, for the PATH health check's "does this folder exist" and "what is in it".</summary>
public sealed class PhysicalFileSystem : IFileSystem
{
    private static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,

        // CreateProcess finds hidden and system files too, so do not skip them.
        AttributesToSkip = FileAttributes.None,
    };

    /// <inheritdoc/>
    public bool DirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<FileEntry> GetFiles(string directory)
    {
        try
        {
            return new DirectoryInfo(directory)
                .EnumerateFiles("*", Options)
                .Select(f => new FileEntry(f.Name, IsAppExecutionAlias(f)))
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    // App execution aliases are IO_REPARSE_TAG_APPEXECLINK reparse points that report zero length.
    private static bool IsAppExecutionAlias(FileInfo file) =>
        file.Attributes.HasFlag(FileAttributes.ReparsePoint) && file.Length == 0;
}
