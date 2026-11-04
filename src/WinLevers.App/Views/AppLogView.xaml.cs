using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.History;

namespace WinLevers.App.Views;

/// <summary>The App log page: WinLevers' own diagnostic log. Reads only.</summary>
public sealed partial class AppLogView : UserControl
{
    /// <summary>Creates the page.</summary>
    public AppLogView()
    {
        ViewModel = App.GetService<AppLogViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public AppLogViewModel ViewModel { get; }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.IO.Directory.CreateDirectory(ViewModel.Folder);
            await global::Windows.System.Launcher.LaunchFolderPathAsync(ViewModel.Folder);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("OpenLogFolder", exception);
        }
    }
}
