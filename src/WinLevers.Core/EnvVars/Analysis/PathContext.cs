namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>Everything a rule needs, with file system lookups cached for the duration of one analysis.</summary>
public sealed class PathContext
{
    private static readonly EnvScope[] s_pathScopes = [EnvScope.Machine, EnvScope.User];

    private readonly IFileSystem _fileSystem;
    private readonly Dictionary<string, bool> _directoryExists = new(PathNormalizer.Comparer);
    private readonly Dictionary<string, IReadOnlyList<FileEntry>> _files = new(PathNormalizer.Comparer);
    private readonly List<Finding> _findings = [];

    /// <summary>Creates the context for one analysis.</summary>
    public PathContext(EnvironmentState state, ExpandedEnvironment expanded, IReadOnlyList<PathEntry> entries, IFileSystem fileSystem)
    {
        State = state;
        Expanded = expanded;
        Entries = entries;
        _fileSystem = fileSystem;
        PathExtensions = ParsePathExt(expanded.Variables.GetValueOrDefault(EnvNames.PathExt));
    }

    /// <summary>The stored variables being checked.</summary>
    public EnvironmentState State { get; }

    /// <summary>The environment a newly started program would get.</summary>
    public ExpandedEnvironment Expanded { get; }

    /// <summary>All Machine and User PATH entries in effective order.</summary>
    public IReadOnlyList<PathEntry> Entries { get; }

    /// <summary>Executable extensions from PATHEXT, in priority order, such as ".COM", ".EXE".</summary>
    public IReadOnlyList<string> PathExtensions { get; }

    /// <summary>Findings of the rules that ran before the current one.</summary>
    public IReadOnlyList<Finding> FindingsSoFar => _findings;

    /// <summary>The entries of one scope's PATH, in order.</summary>
    public IEnumerable<PathEntry> ForScope(EnvScope scope) => Entries.Where(e => e.Scope == scope);

    /// <summary>One entry by its position in its own scope's PATH.</summary>
    public PathEntry? Find(EnvScope scope, int scopeIndex) =>
        Entries.FirstOrDefault(e => e.Scope == scope && e.ScopeIndex == scopeIndex);

    /// <summary>Whether a folder exists, asked once per folder per analysis.</summary>
    public bool DirectoryExists(string directory)
    {
        var key = PathNormalizer.Normalize(directory);
        if (!_directoryExists.TryGetValue(key, out var exists))
        {
            exists = _fileSystem.DirectoryExists(directory);
            _directoryExists[key] = exists;
        }

        return exists;
    }

    /// <summary>The files in a folder, listed once per folder per analysis.</summary>
    public IReadOnlyList<FileEntry> GetFiles(string directory)
    {
        var key = PathNormalizer.Normalize(directory);
        if (!_files.TryGetValue(key, out var files))
        {
            files = _fileSystem.GetFiles(directory);
            _files[key] = files;
        }

        return files;
    }

    /// <summary>The entry is a real, checkable path and none of its folders exist.</summary>
    public bool IsDead(PathEntry entry) => entry.IsCheckable && entry.Directories.All(d => !DirectoryExists(d));

    internal void Add(IEnumerable<Finding> findings) => _findings.AddRange(findings);

    /// <summary>Splits the machine and user PATH into entries, each with its expanded form.</summary>
    public static IReadOnlyList<PathEntry> BuildEntries(EnvironmentState state, ExpandedEnvironment expanded)
    {
        var result = new List<PathEntry>();
        foreach (var scope in s_pathScopes)
        {
            var path = state.Find(scope, EnvNames.Path);
            if (path is null)
            {
                continue;
            }

            var variables = expanded.ContextFor(scope);
            var (parts, _) = PathList.Split(path.RawValue);
            for (var i = 0; i < parts.Count; i++)
            {
                var expansion = path.IsExpandable ? EnvExpander.Expand(parts[i], variables) : new ExpansionResult(parts[i], []);
                result.Add(new PathEntry(result.Count, scope, i, parts[i], expansion.Value, path.Kind, expansion.Unresolved));
            }
        }

        return result;
    }

    private static List<string> ParsePathExt(string? value) =>
        (string.IsNullOrWhiteSpace(value) ? EnvNames.DefaultPathExt : value)
            .Split(PathList.Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(e => e.StartsWith('.'))
            .Select(e => e.ToUpperInvariant())
            .Distinct()
            .ToList();
}
