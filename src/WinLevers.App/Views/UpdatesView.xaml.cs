using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Updates;

namespace WinLevers.App.Views;

/// <summary>The Updates page: one list, one confirmation, one administrator prompt.</summary>
public sealed partial class UpdatesView : UserControl
{
    /// <summary>Creates the page.</summary>
    public UpdatesView()
    {
        ViewModel = App.GetService<UpdatesViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public UpdatesViewModel ViewModel { get; }

    /// <summary>Checks the first time the page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private void Stop_Click(object sender, RoutedEventArgs e) => ViewModel.Stop();

    private void Hold_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is UpdateRow row)
        {
            ViewModel.Hold(row, !row.IsHeld);
        }
    }

    /// <summary>Says what is about to happen, including that it cannot be undone, then installs.</summary>
    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        var jobs = ViewModel.PlanJobs();

        if (jobs.Count == 0)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = "Install updates",
            Content = new TextBlock { Text = ViewModel.ConfirmText(jobs), TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            PrimaryButtonText = "Install",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        try
        {
            await ViewModel.UpdateAsync(jobs);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("Updates", exception);
            await FileDialogs.MessageAsync(XamlRoot, "Updates stopped", exception.Message);
        }
    }
}
