using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace WinLevers.App.Controls;

/// <summary>The tick box at the head of a table's tick column: ticked when every row is, empty when none is, a dash in between.</summary>
/// <remarks>
/// It reads and writes the rows' own tick property, named by <see cref="Path"/>,
/// so the pages' counts and buttons react exactly as they do to a single
/// row's box. It acts on <see cref="Items"/> only, the rows the filters leave
/// showing, never on rows the user cannot see. Rows whose
/// <see cref="EligiblePath"/> property is false, such as a held update, are
/// left alone and do not count.
/// </remarks>
public sealed partial class SelectAllCheckBox : CheckBox
{
    /// <summary>The rows shown under it.</summary>
    public static readonly DependencyProperty ItemsProperty =
        DependencyProperty.Register(nameof(Items), typeof(object), typeof(SelectAllCheckBox), new PropertyMetadata(null, (d, e) => ((SelectAllCheckBox)d).Watch(e.NewValue as IEnumerable)));

    private readonly List<INotifyPropertyChanged> _watched = [];
    private INotifyCollectionChanged? _collection;

    /// <summary>Creates the box.</summary>
    public SelectAllCheckBox()
    {
        MinWidth = 0;
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, "Select all");
        ToolTipService.SetToolTip(this, "Tick or clear every row shown");
        Unloaded += (_, _) => Watch(null);
        Loaded += (_, _) => Watch(Items as IEnumerable);
    }

    /// <summary>The rows shown under it.</summary>
    public object? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>The name of the rows' tick property.</summary>
    public string Path { get; set; } = "IsSelected";

    /// <summary>The name of a property that must be true for a row to be ticked, or empty for every row.</summary>
    public string EligiblePath { get; set; } = string.Empty;

    /// <summary>Ticks every eligible row, or clears them when they are all ticked already.</summary>
    protected override void OnToggle()
    {
        var rows = Eligible().ToList();
        var tick = rows.Any(r => !Ticked(r));

        foreach (var row in rows)
        {
            row.GetType().GetProperty(Path)?.SetValue(row, tick);
        }

        Refresh();
    }

    private void Watch(IEnumerable? items)
    {
        if (_collection is not null)
        {
            _collection.CollectionChanged -= OnCollectionChanged;
            _collection = null;
        }

        Unwatch();

        if (items is null)
        {
            return;
        }

        if (items is INotifyCollectionChanged collection)
        {
            _collection = collection;
            collection.CollectionChanged += OnCollectionChanged;
        }

        WatchRows();
        Refresh();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Filters rebuild the rows wholesale; watching them afresh is simpler
        // than tracking each add and remove, and a table has hundreds at most.
        Unwatch();
        WatchRows();
        Refresh();
    }

    private void WatchRows()
    {
        foreach (var row in (Items as IEnumerable)?.OfType<INotifyPropertyChanged>() ?? [])
        {
            row.PropertyChanged += OnRowChanged;
            _watched.Add(row);
        }
    }

    private void Unwatch()
    {
        foreach (var row in _watched)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        _watched.Clear();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == Path || (EligiblePath.Length > 0 && e.PropertyName == EligiblePath))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var rows = Eligible().ToList();
        var ticked = rows.Count(Ticked);

        IsChecked = rows.Count > 0 && ticked == rows.Count ? true : ticked == 0 ? false : null;
    }

    private IEnumerable<object> Eligible() =>
        ((Items as IEnumerable)?.Cast<object>() ?? []).Where(r => EligiblePath.Length == 0 || Read(r, EligiblePath));

    private bool Ticked(object row) => Read(row, Path);

    private static bool Read(object row, string property) =>
        row.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(row) is true;
}
