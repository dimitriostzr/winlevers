using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace WinLevers.App.Controls;

/// <summary>A thin strip between two columns that the user drags to resize the one before it.</summary>
/// <remarks>
/// WinUI 3 ships no splitter, and the toolkit's would be a package for one
/// strip. This captures the pointer on press, reports how far it moved, and
/// shows the left-right resize cursor, which only a subclass can set.
/// </remarks>
public sealed partial class SplitterHandle : Grid
{
    private double _startX;
    private bool _dragging;

    /// <summary>Creates the strip.</summary>
    public SplitterHandle()
    {
        Width = 6;
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);

        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCaptureLost += (_, _) => Finish();
    }

    /// <summary>Raised while dragging, with how far the pointer has moved since the drag began.</summary>
    public event EventHandler<double>? Dragged;

    /// <summary>Raised when a drag ends, so the new width can be saved.</summary>
    public event EventHandler? DragFinished;

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        _startX = e.GetCurrentPoint(null).Position.X;
        _dragging = CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragging)
        {
            Dragged?.Invoke(this, e.GetCurrentPoint(null).Position.X - _startX);
            e.Handled = true;
        }
    }

    private void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        ReleasePointerCapture(e.Pointer);
        Finish();
        e.Handled = true;
    }

    private void Finish()
    {
        if (_dragging)
        {
            _dragging = false;
            DragFinished?.Invoke(this, EventArgs.Empty);
        }
    }
}
