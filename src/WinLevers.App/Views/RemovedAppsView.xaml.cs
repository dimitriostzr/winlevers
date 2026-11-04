using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Programs;

namespace WinLevers.App.Views;

/// <summary>The Removed page: every app WinLevers uninstalled.</summary>
public sealed partial class RemovedAppsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public RemovedAppsView()
    {
        ViewModel = App.GetService<RemovedAppsViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public RemovedAppsViewModel ViewModel { get; }
}
