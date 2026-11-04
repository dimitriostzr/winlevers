using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Tweaks;

namespace WinLevers.App.Views;

/// <summary>The Notifications page.</summary>
public sealed partial class AppNotificationsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public AppNotificationsView()
    {
        ViewModel = App.GetService<AppNotificationsViewModel>();
        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public AppNotificationsViewModel ViewModel { get; }

    /// <summary>Reads the switches each time the page is shown.</summary>
    public void Show() => ViewModel.Refresh();

    private void Reset_Click(object sender, RoutedEventArgs e) => ViewModel.Refresh();

    private void AllOn_Click(object sender, RoutedEventArgs e) => ViewModel.SetAll(true);

    private void AllOff_Click(object sender, RoutedEventArgs e) => ViewModel.SetAll(false);

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.Plan());

        if (result is null)
        {
            return;
        }

        ViewModel.Refresh();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
