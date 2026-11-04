using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Core.Tweaks;
using WinLevers.Presentation.Tweaks;

namespace WinLevers.App.Views;

/// <summary>The Tweaks page.</summary>
public sealed partial class TweaksView : UserControl
{
    /// <summary>Creates the page.</summary>
    public TweaksView()
    {
        ViewModel = App.GetService<TweaksViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
        Grouped.Source = ViewModel.Groups;
    }

    /// <summary>The page's state.</summary>
    public TweaksViewModel ViewModel { get; }

    /// <summary>Reads each tweak's state when the page is opened.</summary>
    public void Show() => ViewModel.Refresh();

    private void Package_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is TweakPackage package)
        {
            ViewModel.Tick(package);
        }
    }

    private async void On_Click(object sender, RoutedEventArgs e) => await RunAsync(on: true);

    private async void Off_Click(object sender, RoutedEventArgs e) => await RunAsync(on: false);

    // The same gate as every change: plan, preview, apply, then read again.
    private async Task RunAsync(bool on)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.Plan(on));

        if (result is null)
        {
            return;
        }

        ViewModel.Refresh();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
