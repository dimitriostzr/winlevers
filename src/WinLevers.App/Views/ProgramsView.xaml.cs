using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Programs;

namespace WinLevers.App.Views;

/// <summary>The Installed apps page: one list, one confirmation, one administrator prompt.</summary>
public sealed partial class ProgramsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public ProgramsView()
    {
        ViewModel = App.GetService<ProgramsViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public ProgramsViewModel ViewModel { get; }

    /// <summary>Reads the list the first time the page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private void Stop_Click(object sender, RoutedEventArgs e) => ViewModel.Stop();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected?.Program.Location is { Length: > 0 } folder && Directory.Exists(folder))
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { ArgumentList = { folder } });
        }
    }

    /// <summary>Says what is about to happen, including that it cannot be undone, then uninstalls.</summary>
    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        var rows = ViewModel.Ticked;

        if (rows.Count == 0)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = rows.Count == 1 ? "Uninstall 1 app" : $"Uninstall {rows.Count} apps",
            Content = new ScrollViewer
            {
                MaxHeight = 420,
                Content = new TextBlock { Text = ViewModel.ConfirmText(rows), TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            },
            PrimaryButtonText = "Uninstall",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        try
        {
            await ViewModel.RemoveAsync(rows);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("Apps", exception);
            await FileDialogs.MessageAsync(XamlRoot, "Uninstalling stopped", exception.Message);
        }
    }
}
