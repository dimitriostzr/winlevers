using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Network;

namespace WinLevers.App.Views;

/// <summary>The Networks page.</summary>
public sealed partial class KnownNetworksView : UserControl
{
    /// <summary>Creates the page.</summary>
    public KnownNetworksView()
    {
        ViewModel = App.GetService<KnownNetworksViewModel>();
        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public KnownNetworksViewModel ViewModel { get; }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    // Through the preview like any change; the firewall reads the category
    // too, so it is read again afterwards.
    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.Plan());

        if (result is null)
        {
            return;
        }

        await ViewModel.RefreshAsync();
        _ = App.GetService<WinLevers.Presentation.Firewall.FirewallViewModel>().RefreshAsync();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
