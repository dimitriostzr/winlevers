using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Defender;

namespace WinLevers.App.Views;

/// <summary>Defender's own event log, read into words.</summary>
public sealed partial class DefenderEventsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public DefenderEventsView()
    {
        ViewModel = App.GetService<DefenderViewModel>();
        InitializeComponent();
    }

    /// <summary>The area's state, shared by its three pages.</summary>
    public DefenderViewModel ViewModel { get; }
}
