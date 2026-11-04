namespace WinLevers.Core.EnvVars;

/// <summary>Windows path rules, answered the same on whatever system the engine runs on.</summary>
/// <remarks>
/// <see cref="Path.IsPathFullyQualified(string)"/> and
/// <see cref="Path.GetPathRoot(string)"/> follow the host. On the development
/// Mac they call <c>C:\Tools</c> relative and give it no root, which would
/// make every PATH entry look unusable to the health check there. PATH is
/// always a Windows value, so it is judged by Windows rules everywhere.
/// </remarks>
public static class WindowsPaths
{
    /// <summary>Whether a path is absolute: <c>C:\…</c>, or a UNC path such as <c>\\server\share</c>.</summary>
    public static bool IsFullyQualified(string path) =>
        (path.Length >= 3 && IsDriveLetter(path) && IsSeparator(path[2]))
        || (path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]));

    /// <summary>The drive or share a path is on, such as <c>D:\</c> or <c>\\server\share\</c>; null if it has none.</summary>
    public static string? Root(string path)
    {
        if (path.Length >= 2 && IsDriveLetter(path))
        {
            return path.Length >= 3 && IsSeparator(path[2]) ? $"{char.ToUpperInvariant(path[0])}:\\" : $"{char.ToUpperInvariant(path[0])}:";
        }

        if (path.Length < 3 || !IsSeparator(path[0]) || !IsSeparator(path[1]))
        {
            return null;
        }

        // \\server\share\ : the server and the share are both part of the root.
        var parts = path[2..].Split(['\\', '/'], 3);

        return parts.Length >= 2 && parts[0].Length > 0 && parts[1].Length > 0
            ? $@"\\{parts[0]}\{parts[1]}\"
            : null;
    }

    private static bool IsDriveLetter(string path) => char.IsAsciiLetter(path[0]) && path[1] == ':';

    private static bool IsSeparator(char c) => c is '\\' or '/';
}
