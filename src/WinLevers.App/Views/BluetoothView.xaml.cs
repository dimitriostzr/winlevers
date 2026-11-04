using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Devices;

namespace WinLevers.App.Views;

/// <summary>The Bluetooth page: paired devices, rename through Preview, forget after a warning.</summary>
public sealed partial class BluetoothView : UserControl
{
    /// <summary>Creates the page.</summary>
    public BluetoothView()
    {
        ViewModel = App.GetService<BluetoothViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public BluetoothViewModel ViewModel { get; }

    /// <summary>Reads the devices the first time the page is opened.</summary>
    public Task ShowAsync() => ViewModel.ShowAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    /// <summary>Asks for the new name, then sends the rename through Preview like any other change.</summary>
    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } row)
        {
            return;
        }

        var box = new TextBox { Text = row.Name, MaxLength = 247, MinWidth = 380 };
        box.SelectAll();

        var dialog = new ContentDialog
        {
            Title = "Rename Bluetooth device",
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = $"The name Windows shows for {row.Device.DisplayAddress}. The device keeps its own name; this one is only on this PC.", TextWrapping = TextWrapping.Wrap },
                    box,
                },
            },
            PrimaryButtonText = "Continue to preview",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        Core.Apply.BatchPlan plan;

        try
        {
            plan = ViewModel.PlanRename(box.Text);
        }
        catch (ArgumentException exception)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Not renamed", exception.Message);
            return;
        }

        if (plan.Ops.Count == 0)
        {
            return;
        }

        var result = await PreviewFlow.RunAsync(XamlRoot, plan);

        if (result is null)
        {
            return;
        }

        await ViewModel.RefreshAsync();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }

    /// <summary>Forgets the device after saying, plainly, that nothing can bring the pairing back.</summary>
    private async void Forget_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } row)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = $"Forget {row.Name}?",
            Content = new TextBlock
            {
                Text = "This removes the pairing from this PC. It cannot be undone, not even from History: to use the device again you have to put it in pairing mode and pair it from Settings.",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420,
            },
            PrimaryButtonText = "Forget",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.ForgetSelectedAsync();
        }
    }
}
