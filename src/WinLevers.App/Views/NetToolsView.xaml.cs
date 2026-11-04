using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Network;

namespace WinLevers.App.Views;

/// <summary>The Tools page: ping, trace route, look up, check a port.</summary>
public sealed partial class NetToolsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public NetToolsView()
    {
        ViewModel = App.GetService<NetToolsViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public NetToolsViewModel ViewModel { get; }

    private async void Ping_Click(object sender, RoutedEventArgs e) => await ViewModel.PingAsync();

    private async void Trace_Click(object sender, RoutedEventArgs e) => await ViewModel.TraceAsync();

    private async void LookUp_Click(object sender, RoutedEventArgs e) => await ViewModel.LookUpAsync();

    private async void Port_Click(object sender, RoutedEventArgs e) => await ViewModel.CheckPortAsync();

    private void Stop_Click(object sender, RoutedEventArgs e) => ViewModel.Stop();
}
