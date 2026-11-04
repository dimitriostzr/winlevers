using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Firewall;

namespace WinLevers.App.Views;

/// <summary>The firewall rules page: switch rules off and on through the preview.</summary>
public sealed partial class FirewallRulesView : UserControl
{
    /// <summary>Creates the page.</summary>
    public FirewallRulesView()
    {
        ViewModel = App.GetService<FirewallViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The area's state, shared with the packages page.</summary>
    public FirewallViewModel ViewModel { get; }

    /// <summary>Reads the firewall the first time either page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void TurnOff_Click(object sender, RoutedEventArgs e) => await SwitchAsync(false);

    private async void TurnOn_Click(object sender, RoutedEventArgs e) => await SwitchAsync(true);

    // The same gate as every other change: plan, preview, apply, then read
    // again so the list shows what the firewall now says.
    private async Task SwitchAsync(bool on)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.PlanSwitch(on));

        if (result is null)
        {
            return;
        }

        await ViewModel.RefreshAsync();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
