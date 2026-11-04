using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Power;

namespace WinLevers.App.Views;

/// <summary>The Power page.</summary>
public sealed partial class PowerView : UserControl
{
    /// <summary>Creates the page.</summary>
    public PowerView()
    {
        ViewModel = App.GetService<PowerViewModel>();
        InitializeComponent();
        Export.Source = ViewModel;
    }

    /// <summary>The page's state.</summary>
    public PowerViewModel ViewModel { get; }

    /// <summary>Reads the plan each time the page is shown: Settings may have changed it since.</summary>
    public void Show() => ViewModel.Refresh();

    private void Reset_Click(object sender, RoutedEventArgs e) => ViewModel.Refresh();

    // The boxes show the choice one way and report a pick here. A box reused
    // for another row reports nothing selected while it takes the new row's
    // list; that is not a pick, and is ignored rather than written back while
    // the box is still changing, which Windows refuses.
    private void Choice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { Tag: WinLevers.Presentation.Power.PowerChoice choice, SelectedIndex: >= 0 and var index } && index != choice.Index)
        {
            choice.Index = index;
        }
    }

    // The same gate as every change: plan, preview, apply, then read again.
    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var result = await PreviewFlow.RunAsync(XamlRoot, ViewModel.Plan());

        if (result is null)
        {
            return;
        }

        ViewModel.Refresh();
        await PreviewFlow.ShowOutcomeAsync(XamlRoot, result);
    }
}
