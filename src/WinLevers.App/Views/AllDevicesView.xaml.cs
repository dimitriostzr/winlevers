using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Core.Devices;
using WinLevers.Presentation.Devices;

namespace WinLevers.App.Views;

/// <summary>The All devices page.</summary>
public sealed partial class AllDevicesView : UserControl
{
    private bool _loaded;

    /// <summary>Creates the page.</summary>
    public AllDevicesView()
    {
        ViewModel = App.GetService<AllDevicesViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
        Grouped.Source = ViewModel.Groups;
    }

    /// <summary>The page's state.</summary>
    public AllDevicesViewModel ViewModel { get; }

    /// <summary>Reads the devices the first time the page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            await ViewModel.RefreshAsync();
        }
    }

    /// <summary>The result bar's colour: under way, failed, or done.</summary>
    public InfoBarSeverity Severity(bool failed, bool working) =>
        working ? InfoBarSeverity.Informational : failed ? InfoBarSeverity.Warning : InfoBarSeverity.Success;

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private void DeviceManager_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true });

    private void ActionBar_Closed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.ActionStatus = string.Empty;

    // Windows' own properties sheet for the device, the one Device Manager
    // opens; no rights needed to look. The id passed the same check the
    // helper makes, so it cannot carry a quote out of its argument.
    private void Properties_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected?.Device.InstanceId is { } id && DeviceActions.IsInstanceId(id))
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rundll32.exe"), $"devmgr.dll,DeviceProperties_RunDLL /DeviceID \"{id}\"") { UseShellExecute = false });
        }
    }

    private async void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } row)
        {
            return;
        }

        var text = $"Windows stops {row.Name} and starts it again, which takes a few seconds. Whatever goes through it drops out meanwhile: a network adapter's connections, or the keyboard and mouse on a USB controller."
            + (row.Device.Class == "Net" ? RemoteNote(row) : string.Empty);

        if (await ConfirmAsync($"Restart {row.Name}?", text, "Restart"))
        {
            await RunOnSelectedAsync(DeviceAction.Restart);
        }
    }

    private async void Enable_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is { } row
            && await ConfirmAsync($"Enable {row.Name}?", $"Windows starts {row.Name} again with the driver it has.", "Enable"))
        {
            await RunOnSelectedAsync(DeviceAction.Enable);
        }
    }

    private async void Disable_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } row)
        {
            return;
        }

        // A network adapter turned off may be the one in use; say so before
        // the prompt rather than after. Keyboards and mice are not offered.
        var warning = row.Device.Class == "Net"
            ? $"If {row.Name} is the network adapter this PC is online through, it stops working until it is enabled again, after a restart too.{RemoteNote(row)}"
            : $"{row.Name} stops working until it is enabled again, here or in Device Manager, after a restart too.";

        if (await ConfirmAsync($"Disable {row.Name}?", warning, "Disable"))
        {
            await RunOnSelectedAsync(DeviceAction.Disable);
        }
    }

    // Over Remote Desktop the adapter may be the one carrying this session.
    private static string RemoteNote(WinLevers.Presentation.Devices.DeviceRow row) =>
        WinLevers.Windows.Elevation.RemoteSession.IsRemote
            ? $"\n\nYou are connected to this PC over Remote Desktop. If this session runs through {row.Name}, it ends at once, and only someone at the PC can enable it again."
            : string.Empty;

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } row)
        {
            return;
        }

        var text = row.Device.IsPresent
            ? $"Windows uninstalls {row.Name} and its settings, then sets it up again the next time it looks for hardware: on Scan for changes, a restart, or plugging it back in. Its driver stays on the PC.{(row.Device.Class == "Net" ? RemoteNote(row) : string.Empty)}"
            : $"Windows forgets {row.Name}, which is not connected. If it is plugged in again, Windows sets it up again as new.";

        if (await ConfirmAsync($"Remove {row.Name}?", text, "Remove"))
        {
            await RunOnSelectedAsync(DeviceAction.Remove);
        }
    }

    private async void Leftovers_Click(object sender, RoutedEventArgs e)
    {
        var leftovers = ViewModel.Leftovers;

        if (leftovers.Count == 0)
        {
            return;
        }

        var names = leftovers.Select(r => r.Name).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var list = string.Join(Environment.NewLine, names.Take(12).Select(n => $"• {n}"))
            + (names.Count > 12 ? $"{Environment.NewLine}• and {names.Count - 12} more" : string.Empty);

        var text = $"These are USB, Bluetooth, storage and display devices that are not connected now. Windows only remembers them; any that comes back is set up again as new. Nothing that is connected is touched.{Environment.NewLine}{Environment.NewLine}{list}";

        if (await ConfirmAsync(leftovers.Count == 1 ? "Clear 1 left-over device?" : $"Clear {leftovers.Count} left-over devices?", text, "Clear them"))
        {
            await ViewModel.RunAsync(DeviceAction.Remove, leftovers);
        }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e) => await ViewModel.RunAsync(DeviceAction.Scan, []);

    private void CopyId_Click(object sender, RoutedEventArgs e) => Copy(ViewModel.Selected?.Device.InstanceId);

    private void CopyHardwareIds_Click(object sender, RoutedEventArgs e) =>
        Copy(ViewModel.Selected is { } row ? string.Join(Environment.NewLine, row.Device.HardwareIds) : null);

    private void CopyDetails_Click(object sender, RoutedEventArgs e) =>
        Copy(ViewModel.Selected is { } row
            ? $"{row.Name}{Environment.NewLine}" + string.Join(Environment.NewLine, row.Facts.Select(f => $"{f.Label}: {f.Value.Replace(Environment.NewLine, ", ")}"))
            : null);

    private async Task RunOnSelectedAsync(DeviceAction action)
    {
        if (ViewModel.Selected is { } row)
        {
            await ViewModel.RunAsync(action, [row]);
        }
    }

    private async Task<bool> ConfirmAsync(string title, string text, string action)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new ScrollViewer
            {
                MaxHeight = 360,
                Content = new TextBlock
                {
                    Text = text + $"{Environment.NewLine}{Environment.NewLine}Windows asks for administrator rights. This is not journaled, so History cannot undo it.",
                    TextWrapping = TextWrapping.Wrap,
                },
            },
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static void Copy(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var package = new global::Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }
}
