using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Network;

namespace WinLevers.App.Views;

/// <summary>The Connections page: a live sampler of every TCP connection, while the page is open.</summary>
public sealed partial class ConnectionsView : UserControl
{
    private bool _pausedByUser;

    /// <summary>Creates the page.</summary>
    public ConnectionsView()
    {
        ViewModel = App.GetService<ConnectionsViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public ConnectionsViewModel ViewModel { get; }

    /// <summary>Starts sampling when the page is shown, unless the user paused it.</summary>
    public void Shown()
    {
        if (!_pausedByUser)
        {
            ViewModel.Start();
        }
    }

    /// <summary>Stops sampling when the page is left: nothing runs in the background.</summary>
    public void Hidden() => ViewModel.Pause();

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsSampling)
        {
            _pausedByUser = true;
            ViewModel.Pause();
        }
        else
        {
            _pausedByUser = false;
            ViewModel.Start();
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => ViewModel.Clear();

    private void Rate_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedIndex: >= 0 } box)
        {
            ViewModel.RateIndex = box.SelectedIndex;
        }

        var settings = App.GetService<WinLevers.Presentation.Settings.UiSettingsStore>();

        if (settings.Current.ConnectionsRefreshSeconds != ViewModel.IntervalSeconds)
        {
            settings.Current.ConnectionsRefreshSeconds = ViewModel.IntervalSeconds;
            settings.Save();
        }
    }

    // The same package as "Keep a program offline" on the Packages page,
    // through the same preview.
    private async void Block_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ConnectionRow row)
        {
            return;
        }

        if (row.Process.Path is not { Length: > 0 } path)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Not blocked", $"Windows does not say where {row.Process.Name} is, so a rule for it cannot be made here.");
            return;
        }

        var firewall = App.GetService<FirewallViewModel>();
        FirewallPackageRow package;

        try
        {
            package = firewall.AddProgram(path, inbound: true);
        }
        catch (ArgumentException exception)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Not blocked", exception.Message);
            return;
        }

        var result = await PreviewFlow.RunAsync(XamlRoot, firewall.PlanApply(package));

        if (result is not null)
        {
            await firewall.RefreshAsync();
            await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
        }
    }
}
