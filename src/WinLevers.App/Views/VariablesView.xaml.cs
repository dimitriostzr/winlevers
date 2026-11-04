using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WinLevers.App.Services;
using WinLevers.Presentation.EnvVars;

namespace WinLevers.App.Views;

/// <summary>The Variables page: four lists, the selected variable in full, and New, Edit and Delete.</summary>
public sealed partial class VariablesView : UserControl
{
    /// <summary>Creates the page over the shared Environment section.</summary>
    public VariablesView()
    {
        Section = App.GetService<EnvironmentViewModel>();

        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The section: one reading shared with the PATH page.</summary>
    public EnvironmentViewModel Section { get; }

    /// <summary>This page's own state.</summary>
    public VariablesViewModel ViewModel => Section.Variables;

    private async void New_Click(object sender, RoutedEventArgs e) => await EditAsync(ViewModel.BeginNew());

    private async void Edit_Click(object sender, RoutedEventArgs e) => await EditAsync(ViewModel.BeginEdit());

    private async void List_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.CanModify)
        {
            await EditAsync(ViewModel.BeginEdit());
        }
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.PlanDelete() is { } plan)
        {
            await EnvironmentFlow.ReviewAndSaveAsync(XamlRoot, plan);
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await Section.RefreshAsync();

    // The editor only builds a change; the preview after it is what saves.
    private async Task EditAsync(VariableEditorViewModel? editor)
    {
        if (editor is null)
        {
            return;
        }

        var dialog = new VariableEditorDialog(editor).In(XamlRoot);

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && editor.BuildChange() is { } change)
        {
            await EnvironmentFlow.ReviewAndSaveAsync(XamlRoot, new([change]));
        }
    }
}
