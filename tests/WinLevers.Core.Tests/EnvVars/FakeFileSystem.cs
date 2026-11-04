using Xunit;
using WinLevers.Core.EnvVars.Analysis;
using WinLevers.Core.EnvVars;

namespace WinLevers.Core.Tests.EnvVars;

/// <summary>An in-memory file system. A drive root exists when any folder on that drive exists.</summary>
internal sealed class FakeFileSystem : IFileSystem
{
    private readonly Dictionary<string, List<FileEntry>> _directories = new(PathNormalizer.Comparer);

    public FakeFileSystem WithDirectory(string path, params string[] files)
    {
        Entries(path).AddRange(files.Select(f => new FileEntry(f)));
        return this;
    }

    public FakeFileSystem WithAlias(string path, string file)
    {
        Entries(path).Add(new FileEntry(file, IsAppExecutionAlias: true));
        return this;
    }

    public bool DirectoryExists(string path)
    {
        var key = PathNormalizer.Normalize(path);
        return _directories.ContainsKey(key)
            || (key.Length == 2 && key[1] == ':' && _directories.Keys.Any(k => k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase)));
    }

    public IReadOnlyList<FileEntry> GetFiles(string directory) =>
        _directories.TryGetValue(PathNormalizer.Normalize(directory), out var files) ? files : [];

    private List<FileEntry> Entries(string path)
    {
        var key = PathNormalizer.Normalize(path);
        if (!_directories.TryGetValue(key, out var files))
        {
            files = [];
            _directories[key] = files;
        }

        return files;
    }
}
