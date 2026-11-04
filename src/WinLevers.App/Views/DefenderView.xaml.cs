using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Core.Defender;
using WinLevers.Presentation.Defender;

namespace WinLevers.App.Views;

/// <summary>The Defender overview: protection, scans and security intelligence.</summary>
public sealed partial class DefenderView : UserControl
{
    /// <summary>Creates the page.</summary>
    public DefenderView()
    {
        ViewModel = App.GetService<DefenderViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The area's state, shared by its three pages.</summary>
    public DefenderViewModel ViewModel { get; }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void Quick_Click(object sender, RoutedEventArgs e) => await ViewModel.ScanAsync(DefenderScan.Quick);

    private async void Full_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = "Run a full scan?",
            Content = new TextBlock { Text = DefenderViewModel.FullScanWarning, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            PrimaryButtonText = "Run full scan",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.ScanAsync(DefenderScan.Full);
        }
    }

    private async void StopRunning_Click(object sender, RoutedEventArgs e)
    {
        if (await Confirm.AskAsync(XamlRoot, "Stop Defender's scan?",
            "The scan stops part way, and whatever it had not reached yet is not checked until the next scan.", "Stop the scan"))
        {
            await ViewModel.StopRunningAsync();
        }
    }

    private async void Custom_Click(object sender, RoutedEventArgs e) => await ViewModel.ScanAsync(DefenderScan.Custom);

    private async void Update_Click(object sender, RoutedEventArgs e) => await ViewModel.UpdateSignaturesAsync();

    private void Stop_Click(object sender, RoutedEventArgs e) => ViewModel.Stop();

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (await FileDialogs.PickFolderAsync(XamlRoot) is { } folder)
        {
            ViewModel.CustomPath = folder;
        }
    }
}
