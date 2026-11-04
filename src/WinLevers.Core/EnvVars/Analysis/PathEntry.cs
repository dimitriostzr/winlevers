namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>One semicolon-separated entry of the Machine or User PATH value.</summary>
/// <param name="Index">Position in the effective PATH (Machine entries first, then User entries).</param>
/// <param name="Scope">Whether it is in the machine or the user PATH.</param>
/// <param name="ScopeIndex">Position within its own scope's PATH value.</param>
/// <param name="Raw">The entry as stored.</param>
/// <param name="Expanded">The entry with %VAR% references replaced.</param>
/// <param name="Kind">The value kind of the PATH variable this entry came from.</param>
/// <param name="UnresolvedVariables">The %VAR% names in it that no variable answers to.</param>
public sealed record PathEntry(
    int Index,
    EnvScope Scope,
    int ScopeIndex,
    string Raw,
    string Expanded,
    EnvValueKind Kind,
    IReadOnlyList<string> UnresolvedVariables)
{
    /// <summary>Expanded, with slashes unified and trailing separators removed. Compare case-insensitively.</summary>
    public string Normalized { get; } = PathNormalizer.Normalize(Expanded);

    /// <summary>
    /// The folders this entry stands for. Usually one, but a %VAR% whose value contains semicolons expands to several.
    /// </summary>
    public IReadOnlyList<string> Directories { get; } =
        Expanded.Split(PathList.Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Nothing between two semicolons.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Raw);

    /// <summary>A %VAR% in the entry names a variable that does not exist.</summary>
    public bool HasUnresolvedVariables => UnresolvedVariables.Count > 0;

    /// <summary>The entry uses %VAR% syntax but its PATH is REG_SZ, so Windows uses the text literally.</summary>
    public bool HasLiteralReferences => Kind == EnvValueKind.String && Raw.Count(c => c == '%') >= 2;

    /// <summary>The entry has quotes in it, which Windows does not strip from PATH.</summary>
    public bool IsQuoted => Raw.Contains('"');

    /// <summary>Every folder is an absolute path such as C:\Tools or \\server\share\bin.</summary>
    public bool IsFullyQualified =>
        Directories.Count > 0 && Directories.All(d => WindowsPaths.IsFullyQualified(d.Trim('"')));

    /// <summary>Whether the folders can be looked up on disk at all.</summary>
    public bool IsCheckable =>
        !IsEmpty && !HasUnresolvedVariables && !HasLiteralReferences && !IsQuoted && IsFullyQualified;

    /// <summary>"#4 in the machine PATH".</summary>
    public string Location => $"#{ScopeIndex + 1} in the {Text.ScopeName(Scope)} PATH";

    /// <inheritdoc/>
    public override string ToString() => $"{Location}: {Raw}";
}
