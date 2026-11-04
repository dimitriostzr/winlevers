namespace WinLevers.Presentation.Settings;

/// <summary>How the left-most column shows the areas of the app.</summary>
public enum SidebarStyle
{
    /// <summary>Icons and labels while they fit the window's height; smaller, then icons alone, when they do not.</summary>
    Automatic,

    /// <summary>An icon over a label, roomy.</summary>
    IconsAndLabels,

    /// <summary>An icon over a label, tighter, so more areas fit a short screen.</summary>
    Compact,

    /// <summary>Icons alone in a narrow column; the name shows on hover.</summary>
    IconsOnly,
}

/// <summary>The sizes of each sidebar style, and which one Automatic picks.</summary>
public static class SidebarLayout
{
    /// <summary>The height one area takes in a style, its gap included, in pixels.</summary>
    public static double ItemHeight(SidebarStyle style) => style switch
    {
        SidebarStyle.Compact => 40,
        SidebarStyle.IconsOnly => 36,
        _ => 58,
    };

    /// <summary>The column's width in a style, in pixels.</summary>
    public static double ColumnWidth(SidebarStyle style) => style switch
    {
        SidebarStyle.Compact => 80,
        SidebarStyle.IconsOnly => 52,
        _ => 92,
    };

    /// <summary>The style to draw: the chosen one, or on Automatic the roomiest whose areas fit the height.</summary>
    /// <param name="chosen">The style picked in Settings.</param>
    /// <param name="height">The height the column has, in pixels; zero or less before the window is laid out.</param>
    /// <param name="items">How many areas, and buttons drawn like them, the column holds.</param>
    public static SidebarStyle Resolve(SidebarStyle chosen, double height, int items)
    {
        if (chosen != SidebarStyle.Automatic)
        {
            return chosen;
        }

        // Before the first layout there is nothing to measure against.
        if (height <= 0)
        {
            return SidebarStyle.IconsAndLabels;
        }

        foreach (var style in (SidebarStyle[])[SidebarStyle.IconsAndLabels, SidebarStyle.Compact])
        {
            if (items * ItemHeight(style) <= height)
            {
                return style;
            }
        }

        // Icons alone are the shortest; past that the column scrolls.
        return SidebarStyle.IconsOnly;
    }
}
