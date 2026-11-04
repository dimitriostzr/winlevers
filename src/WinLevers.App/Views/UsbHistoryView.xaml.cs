using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Devices;

namespace WinLevers.App.Views;

/// <summary>The USB history page. Reads only.</summary>
public sealed partial class UsbHistoryView : UserControl
{
    /// <summary>Creates the page.</summary>
    public UsbHistoryView()
    {
        ViewModel = App.GetService<UsbHistoryViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public UsbHistoryViewModel ViewModel { get; }

    /// <summary>Reads the devices the first time the page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
}
