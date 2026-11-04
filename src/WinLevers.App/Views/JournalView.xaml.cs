using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.History;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Views;

/// <summary>The Journal page: every write, to search and filter. Reads only.</summary>
public sealed partial class JournalView : UserControl
{
    /// <summary>Creates the page.</summary>
    public JournalView()
    {
        ViewModel = App.GetService<JournalViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public JournalViewModel ViewModel { get; }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private void OpenHistory_Click(object sender, RoutedEventArgs e) => App.GetService<ShellViewModel>().Show(LensKind.History);
}
