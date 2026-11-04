using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;

namespace WinLevers.App.Controls;

/// <summary>Grey placeholder rows shown in place of a list while it is read.</summary>
/// <remarks>
/// Placed in the same grid cell as the list it stands in for, after it. While
/// <see cref="IsActive"/> is on it hides everything else in that cell (the
/// list, an empty-list message) and shows rows shaped like a table's: a tick
/// box, a name over a detail line, and a few short cells. The rows pulse in a
/// wave, or stay still when Windows' animation effects are off.
/// A read that finishes within a moment shows no skeleton at all, and one
/// that is shown stays long enough not to flash.
/// </remarks>
public sealed partial class SkeletonList : UserControl
{
    /// <summary>Whether the list is being read.</summary>
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(SkeletonList), new PropertyMetadata(false, (d, _) => ((SkeletonList)d).ActiveChanged()));

    /// <summary>Whether the rows start with a tick box, as tick tables do.</summary>
    public static readonly DependencyProperty HasCheckBoxProperty = DependencyProperty.Register(
        nameof(HasCheckBox), typeof(bool), typeof(SkeletonList), new PropertyMetadata(false, (d, _) => ((SkeletonList)d).Build()));

    /// <summary>How many short cells follow the name, 0 to 4.</summary>
    public static readonly DependencyProperty CellsProperty = DependencyProperty.Register(
        nameof(Cells), typeof(int), typeof(SkeletonList), new PropertyMetadata(3, (d, _) => ((SkeletonList)d).Build()));

    // Long enough that a quick re-read never flashes grey rows; short enough
    // that a slow one shows them before the wait is noticed.
    private static readonly TimeSpan ShowAfter = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ShowAtLeast = TimeSpan.FromMilliseconds(450);

    private const int RowCount = 14;

    // Fixed so the rows look the same at every read, varied so they read as
    // a list of different names rather than a stripe pattern.
    private static readonly double[] TitleWidths = [0.62, 0.45, 0.74, 0.52, 0.68, 0.40, 0.58, 0.71, 0.48, 0.65, 0.55, 0.43, 0.69, 0.50];
    private static readonly double[] DetailWidths = [0.38, 0.30, 0.46, 0.34, 0.27, 0.42, 0.31, 0.44, 0.36, 0.29, 0.40, 0.33, 0.37, 0.45];

    private readonly StackPanel _rows = new();
    private readonly List<Storyboard> _pulses = [];
    private readonly Dictionary<UIElement, (double Opacity, bool HitTest)> _hidden = [];
    private readonly DispatcherTimer _showTimer = new() { Interval = ShowAfter };
    private readonly DispatcherTimer _hideTimer = new();
    private DateTimeOffset _shownAt;
    private bool _shown;

    /// <summary>Creates the placeholder, hidden until <see cref="IsActive"/> turns on.</summary>
    public SkeletonList()
    {
        Content = _rows;
        Visibility = Visibility.Collapsed;
        IsHitTestVisible = false;

        // Said once, politely, so a screen reader hears that the list is
        // coming rather than fourteen unnamed shapes.
        AutomationProperties.SetName(this, "Loading");
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);

        _showTimer.Tick += (_, _) =>
        {
            _showTimer.Stop();
            Show();
        };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Hide();
        };

        Unloaded += (_, _) =>
        {
            _showTimer.Stop();
            _hideTimer.Stop();
            Hide();
        };

        Build();
    }

    /// <summary>Whether the list is being read.</summary>
    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>Whether the rows start with a tick box.</summary>
    public bool HasCheckBox
    {
        get => (bool)GetValue(HasCheckBoxProperty);
        set => SetValue(HasCheckBoxProperty, value);
    }

    /// <summary>How many short cells follow the name, 0 to 4.</summary>
    public int Cells
    {
        get => (int)GetValue(CellsProperty);
        set => SetValue(CellsProperty, value);
    }

    private void ActiveChanged()
    {
        if (IsActive)
        {
            _hideTimer.Stop();

            if (!_shown)
            {
                _showTimer.Start();
            }

            return;
        }

        _showTimer.Stop();

        if (!_shown)
        {
            return;
        }

        // Shown only a moment ago: stay a little longer, so the rows do not
        // blink in and straight out.
        var left = ShowAtLeast - (DateTimeOffset.UtcNow - _shownAt);

        if (left > TimeSpan.Zero)
        {
            _hideTimer.Interval = left;
            _hideTimer.Start();
        }
        else
        {
            Hide();
        }
    }

    private void Show()
    {
        if (_shown)
        {
            return;
        }

        _shown = true;
        _shownAt = DateTimeOffset.UtcNow;
        HideSiblings();
        Visibility = Visibility.Visible;

        if (Animate)
        {
            foreach (var pulse in _pulses)
            {
                pulse.Begin();
            }
        }
    }

    private void Hide()
    {
        if (!_shown)
        {
            return;
        }

        _shown = false;

        foreach (var pulse in _pulses)
        {
            pulse.Stop();
        }

        Visibility = Visibility.Collapsed;
        RestoreSiblings();
    }

    // Everything else in this cell of the parent grid is what the rows stand
    // in for. Faded rather than collapsed, so the list keeps its place and
    // nothing bound to its visibility is overwritten.
    private void HideSiblings()
    {
        if (Parent is not Panel panel)
        {
            return;
        }

        var row = Grid.GetRow(this);
        var column = Grid.GetColumn(this);

        foreach (var child in panel.Children)
        {
            if (child == this || child is not FrameworkElement element
                || Grid.GetRow(element) != row || Grid.GetColumn(element) != column)
            {
                continue;
            }

            _hidden[element] = (element.Opacity, element.IsHitTestVisible);
            element.Opacity = 0;
            element.IsHitTestVisible = false;
        }
    }

    private void RestoreSiblings()
    {
        foreach (var (element, (opacity, hitTest)) in _hidden)
        {
            element.Opacity = opacity;
            element.IsHitTestVisible = hitTest;
        }

        _hidden.Clear();
    }

    private void Build()
    {
        foreach (var pulse in _pulses)
        {
            pulse.Stop();
        }

        _pulses.Clear();
        _rows.Children.Clear();

        var cells = Math.Clamp(Cells, 0, 4);

        for (var i = 0; i < RowCount; i++)
        {
            var row = Row(i, cells);
            _rows.Children.Add(row);
            _pulses.Add(Pulse(row, i));
        }

        if (_shown && Animate)
        {
            foreach (var pulse in _pulses)
            {
                pulse.Begin();
            }
        }
    }

    // One row laid out like the tables: the same padding as a list item,
    // a name over its detail, then the short cells.
    private Grid Row(int index, int cells)
    {
        var grid = new Grid { ColumnSpacing = 10, Padding = new Thickness(12, 9, 28, 9) };
        var column = 0;

        if (HasCheckBox)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            grid.Children.Add(Bar(18, 18, Strong, 3, HorizontalAlignment.Left));
            column++;
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.4, GridUnitType.Star) });

        var name = new StackPanel { Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(Fraction(TitleWidths[index], 11, Strong));
        name.Children.Add(Fraction(DetailWidths[index], 9, Faint));
        Grid.SetColumn(name, column++);
        grid.Children.Add(name);

        for (var c = 0; c < cells; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Each cell a little shorter or longer than its neighbours.
            var cell = Fraction(0.45 + (((index * 3) + (c * 5)) % 5 * 0.1), 10, Faint);
            Grid.SetColumn(cell, column++);
            grid.Children.Add(cell);
        }

        return grid;
    }

    // A bar that is a fraction of its column's width, whatever that width is.
    private static Grid Fraction(double fraction, double height, Brush fill)
    {
        var host = new Grid { VerticalAlignment = VerticalAlignment.Center };
        host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
        host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction, GridUnitType.Star) });
        host.Children.Add(Bar(double.NaN, height, fill, height / 2, HorizontalAlignment.Stretch));
        return host;
    }

    private static Rectangle Bar(double width, double height, Brush fill, double radius, HorizontalAlignment alignment) => new()
    {
        Width = width,
        Height = height,
        Fill = fill,
        RadiusX = radius,
        RadiusY = radius,
        HorizontalAlignment = alignment,
        VerticalAlignment = VerticalAlignment.Center,
    };

    // The rows dim and brighten in turn, top to bottom, so the wave reads as
    // progress rather than a blinking block.
    private static Storyboard Pulse(UIElement row, int index)
    {
        var fade = new DoubleAnimation
        {
            From = 1,
            To = 0.35,
            Duration = TimeSpan.FromMilliseconds(800),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = TimeSpan.FromMilliseconds(index * 70),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };

        Storyboard.SetTarget(fade, row);
        Storyboard.SetTargetProperty(fade, nameof(Opacity));

        var board = new Storyboard();
        board.Children.Add(fade);
        return board;
    }

    // Windows' "Animation effects" setting, read each time the rows show so
    // a change there applies at the next read.
    private static bool Animate => new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled;

    // Grey at partial alpha, like the row hover colour, so the same bars
    // read on the light and the dark surface without following the theme.
    private static Brush Strong { get; } = Resource("SkeletonStrongBrush");

    private static Brush Faint { get; } = Resource("SkeletonFaintBrush");

    private static Brush Resource(string key) =>
        Application.Current.Resources.TryGetValue(key, out var brush) && brush is Brush found
            ? found
            : new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x40, 0x80, 0x80, 0x80));
}
