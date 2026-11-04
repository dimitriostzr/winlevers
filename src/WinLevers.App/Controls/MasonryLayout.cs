using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace WinLevers.App.Controls;

/// <summary>Cards in as many columns as fit, each placed under the shortest column so none is stretched to its neighbour's height.</summary>
/// <remarks>
/// UniformGridLayout gives every item the tallest item's height, which left
/// the System page's short cards half empty. A dozen cards need no
/// virtualizing, so this measures them all.
/// </remarks>
public sealed partial class MasonryLayout : NonVirtualizingLayout
{
    /// <summary>The narrowest a column may be; fewer columns are used before going under it.</summary>
    public double MinColumnWidth { get; set; } = 420;

    /// <summary>The gap between columns and between cards.</summary>
    public double Spacing { get; set; } = 12;

    /// <inheritdoc/>
    protected override Size MeasureOverride(NonVirtualizingLayoutContext context, Size availableSize)
    {
        var (columns, width) = Columns(availableSize.Width);
        var heights = new double[columns];

        foreach (var child in context.Children)
        {
            child.Measure(new Size(width, double.PositiveInfinity));
            var shortest = Shortest(heights);
            heights[shortest] += child.DesiredSize.Height + Spacing;
        }

        var tallest = heights.Length == 0 ? 0 : Math.Max(0, heights.Max() - Spacing);
        return new Size(double.IsInfinity(availableSize.Width) ? (width * columns) + (Spacing * (columns - 1)) : availableSize.Width, tallest);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(NonVirtualizingLayoutContext context, Size finalSize)
    {
        var (columns, width) = Columns(finalSize.Width);
        var heights = new double[columns];

        foreach (var child in context.Children)
        {
            var shortest = Shortest(heights);
            child.Arrange(new Rect(shortest * (width + Spacing), heights[shortest], width, child.DesiredSize.Height));
            heights[shortest] += child.DesiredSize.Height + Spacing;
        }

        return finalSize;
    }

    private (int Columns, double Width) Columns(double available)
    {
        if (double.IsInfinity(available) || available <= 0)
        {
            return (1, MinColumnWidth);
        }

        var columns = Math.Max(1, (int)((available + Spacing) / (MinColumnWidth + Spacing)));
        return (columns, (available - (Spacing * (columns - 1))) / columns);
    }

    private static int Shortest(double[] heights)
    {
        var index = 0;

        for (var i = 1; i < heights.Length; i++)
        {
            if (heights[i] < heights[index] - 0.5)
            {
                index = i;
            }
        }

        return index;
    }
}
