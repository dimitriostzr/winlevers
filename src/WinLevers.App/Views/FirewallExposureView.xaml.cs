using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Network;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Views;

/// <summary>The Firewall overview: which servers can be reached, who reaches the internet, who is connected. Reads only.</summary>
public sealed partial class FirewallExposureView : UserControl
{
    /// <summary>Creates the page.</summary>
    public FirewallExposureView()
    {
        ViewModel = App.GetService<ExposureViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public ExposureViewModel ViewModel { get; }

    /// <summary>Reads the first time the page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    /// <summary>The headline's look: a warning when something can be reached.</summary>
    public InfoBarSeverity Severity(bool warning) => warning ? InfoBarSeverity.Warning : InfoBarSeverity.Success;

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private void OpenConnections_Click(object sender, RoutedEventArgs e) =>
        App.GetService<ShellViewModel>().Show(LensKind.FirewallConnections);
}
