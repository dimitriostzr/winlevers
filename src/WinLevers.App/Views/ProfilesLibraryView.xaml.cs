using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Profiles;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Views;

/// <summary>The Saved profiles page.</summary>
public sealed partial class ProfilesLibraryView : UserControl
{
    /// <summary>Creates the page.</summary>
    public ProfilesLibraryView()
    {
        ViewModel = App.GetService<ProfilesViewModel>();
        InitializeComponent();
    }

    /// <summary>The Profiles area's state.</summary>
    public ProfilesViewModel ViewModel { get; }

    /// <summary>Reads the library each time the page is shown.</summary>
    public void Show() => ViewModel.RefreshLibrary();

    private async void New_Click(object sender, RoutedEventArgs e) => await ProfileFlow.NewAsync(XamlRoot);

    private async void OpenFile_Click(object sender, RoutedEventArgs e) => await ProfileFlow.OpenFileAsync(XamlRoot);

    private async void Review_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SavedProfile saved)
        {
            await ProfileFlow.ReviewAsync(XamlRoot, saved.Profile, saved.Path);
        }
    }

    private async void Edit_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SavedProfile saved)
        {
            await ProfileFlow.EditAsync(XamlRoot, saved.Profile, saved.Path);
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SavedProfile saved)
        {
            await ProfileFlow.ExportAsync(XamlRoot, saved.Profile);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SavedProfile saved)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = $"Delete “{saved.Profile.Name}”?",
            Content = "It is removed from this PC. Copies you exported, and settings already applied from it, are not affected.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.Delete(saved);
        }
    }
}
