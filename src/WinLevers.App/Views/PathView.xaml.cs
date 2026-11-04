using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.EnvVars;

namespace WinLevers.App.Views;

/// <summary>The PATH page: the health check, the fixes to pick from, and every entry in search order.</summary>
public sealed partial class PathView : UserControl
{
    /// <summary>Creates the page over the shared Environment section.</summary>
    public PathView()
    {
        Section = App.GetService<EnvironmentViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The section: one reading shared with the Variables page.</summary>
    public EnvironmentViewModel Section { get; }

    /// <summary>This page's own state.</summary>
    public PathHealthViewModel ViewModel => Section.Path;

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await Section.RefreshAsync();

    private async void ReviewFixes_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ViewModel.PlanFixes() is { } plan)
            {
                await EnvironmentFlow.ReviewAndSaveAsync(XamlRoot, plan);
            }
        }
        catch (ArgumentException exception)
        {
            // Two ticked fixes that cannot be combined; say so rather than crash.
            Section.Status = exception.Message;
        }
    }
}
