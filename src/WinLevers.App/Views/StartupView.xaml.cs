using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Core.Startup;
using WinLevers.Presentation.Startup;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Views;

/// <summary>The Startup area's four pages: one list, filtered by page.</summary>
public sealed partial class StartupView : UserControl
{
    /// <summary>Creates the view over the area's view model.</summary>
    public StartupView()
    {
        ViewModel = App.GetService<StartupViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The area's state.</summary>
    public StartupViewModel ViewModel { get; }

    /// <summary>Opens a page, reading the machine the first time.</summary>
    public Task ShowAsync(LensKind page) => ViewModel.ShowAsync(page);

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void SwitchOff_Click(object sender, RoutedEventArgs e) => await SwitchAsync(StartupState.Disabled);

    private async void SwitchOn_Click(object sender, RoutedEventArgs e) => await SwitchAsync(StartupState.Enabled);

    // The same gate as every other change: plan, preview, apply, then read
    // again so the list shows what the machine now says.
    private async Task SwitchAsync(StartupState target)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.PlanTicked(target));

        if (result is null)
        {
            return;
        }

        await ViewModel.RefreshAsync();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
