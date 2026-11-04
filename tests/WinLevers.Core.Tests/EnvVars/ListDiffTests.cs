using Xunit;
using WinLevers.Core.EnvVars;

namespace WinLevers.Core.Tests.EnvVars;

public class ListDiffTests
{
    private static string Render(IReadOnlyList<DiffLine> lines) =>
        string.Join(" ", lines.Select(l => (l.Kind switch { DiffKind.Added => "+", DiffKind.Removed => "-", _ => "" }) + l.Text));

    [Fact]
    public void Shows_removed_and_added_items_in_place()
    {
        var diff = ListDiff.Compute(["a", "b", "c"], ["a", "c", "d"]);

        Assert.Equal("a -b c +d", Render(diff));
    }

    [Fact]
    public void Moved_item_is_removed_and_added()
    {
        var diff = ListDiff.Compute(["a", "b", "c"], ["c", "a", "b"]);

        Assert.Equal("+c a b -c", Render(diff));
    }

    [Fact]
    public void Comparer_is_respected()
    {
        var diff = ListDiff.Compute(["C:\\A"], ["c:\\a"], StringComparer.OrdinalIgnoreCase);

        Assert.Equal(DiffKind.Same, Assert.Single(diff).Kind);
    }
}
