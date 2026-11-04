using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Profiles;

namespace WinLevers.App.Views;

/// <summary>The Build or edit page.</summary>
public sealed partial class ProfileEditorView : UserControl
{
    /// <summary>Creates the page.</summary>
    public ProfileEditorView()
    {
        ViewModel = App.GetService<ProfilesViewModel>();
        InitializeComponent();
    }

    /// <summary>The Profiles area's state.</summary>
    public ProfilesViewModel ViewModel { get; }

    /// <summary>Starts a profile from this PC the first time the page is opened; after that it keeps what is being built.</summary>
    public async Task ShowAsync()
    {
        if (ViewModel.Tweaks.Count == 0)
        {
            await ViewModel.BeginNewAsync();
        }
    }

    private async void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (await ProfileFlow.MayReplaceEditorAsync(XamlRoot))
        {
            await ViewModel.BeginNewAsync();
        }
    }

    private void TakePermissions_Click(object sender, RoutedEventArgs e) => ViewModel.TakePermissionsFromThisPc();

    // The boxes show the choice one way and report a pick here. A box reused
    // for another row reports nothing selected while it takes the new row's
    // list; that is not a pick, and is ignored rather than written back while
    // the box is still changing, which Windows refuses.
    private void Choice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { Tag: WinLevers.Presentation.Power.PowerChoice choice, SelectedIndex: >= 0 and var index } && index != choice.Index)
        {
            choice.Index = index;
        }
    }

    private void LeavePermissions_Click(object sender, RoutedEventArgs e) => ViewModel.LeaveOutPermissions();

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (await SaveAsync() is { } path)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Profile saved", $"“{ViewModel.BuildProfile().Name}” is in Saved profiles.{Environment.NewLine}{path}");
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (await SaveAsync() is not null)
        {
            await ProfileFlow.ExportAsync(XamlRoot, ViewModel.BuildProfile());
        }
    }

    private async void Try_Click(object sender, RoutedEventArgs e) =>
        await ProfileFlow.ReviewAsync(XamlRoot, ViewModel.BuildProfile(), "the profile being built");

    // An empty profile is not saved: there would be nothing to send.
    private async Task<string?> SaveAsync()
    {
        if (ViewModel.BuildProfile().IsEmpty)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Nothing in the profile yet", "Tick at least one tweak, power setting or firewall package, or take the app permissions, then save.");
            return null;
        }

        try
        {
            return ViewModel.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Could not save the profile", exception.Message);
            return null;
        }
    }
}
