using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.EnvVars;

namespace WinLevers.App.Views;

/// <summary>The environment's Changes and profiles page.</summary>
public sealed partial class EnvProfilesView : UserControl
{
    /// <summary>Creates the page.</summary>
    public EnvProfilesView()
    {
        ViewModel = App.GetService<EnvProfilesViewModel>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public EnvProfilesViewModel ViewModel { get; }

    /// <summary>Compares with the copy kept last time, each time the page is opened.</summary>
    public void Show() => Run(ViewModel.Refresh);

    private void Accept_Click(object sender, RoutedEventArgs e) => Run(ViewModel.Accept);

    private void Save_Click(object sender, RoutedEventArgs e) => Run(ViewModel.SaveProfile);

    private async void PutBack_Click(object sender, RoutedEventArgs e)
    {
        var rows = ChangeList.SelectedItems.OfType<EnvChangeRow>().ToList();

        if (rows.Count == 0)
        {
            ViewModel.Status = "Select the changes to put back first.";
            return;
        }

        await EnvironmentFlow.ReviewAndSaveAsync(XamlRoot, ViewModel.PlanPutBack(rows));
        Run(ViewModel.Refresh);
    }

    private async void Load_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is EnvProfileRow row)
        {
            await EnvironmentFlow.ReviewAndSaveAsync(XamlRoot, ViewModel.PlanLoad(row));
            Run(ViewModel.Refresh);
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is EnvProfileRow row
            && await Confirm.AskAsync(XamlRoot, $"Delete “{row.Profile.Name}”?",
                "The saved profile is removed. Your environment variables do not change.", "Delete"))
        {
            ViewModel.Delete(row);
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e) =>
        await FileDialogs.SaveTextAsync(XamlRoot, "Environment profiles", ".json", "environment-profiles", _ => ViewModel.Export());

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (await FileDialogs.OpenTextAsync(XamlRoot, ".json") is not { } json)
        {
            return;
        }

        var replaced = ViewModel.NamesReplacedBy(json);

        if (replaced.Count == 0 || await Confirm.AskAsync(XamlRoot, "Replace saved profiles?",
            $"The file has profiles with the same name as ones you saved, which it replaces: {string.Join(", ", replaced)}.", "Replace them"))
        {
            ViewModel.Import(json);
        }
    }

    // The environment can be unreadable (a locked-down PC); say so rather than crash.
    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (WinLevers.Core.Registry.RegistryAccessDeniedException exception)
        {
            ViewModel.Status = exception.Message;
        }
    }
}
