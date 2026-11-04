namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>Turns PATH folders into keys that compare the way Windows resolves them.</summary>
public static class PathNormalizer
{
    /// <summary>Folder names are case-insensitive on Windows.</summary>
    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// A comparison key for a folder: trimmed, forward slashes turned into backslashes, trailing slashes removed.
    /// Compare results with <see cref="Comparer"/>.
    /// </summary>
    public static string Normalize(string path)
    {
        var p = path.Trim().Replace('/', '\\');
        var trimmed = p.TrimEnd('\\');
        return trimmed.Length == 0 ? p : trimmed;
    }
}
