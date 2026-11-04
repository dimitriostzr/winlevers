using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Defender;

namespace WinLevers.App.Views;

/// <summary>The Defender detections: the history, and what it adds up to.</summary>
public sealed partial class DefenderDetectionsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public DefenderDetectionsView()
    {
        ViewModel = App.GetService<DefenderViewModel>();
        InitializeComponent();
    }

    /// <summary>The area's state, shared by its three pages.</summary>
    public DefenderViewModel ViewModel { get; }
}
