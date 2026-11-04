namespace WinLevers.Core.EnvVars;

/// <summary>The file system queries the PATH doctor needs. Faked in tests.</summary>
public interface IFileSystem
{
    /// <summary>Whether the folder exists; false when it cannot be checked.</summary>
    bool DirectoryExists(string path);

    /// <summary>Files directly in <paramref name="directory"/>; empty if it does not exist or cannot be read.</summary>
    IReadOnlyList<FileEntry> GetFiles(string directory);
}

/// <summary>One file in a PATH folder.</summary>
/// <param name="Name">File name with extension.</param>
/// <param name="IsAppExecutionAlias">
/// A zero-byte reparse point such as the python.exe stub in %LOCALAPPDATA%\Microsoft\WindowsApps.
/// </param>
public sealed record FileEntry(string Name, bool IsAppExecutionAlias = false);
