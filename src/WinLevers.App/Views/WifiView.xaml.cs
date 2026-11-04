using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Tools;

namespace WinLevers.App.Views;

/// <summary>The Wi-Fi page.</summary>
public sealed partial class WifiView : UserControl
{
    /// <summary>Creates the page.</summary>
    public WifiView()
    {
        ViewModel = App.GetService<WifiViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public WifiViewModel ViewModel { get; }

    /// <summary>Reads the networks each time the page is opened.</summary>
    public void Show() => ViewModel.Refresh();

    private void Refresh_Click(object sender, RoutedEventArgs e) => ViewModel.Refresh();

    private async void Key_Click(object sender, RoutedEventArgs e) => await ViewModel.ShowKeyAsync();

    // Forgetting the network the PC is on disconnects it, and over Remote
    // Desktop that may be the connection the session runs through.
    private static string ForgetText(WinLevers.Core.Tools.WifiProfile profile) =>
        "Windows stops joining it on its own. To join it again you need its password."
        + (profile.IsConnected ? " This PC is connected to it now and disconnects at once." : string.Empty)
        + (profile.IsConnected && WinLevers.Windows.Elevation.RemoteSession.IsRemote
            ? "\n\nYou are connected to this PC over Remote Desktop. If this session runs over this Wi-Fi, it ends, and only someone at the PC can join the network again."
            : string.Empty);

    private async void Forget_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } profile)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = $"Forget {profile.Name}?",
            Content = new TextBlock { Text = ForgetText(profile), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            PrimaryButtonText = "Forget",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.ForgetAsync();
        }
    }
}
