namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>Small helpers for writing findings in plain English.</summary>
internal static class Text
{
    public static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    public static string ScopeName(EnvScope scope) => scope switch
    {
        EnvScope.Machine => "machine",
        EnvScope.User => "user",
        _ => scope.ToString().ToLowerInvariant(),
    };

    /// <summary>"a, b, c and 2 more".</summary>
    public static string List(IReadOnlyList<string> items, int max = 4)
    {
        if (items.Count <= max)
        {
            return items.Count <= 1
                ? string.Concat(items)
                : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
        }

        return string.Join(", ", items.Take(max)) + $" and {items.Count - max} more";
    }
}
