namespace WinLevers.Core.EnvVars;

/// <summary>Splits and joins semicolon-separated list values such as PATH.</summary>
public static class PathList
{
    /// <summary>What separates the entries of a list variable.</summary>
    public const char Separator = ';';

    /// <summary>
    /// Splits a raw list value. A single trailing separator is very common and harmless, so it is not reported
    /// as an empty entry; it is remembered so <see cref="Join"/> can write the value back the same way.
    /// </summary>
    public static (List<string> Parts, bool TrailingSeparator) Split(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return ([], false);
        }

        var parts = raw.Split(Separator).ToList();
        var trailing = parts.Count > 1 && parts[^1].Length == 0;
        if (trailing)
        {
            parts.RemoveAt(parts.Count - 1);
        }

        return (parts, trailing);
    }

    /// <summary>Joins entries back into one value, with the trailing separator if the original had one.</summary>
    public static string Join(IEnumerable<string> parts, bool trailingSeparator = false)
    {
        var joined = string.Join(Separator, parts);
        return trailingSeparator && joined.Length > 0 ? joined + Separator : joined;
    }
}
