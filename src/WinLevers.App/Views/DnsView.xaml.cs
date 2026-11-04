using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Tools;

namespace WinLevers.App.Views;

/// <summary>The DNS page.</summary>
public sealed partial class DnsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public DnsView()
    {
        ViewModel = App.GetService<DnsViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public DnsViewModel ViewModel { get; }

    /// <summary>Reads the adapters each time the page is opened.</summary>
    public void Show() => ViewModel.Refresh();

    private async void Test_Click(object sender, RoutedEventArgs e) => await ViewModel.TestAsync();

    private void Flush_Click(object sender, RoutedEventArgs e) => ViewModel.Flush();

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (await Confirm.AskAsync(XamlRoot, "Put back the previous DNS?",
            $"{ViewModel.UndoDescription} Windows asks once for administrator rights.", "Put back"))
        {
            await ViewModel.UndoAsync();
        }
    }

    private void Add_Click(object sender, RoutedEventArgs e) => ViewModel.AddCustom();

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected?.Preset is { IsCustom: true } preset
            && await Confirm.AskAsync(XamlRoot, $"Delete “{preset.Name}”?",
                "The saved configuration is removed from this list. Adapters already using its servers keep them.", "Delete"))
        {
            ViewModel.DeleteSelected();
        }
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } preset)
        {
            return;
        }

        var adapters = string.Join(", ", ViewModel.Adapters.Where(a => a.IsTicked).Select(a => a.Adapter.Name));
        var dialog = new ContentDialog
        {
            Title = $"Switch to {preset.Preset.Name}",
            Content = new TextBlock
            {
                Text = $"{adapters} will use {preset.Addresses}.\n\nWindows asks for administrator rights. Put back returns them to what they have now.",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460,
            },
            PrimaryButtonText = "Switch",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.ApplyAsync();
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e) =>
        await FileDialogs.SaveTextAsync(XamlRoot, "DNS configurations", ".json", "dns-configurations", _ => ViewModel.Export());

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (await FileDialogs.OpenTextAsync(XamlRoot, ".json") is not { } json)
        {
            return;
        }

        var replaced = ViewModel.NamesReplacedBy(json);

        if (replaced.Count == 0 || await Confirm.AskAsync(XamlRoot, "Replace saved configurations?",
            $"The file has configurations with the same name as ones you saved, which it replaces: {string.Join(", ", replaced)}.", "Replace them"))
        {
            ViewModel.Import(json);
        }
    }
}
