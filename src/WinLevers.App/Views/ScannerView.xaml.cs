using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Network;

namespace WinLevers.App.Views;

/// <summary>The Scanner page: devices on the local network.</summary>
public sealed partial class ScannerView : UserControl
{
    /// <summary>Creates the page.</summary>
    public ScannerView()
    {
        ViewModel = App.GetService<ScannerViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public ScannerViewModel ViewModel { get; }

    /// <summary>Lists the networks the first time; scanning waits for the button.</summary>
    public void Show() => ViewModel.Show();

    // Asked before the first scan of each network while WinLevers is open.
    private static readonly HashSet<string> Allowed = [];

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Network is not { } network)
        {
            return;
        }

        if (!Allowed.Contains(network.Range))
        {
            if (!await Confirm.AskAsync(XamlRoot, $"Scan {network.Range}?",
                $"WinLevers sends a ping and an ARP request to every address on {network.Range}, and checks common ports on each device that answers. Scan only networks you own or are allowed to scan: on a work, school or public network it may be against the rules, and some networks raise an alarm.",
                "Scan"))
            {
                return;
            }

            Allowed.Add(network.Range);
        }

        await ViewModel.ScanAsync();
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => ViewModel.Stop();

    private async void Recheck_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is { } row)
        {
            await ViewModel.RecheckAsync(row);
        }
    }

    private async void OpenWeb_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected?.WebAddress is { } address)
        {
            await global::Windows.System.Launcher.LaunchUriAsync(new Uri(address));
        }
    }
}
