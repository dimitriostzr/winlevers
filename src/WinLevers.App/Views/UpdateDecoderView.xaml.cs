using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Updates;

namespace WinLevers.App.Views;

/// <summary>The What updates changed page.</summary>
public sealed partial class UpdateDecoderView : UserControl
{
    /// <summary>Creates the page.</summary>
    public UpdateDecoderView()
    {
        ViewModel = App.GetService<UpdateDecoderViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public UpdateDecoderViewModel ViewModel { get; }

    /// <summary>Reads everything when the page is opened.</summary>
    public async void Show() => await ViewModel.RefreshAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void PutBack_Click(object sender, RoutedEventArgs e)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.PlanPutBack());

        if (result is null)
        {
            return;
        }

        await ViewModel.RefreshAsync();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
