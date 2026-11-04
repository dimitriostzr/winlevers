using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Updates;

namespace WinLevers.App.Views;

/// <summary>The update log page. Reads only.</summary>
public sealed partial class UpdateLogView : UserControl
{
    /// <summary>Creates the page.</summary>
    public UpdateLogView()
    {
        ViewModel = App.GetService<UpdateLogViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public UpdateLogViewModel ViewModel { get; }
}
