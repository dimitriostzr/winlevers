using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WinLevers.App.Services;
using WinLevers.Presentation.Tools;

namespace WinLevers.App.Views;

/// <summary>The Space page: what takes the room, folder by folder.</summary>
public sealed partial class SpaceView : UserControl
{
    /// <summary>Creates the page.</summary>
    public SpaceView()
    {
        ViewModel = App.GetService<SpaceViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public SpaceViewModel ViewModel { get; }

    private async void Scan_Click(object sender, RoutedEventArgs e) => await ViewModel.ScanAsync();

    private void Stop_Click(object sender, RoutedEventArgs e) => ViewModel.Stop();

    private async void Back_Click(object sender, RoutedEventArgs e) => await ViewModel.BackAsync();

    private async void Items_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.Selected is { } row)
        {
            await ViewModel.OpenAsync(row);
        }
    }

    private async void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if ((sender as ComboBox)?.SelectedItem is string drive)
        {
            ViewModel.Folder = drive;
            await ViewModel.ScanAsync();
        }
    }

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (await FileDialogs.PickFolderAsync(XamlRoot) is { } folder)
        {
            ViewModel.Folder = folder;
            await ViewModel.ScanAsync();
        }
    }

    // Explorer opens with the item selected, rather than inside it.
    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        var path = (LargestList.SelectedItem as SpaceRow)?.Item.Path ?? ViewModel.Selected?.Item.Path;

        if (path is not null && (File.Exists(path) || Directory.Exists(path)))
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { ArgumentList = { "/select,", path } });
        }
    }
}
