using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Presentation.Tools;

namespace WinLevers.App.Views;

/// <summary>The Restore points page.</summary>
public sealed partial class RestorePointsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public RestorePointsView()
    {
        ViewModel = App.GetService<RestorePointsViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public RestorePointsViewModel ViewModel { get; }

    /// <summary>Says whether System Protection is on; listing waits for the button.</summary>
    public void Show() => ViewModel.Show();

    private async void List_Click(object sender, RoutedEventArgs e) => await ViewModel.ListAsync();

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CreateAsync();
        await ViewModel.ListAsync();
    }

    private void Protection_Click(object sender, RoutedEventArgs e) => Start(Path.Combine(Environment.SystemDirectory, "SystemPropertiesProtection.exe"));

    private void Restore_Click(object sender, RoutedEventArgs e) => Start("rstrui.exe");

    private static void Start(string program)
    {
        try
        {
            Process.Start(new ProcessStartInfo(program) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Cancelled at the administrator prompt; nothing to do.
        }
    }
}
