using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Profiles;

namespace WinLevers.App.Views;

/// <summary>The Review and apply page.</summary>
public sealed partial class ProfileApplyView : UserControl
{
    /// <summary>Creates the page.</summary>
    public ProfileApplyView()
    {
        ViewModel = App.GetService<ProfilesViewModel>();
        InitializeComponent();
    }

    /// <summary>The Profiles area's state.</summary>
    public ProfilesViewModel ViewModel { get; }

    private async void OpenFile_Click(object sender, RoutedEventArgs e) => await ProfileFlow.OpenFileAsync(XamlRoot);

    private void Close_Click(object sender, RoutedEventArgs e) => ViewModel.CloseReview();

    private void TickAll_Click(object sender, RoutedEventArgs e) => ViewModel.TickAll(true);

    private void TickNone_Click(object sender, RoutedEventArgs e) => ViewModel.TickAll(false);

    private async void Keep_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Reviewing is not { } profile)
        {
            return;
        }

        if (ViewModel.IsInLibrary(ViewModel.ReviewSource))
        {
            await FileDialogs.MessageAsync(XamlRoot, "Already in Saved profiles", $"“{profile.Name}” was opened from Saved profiles, so there is nothing to keep.");
            return;
        }

        try
        {
            var saved = ViewModel.Import(profile);
            await FileDialogs.MessageAsync(XamlRoot, "Kept in Saved profiles", $"“{profile.Name}” is in Saved profiles.{Environment.NewLine}{saved.Path}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Could not keep the profile", exception.Message);
        }
    }

    // One preview for everything ticked, then the profile is compared with
    // this PC again, so what was applied now reads "Same here".
    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Reviewing is null)
        {
            return;
        }

        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.PlanReview());

        if (result is null)
        {
            return;
        }

        // Through the window, so the permission pages, History and the
        // firewall see what changed.
        (App.Shell as MainWindow)?.Rescan();
        await ViewModel.ReopenAsync();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
