using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Core.Programs;
using WinLevers.Presentation.Programs;

namespace WinLevers.App.Views;

/// <summary>The Default apps page.</summary>
public sealed partial class DefaultAppsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public DefaultAppsView()
    {
        ViewModel = App.GetService<DefaultAppsViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
        Grouped.Source = ViewModel.Groups;
    }

    /// <summary>The page's state.</summary>
    public DefaultAppsViewModel ViewModel { get; }

    /// <summary>Reads the defaults each time the page is opened.</summary>
    public void Show() => ViewModel.Refresh();

    private void Refresh_Click(object sender, RoutedEventArgs e) => ViewModel.Refresh();

    private void Remember_Click(object sender, RoutedEventArgs e) => ViewModel.Remember();

    // Windows' own chooser, over this window; a pick is recorded by Windows,
    // and becomes the copy to compare with, since the user made it.
    private void Change_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string type || App.Shell is null)
        {
            return;
        }

        var window = WinRT.Interop.WindowNative.GetWindowHandle(App.Shell);

        if (App.GetService<IDefaultApps>().Choose(type, window))
        {
            ViewModel.Refresh();
            ViewModel.Remember();
            ViewModel.Status = $"{type} now opens with {ViewModel.Groups.SelectMany(g => g).FirstOrDefault(a => a.Type == type)?.AppName ?? "the app you picked"}.";
        }
    }
}
