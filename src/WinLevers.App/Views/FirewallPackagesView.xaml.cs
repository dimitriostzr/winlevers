using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Core.Apply;
using WinLevers.Presentation.Firewall;

namespace WinLevers.App.Views;

/// <summary>The firewall packages page: apply and remove named sets of block rules.</summary>
public sealed partial class FirewallPackagesView : UserControl
{
    /// <summary>Creates the page.</summary>
    public FirewallPackagesView()
    {
        ViewModel = App.GetService<FirewallViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The area's state, shared with the rules page.</summary>
    public FirewallViewModel ViewModel { get; }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row)
        {
            await RunAsync(ViewModel.PlanApply(row));
        }
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row)
        {
            await RunAsync(ViewModel.PlanRemove(row));
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row
            && await Confirm.AskAsync(XamlRoot, $"Delete “{row.Package.Name}”?",
                "The package is removed from this list. It is not applied, so no firewall rule changes; you can make it again with Keep a program offline.", "Delete"))
        {
            ViewModel.DeleteProgram(row);
        }
    }

    /// <summary>Asks for a program, makes its package, and offers to apply it straight away.</summary>
    private async void AddProgram_Click(object sender, RoutedEventArgs e)
    {
        var path = await FileDialogs.PickPathAsync(XamlRoot, ".exe");

        if (path is null)
        {
            return;
        }

        var inbound = new CheckBox { Content = "Also block connections to it from other devices", IsChecked = true };
        var dialog = new ContentDialog
        {
            Title = "Keep a program offline",
            Content = new StackPanel
            {
                Spacing = 8,
                MaxWidth = 460,
                Children =
                {
                    new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas") },
                    new TextBlock { Text = "WinLevers makes a package that blocks this program from the network. You can remove it at any time.", TextWrapping = TextWrapping.Wrap },
                    inbound,
                },
            },
            PrimaryButtonText = "Continue to preview",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        FirewallPackageRow row;

        try
        {
            row = ViewModel.AddProgram(path, inbound.IsChecked == true);
        }
        catch (ArgumentException exception)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Not added", exception.Message);
            return;
        }

        await RunAsync(ViewModel.PlanApply(row));
    }

    // Plan, preview, apply, then read again so every card shows what the
    // firewall now holds.
    private async Task RunAsync(BatchPlan plan)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, plan);

        if (result is null)
        {
            return;
        }

        await ViewModel.RefreshAsync();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }

    private static FirewallPackageRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as FirewallPackageRow;
}
