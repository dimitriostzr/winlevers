using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Tools;

namespace WinLevers.App.Views;

/// <summary>The Cleanup page.</summary>
public sealed partial class CleanupView : UserControl
{
    /// <summary>Creates the page.</summary>
    public CleanupView()
    {
        ViewModel = App.GetService<CleanupViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public CleanupViewModel ViewModel { get; }

    /// <summary>Measures the first time the page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    private async void Measure_Click(object sender, RoutedEventArgs e) => await ViewModel.MeasureAsync();

    private async void Clean_Click(object sender, RoutedEventArgs e)
    {
        var rows = ViewModel.Ticked;

        if (rows.Count == 0)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Nothing ticked", "Tick what to clean first.");
            return;
        }

        var dialog = new ContentDialog
        {
            Title = rows.Count == 1 ? "Clean 1 place" : $"Clean {rows.Count} places",
            Content = new TextBlock { Text = ViewModel.ConfirmText(rows), TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            PrimaryButtonText = "Clean",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.CleanAsync(rows);
        }
    }
}
