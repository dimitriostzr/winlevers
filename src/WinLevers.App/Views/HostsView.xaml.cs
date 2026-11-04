using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Tools;

namespace WinLevers.App.Views;

/// <summary>The Hosts page.</summary>
public sealed partial class HostsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public HostsView()
    {
        ViewModel = App.GetService<HostsViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public HostsViewModel ViewModel { get; }

    /// <summary>Reads the file when the page is opened, unless there are changes not saved.</summary>
    public void Show()
    {
        if (!ViewModel.IsDirty)
        {
            ViewModel.Load();
        }
    }

    private void Reload_Click(object sender, RoutedEventArgs e) => ViewModel.Load();

    private void Add_Click(object sender, RoutedEventArgs e) => ViewModel.Add();

    private void Remove_Click(object sender, RoutedEventArgs e) => ViewModel.RemoveSelected();

    private void Package_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is HostsPackageRow row)
        {
            ViewModel.Toggle(row);
        }
    }

    private void Backup_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (BackupList.SelectedItem is string backup)
        {
            ViewModel.LoadBackup(backup);
            BackupList.SelectedItem = null;
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (await FileDialogs.PickPathAsync(XamlRoot, "*") is not { } path)
        {
            return;
        }

        try
        {
            var text = await File.ReadAllTextAsync(path);
            ViewModel.Import(Path.GetFileName(path), text);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Could not read the list", exception.Message);
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = "Save the hosts file",
            Content = new TextBlock
            {
                Text = "A copy of the file as it is now is kept first. Windows asks for administrator rights, and the DNS cache is emptied so the changes apply at once.",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460,
            },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.SaveAsync();
        }
    }
}
