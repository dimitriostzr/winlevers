namespace WinLevers.Core.EnvVars;

/// <summary>Whether a line of a diff is kept, removed or added.</summary>
public enum DiffKind
{
    /// <summary>In both lists.</summary>
    Same,

    /// <summary>Only in the list before.</summary>
    Removed,

    /// <summary>Only in the list after.</summary>
    Added,
}

/// <summary>One line of a diff.</summary>
/// <param name="Kind">Kept, removed or added.</param>
/// <param name="Text">The line.</param>
public sealed record DiffLine(DiffKind Kind, string Text);

/// <summary>Line diff of two lists (longest common subsequence). A moved item shows as removed and added.</summary>
public static class ListDiff
{
    /// <summary>The lines that turn <paramref name="before"/> into <paramref name="after"/>, in order.</summary>
    public static IReadOnlyList<DiffLine> Compute(IReadOnlyList<string> before, IReadOnlyList<string> after, StringComparer? comparer = null)
    {
        comparer ??= StringComparer.Ordinal;
        var n = before.Count;
        var m = after.Count;
        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = comparer.Equals(before[i], after[j]) ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var result = new List<DiffLine>(n + m);
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (comparer.Equals(before[x], after[y]))
            {
                result.Add(new DiffLine(DiffKind.Same, after[y]));
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                result.Add(new DiffLine(DiffKind.Removed, before[x++]));
            }
            else
            {
                result.Add(new DiffLine(DiffKind.Added, after[y++]));
            }
        }

        while (x < n)
        {
            result.Add(new DiffLine(DiffKind.Removed, before[x++]));
        }

        while (y < m)
        {
            result.Add(new DiffLine(DiffKind.Added, after[y++]));
        }

        return result;
    }
}
