using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace WinLevers.App.Services;

/// <summary>Shades every second row of a list, following the "Shade every second row" setting.</summary>
/// <remarks>
/// Attached in XAML with <c>services:RowShading.IsEnabled="True"</c>, so a
/// table gets it without its view model knowing about rows' positions. The
/// shade is set as each row's container is filled, which is also when a
/// filter or a refresh moves rows about; turning the setting on or off
/// re-shades every list on screen at once.
/// </remarks>
public static class RowShading
{
    /// <summary>Whether a list takes part.</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(RowShading), new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly List<WeakReference<ListViewBase>> Lists = [];
    private static readonly SolidColorBrush Clear = new(Microsoft.UI.Colors.Transparent);

    /// <summary>The setting: whether every second row is shaded.</summary>
    public static bool Shade { get; set; } = true;

    /// <summary>Reads the attached value.</summary>
    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    /// <summary>Sets the attached value.</summary>
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>Re-shades every list after the setting changes.</summary>
    public static void Refresh()
    {
        Lists.RemoveAll(w => !w.TryGetTarget(out _));

        foreach (var weak in Lists)
        {
            if (!weak.TryGetTarget(out var list))
            {
                continue;
            }

            for (var i = 0; i < list.Items.Count; i++)
            {
                if (list.ContainerFromIndex(i) is SelectorItem item)
                {
                    Apply(item, i);
                }
            }
        }
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ListViewBase list && e.NewValue is true)
        {
            list.ContainerContentChanging += OnContainerContentChanging;
            list.ActualThemeChanged += OnThemeChanged;
            Lists.Add(new WeakReference<ListViewBase>(list));
        }
    }

    // A converter picks a cell's colour when its row is drawn, and a row
    // drawn in one theme would keep that theme's colours in the other: dark
    // text on a dark window. The rows are drawn again instead, shade and all.
    private static void OnThemeChanged(FrameworkElement sender, object args)
    {
        if (sender is ListViewBase { ItemsSource: { } source } list)
        {
            list.ItemsSource = null;
            list.ItemsSource = source;
        }
    }

    private static void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue)
        {
            Apply(args.ItemContainer, args.ItemIndex);
        }
    }

    // In the Windows App SDK's row template the presenter draws only the
    // hover, pressed and selected backplates; the row's own Background is
    // not painted at all. So the shade goes on the row's content instead,
    // after the row's padding has been moved inside that content once, so
    // that the shade reaches the row's edges as a background would.
    private static void Apply(SelectorItem item, int index)
    {
        var brush = Shade && index % 2 == 1 ? ThemeBrushes.Find("RowAlternateBrush") : Clear;

        switch (item.ContentTemplateRoot)
        {
            case Panel panel:
                TakePadding(item, panel);
                panel.Background = brush;
                break;

            case Border border:
                TakePadding(item, border);
                border.Background = brush;
                break;
        }
    }

    private static void TakePadding(SelectorItem item, FrameworkElement root)
    {
        var padding = item.Padding;

        if (padding == default)
        {
            return;
        }

        var minHeight = item.MinHeight;
        item.Padding = default;
        item.MinHeight = 0;

        switch (root)
        {
            case Grid grid:
                grid.Padding = Add(grid.Padding, padding);
                break;
            case StackPanel stack:
                stack.Padding = Add(stack.Padding, padding);
                break;
            case Border border:
                border.Padding = Add(border.Padding, padding);
                break;
        }

        // The row's height came from its padding and minimum; the content
        // now carries both.
        root.MinHeight = Math.Max(root.MinHeight, double.IsNaN(minHeight) ? 0 : minHeight);
    }

    private static Thickness Add(Thickness a, Thickness b) => new(a.Left + b.Left, a.Top + b.Top, a.Right + b.Right, a.Bottom + b.Bottom);
}
