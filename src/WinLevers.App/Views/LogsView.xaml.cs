using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.Core.Logs;
using WinLevers.Presentation.Logs;

namespace WinLevers.App.Views;

/// <summary>The event log page. Reads only.</summary>
public sealed partial class LogsView : UserControl
{
    /// <summary>Creates the page.</summary>
    public LogsView()
    {
        ViewModel = App.GetService<LogsViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public LogsViewModel ViewModel { get; }

    /// <summary>Lists the logs the first time the page is shown, and reads the default filters once.</summary>
    public async Task ShowAsync()
    {
        await ViewModel.ShowAsync();

        if (!ViewModel.HasResults && !ViewModel.IsReading)
        {
            await ViewModel.ReadAsync();
        }
    }

    private async void Read_Click(object sender, RoutedEventArgs e) => await ViewModel.ReadAsync();

    private void Cancel_Click(object sender, RoutedEventArgs e) => ViewModel.Cancel();

    private void Reset_Click(object sender, RoutedEventArgs e) => ViewModel.ResetFilters();

    private async void Preset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LogPreset preset)
        {
            await ViewModel.ApplyPresetAsync(preset);
        }
    }

    private void Tally_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string name)
        {
            ViewModel.FilterTo(name);
        }
    }

    // Suggests log names as the user types; there are over a thousand.
    private void OtherLog_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        var text = sender.Text.Trim();
        sender.ItemsSource = text.Length < 2
            ? null
            : ViewModel.OtherLogs.Where(n => n.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(30).ToList();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is not { } row)
        {
            return;
        }

        var package = new global::Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText($"{row.TimeText}  {row.LevelText}  {row.Entry.Source} {row.Entry.EventId}\n{row.Entry.Message}\n\n{row.FactsText}");
        global::Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }
}
