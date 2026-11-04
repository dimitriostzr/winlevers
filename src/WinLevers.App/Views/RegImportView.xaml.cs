using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Tweaks;

namespace WinLevers.App.Views;

/// <summary>The Import a .reg file page.</summary>
public sealed partial class RegImportView : UserControl
{
    /// <summary>Creates the page.</summary>
    public RegImportView()
    {
        ViewModel = App.GetService<RegImportViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public RegImportViewModel ViewModel { get; }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        if (await FileDialogs.PickPathAsync(XamlRoot, ".reg") is not { } path)
        {
            return;
        }

        try
        {
            // regedit writes UTF-16; ReadAllText follows the byte-order mark.
            ViewModel.Load(Path.GetFileName(path), await File.ReadAllTextAsync(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Could not read the file", exception.Message);
        }
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.Plan());

        if (result is null)
        {
            return;
        }

        ViewModel.Compare();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
