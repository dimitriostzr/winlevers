using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using WinLevers.App.Services;
using WinLevers.Presentation.SystemInfo;

namespace WinLevers.App.Controls;

/// <summary>A small line chart of the last minute: one or two series, a crosshair and a tooltip.</summary>
/// <remarks>
/// Lines are 2 px with round joins; a single series has a 10% wash beneath it.
/// Gridlines are hairlines at the bottom, middle and top of the scale. Two
/// series get a legend (a short line key and the name in text colour), so
/// identity never rests on colour alone. Hovering snaps a vertical hairline
/// to the nearest second and lists every series' value there.
/// </remarks>
public sealed partial class LineChart : Grid
{
    /// <summary>What to draw.</summary>
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(ChartData), typeof(LineChart), new PropertyMetadata(null, (d, _) => ((LineChart)d).Redraw()));

    private readonly Canvas _plot = new() { Background = new SolidColorBrush(Colors.Transparent) };
    private readonly StackPanel _legend = new() { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, 4) };
    private readonly Line _crosshair = new() { StrokeThickness = 1, Visibility = Visibility.Collapsed };
    private readonly Border _tip = new() { Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(4), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly StackPanel _tipText = new() { Spacing = 1 };
    private readonly List<Ellipse> _dots = [];
    private int _hover = -1;

    /// <summary>Creates the chart.</summary>
    public LineChart()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Children.Add(_legend);
        SetRow(_plot, 1);
        Children.Add(_plot);

        _tip.Child = _tipText;
        _plot.SizeChanged += (_, _) => Redraw();
        _plot.PointerMoved += OnPointerMoved;
        _plot.PointerExited += (_, _) => Hover(-1);
        ActualThemeChanged += (_, _) => Redraw();
    }

    /// <summary>What to draw.</summary>
    public ChartData? Data
    {
        get => (ChartData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    private static Brush SeriesBrush(int slot) => ThemeBrushes.Find(slot == 2 ? "ChartSeries2Brush" : "ChartSeries1Brush");

    private void Redraw()
    {
        _plot.Children.Clear();
        _dots.Clear();
        _legend.Children.Clear();

        var data = Data;
        var width = _plot.ActualWidth;
        var height = _plot.ActualHeight;

        if (data is null || width < 10 || height < 10 || data.Series.Count == 0)
        {
            return;
        }

        var grid = ThemeBrushes.Find("ChartGridBrush");

        foreach (var fraction in new[] { 0.0, 0.5, 1.0 })
        {
            var y = Math.Round(height - (fraction * (height - 1))) - 0.5;
            _plot.Children.Add(new Line { X1 = 0, X2 = width, Y1 = y, Y2 = y, Stroke = grid, StrokeThickness = 1 });
        }

        foreach (var series in data.Series)
        {
            var brush = SeriesBrush(series.Slot);
            var points = Points(series.Values, data.Max, width, height);

            if (points.Count == 0)
            {
                continue;
            }

            if (data.Series.Count == 1 && points.Count > 1)
            {
                var area = new Polygon { Fill = brush, Opacity = 0.1 };

                foreach (var point in points)
                {
                    area.Points.Add(point);
                }

                area.Points.Add(new Point(points[^1].X, height));
                area.Points.Add(new Point(points[0].X, height));
                _plot.Children.Add(area);
            }

            var line = new Polyline { Stroke = brush, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };

            foreach (var point in points)
            {
                line.Points.Add(point);
            }

            _plot.Children.Add(line);

            // The marker the crosshair moves, ringed in the surface colour.
            var dot = new Ellipse { Width = 9, Height = 9, Fill = brush, Stroke = ThemeBrushes.Find("CardBackgroundFillColorDefaultBrush"), StrokeThickness = 2, Visibility = Visibility.Collapsed };
            _dots.Add(dot);
            _plot.Children.Add(dot);

            if (data.Series.Count > 1)
            {
                var key = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
                key.Children.Add(new Rectangle { Width = 12, Height = 2, Fill = brush, VerticalAlignment = VerticalAlignment.Center, RadiusX = 1, RadiusY = 1 });
                key.Children.Add(new TextBlock { Text = series.Name, FontSize = 11, Foreground = ThemeBrushes.Find("TextFillColorSecondaryBrush") });
                _legend.Children.Add(key);
            }
        }

        _crosshair.Stroke = ThemeBrushes.Find("TextFillColorTertiaryBrush");
        _crosshair.Y1 = 0;
        _crosshair.Y2 = height;
        _plot.Children.Add(_crosshair);

        _tip.Background = ThemeBrushes.Find("SolidBackgroundFillColorBaseBrush");
        _tip.BorderBrush = ThemeBrushes.Find("CardStrokeColorDefaultBrush");
        _tip.BorderThickness = new Thickness(1);
        _plot.Children.Add(_tip);

        if (_hover >= 0)
        {
            Hover(_hover);
        }
    }

    // The newest value sits at the right edge; a part-filled minute grows in
    // from there rather than stretching across the width.
    private static List<Point> Points(IReadOnlyList<double> values, double max, double width, double height)
    {
        var step = width / Math.Max(1, LiveLoad.Window - 1);
        var offset = LiveLoad.Window - values.Count;
        var top = max <= 0 ? 1 : max;

        return [.. values.Select((v, i) => new Point((offset + i) * step, height - 1 - (Math.Clamp(v / top, 0, 1) * (height - 2))))];
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var data = Data;

        if (data is null || data.Series.Count == 0)
        {
            return;
        }

        var x = e.GetCurrentPoint(_plot).Position.X;
        var step = _plot.ActualWidth / Math.Max(1, LiveLoad.Window - 1);
        var count = data.Series[0].Values.Count;
        var index = (int)Math.Round(x / step) - (LiveLoad.Window - count);

        Hover(index >= 0 && index < count ? index : -1);
    }

    private void Hover(int index)
    {
        _hover = index;
        var data = Data;

        if (data is null || index < 0)
        {
            _crosshair.Visibility = _tip.Visibility = Visibility.Collapsed;

            foreach (var dot in _dots)
            {
                dot.Visibility = Visibility.Collapsed;
            }

            return;
        }

        var width = _plot.ActualWidth;
        var height = _plot.ActualHeight;
        var count = data.Series[0].Values.Count;
        var x = (LiveLoad.Window - count + index) * (width / Math.Max(1, LiveLoad.Window - 1));

        _crosshair.X1 = _crosshair.X2 = Math.Round(x) + 0.5;
        _crosshair.Visibility = Visibility.Visible;

        _tipText.Children.Clear();
        var ago = (count - 1 - index) * data.SecondsPerPoint;
        _tipText.Children.Add(new TextBlock { Text = ago == 0 ? "Now" : $"{ago} s ago", FontSize = 11, Foreground = ThemeBrushes.Find("TextFillColorSecondaryBrush") });

        for (var i = 0; i < data.Series.Count; i++)
        {
            var series = data.Series[i];

            if (index >= series.Values.Count)
            {
                continue;
            }

            var point = Points(series.Values, data.Max, width, height)[index];
            var dot = _dots[i];
            Canvas.SetLeft(dot, point.X - (dot.Width / 2));
            Canvas.SetTop(dot, point.Y - (dot.Height / 2));
            dot.Visibility = Visibility.Visible;

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new Rectangle { Width = 10, Height = 2, Fill = SeriesBrush(series.Slot), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = $"{series.Name}  {data.Format(series.Values[index])}", FontSize = 12 });
            _tipText.Children.Add(row);
        }

        _tip.Visibility = Visibility.Visible;
        _tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        // Beside the crosshair, on whichever side has room.
        var left = x + 10 + _tip.DesiredSize.Width > width ? x - 10 - _tip.DesiredSize.Width : x + 10;
        Canvas.SetLeft(_tip, Math.Max(0, left));
        Canvas.SetTop(_tip, 0);
    }
}
