using System.Collections.Specialized;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WinLevers.App.Services;
using WinLevers.Presentation.Logs;

namespace WinLevers.App.Controls;

/// <summary>A row of thin bars, one per slice of time, each with its count in a tooltip.</summary>
/// <remarks>
/// One series in one colour, so no legend: the caption above names it. Bars
/// have a two-pixel gap between them and rounded tops, sit on a common
/// baseline, and an empty slice draws nothing. Hovering a bar says what it
/// counts, which is also what a screen reader is given.
/// </remarks>
public sealed partial class BarChart : Grid
{
    /// <summary>The bars, oldest first.</summary>
    public static readonly DependencyProperty BarsProperty = DependencyProperty.Register(
        nameof(Bars), typeof(IEnumerable<BarItem>), typeof(BarChart), new PropertyMetadata(null, (d, e) => ((BarChart)d).OnBarsChanged(e)));

    /// <summary>Creates the chart.</summary>
    public BarChart()
    {
        Height = 110;
        SizeChanged += (_, _) => Rebuild();
    }

    /// <summary>The bars, oldest first.</summary>
    public IEnumerable<BarItem>? Bars
    {
        get => (IEnumerable<BarItem>?)GetValue(BarsProperty);
        set => SetValue(BarsProperty, value);
    }

    private void OnBarsChanged(DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is INotifyCollectionChanged old)
        {
            old.CollectionChanged -= OnCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged next)
        {
            next.CollectionChanged += OnCollectionChanged;
        }

        Rebuild();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        Children.Clear();
        ColumnDefinitions.Clear();

        var bars = Bars?.ToList() ?? [];

        if (bars.Count == 0)
        {
            return;
        }

        var fill = ThemeBrushes.Find("StateNeutralBrush");
        var height = Math.Max(1, Height);

        for (var i = 0; i < bars.Count; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var bar = bars[i];

            // The whole column takes the pointer, so a short bar is as easy to
            // hover as a tall one.
            var target = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            ToolTipService.SetToolTip(target, bar.Tooltip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(target, bar.Tooltip);

            if (bar.Fraction > 0)
            {
                target.Children.Add(new Border
                {
                    Background = fill,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Height = Math.Max(2, bar.Fraction * height),
                    Margin = new Thickness(1, 0, 1, 0),
                    CornerRadius = new CornerRadius(3, 3, 0, 0),
                });
            }

            SetColumn(target, i);
            Children.Add(target);
        }
    }
}
