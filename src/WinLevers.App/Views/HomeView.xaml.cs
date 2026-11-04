using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Home;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Views;

/// <summary>The Home page: the whole app at a glance, with a way into each area.</summary>
public sealed partial class HomeView : UserControl
{
    /// <summary>Creates the page.</summary>
    public HomeView()
    {
        ViewModel = App.GetService<HomeViewModel>();
        Shortcuts = App.GetService<Shortcuts>();
        Live = App.GetService<WinLevers.Presentation.SystemInfo.LiveLoad>();
        InitializeComponent();
    }

    /// <summary>The page's state.</summary>
    public HomeViewModel ViewModel { get; }

    /// <summary>The pages pinned to Home.</summary>
    public Shortcuts Shortcuts { get; }

    /// <summary>The last minute of processor, memory and network use.</summary>
    public WinLevers.Presentation.SystemInfo.LiveLoad Live { get; }

    private void Shortcut_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string key)
        {
            Shortcuts.Open(key);
        }
    }

    private void RemoveShortcut_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string key)
        {
            Shortcuts.Remove(key);
        }
    }

    // Built when opened: one submenu per area, its pages inside as the
    // sidebar orders them, the ones on Home already ticked; clicking one
    // pins or unpins it.
    private void AddShortcutMenu_Opening(object sender, object e)
    {
        AddShortcutMenu.Items.Clear();

        foreach (var area in Shortcuts.All())
        {
            var submenu = new MenuFlyoutSubItem { Text = area.Key };

            foreach (var (page, pinned) in area)
            {
                var item = new ToggleMenuFlyoutItem { Text = page.Title, Tag = page.Key, IsChecked = pinned, Icon = new FontIcon { Glyph = page.Glyph } };
                ToolTipService.SetToolTip(item, pinned ? "On Home: click to take it off" : "Pin to Home");
                item.Click += (_, _) =>
                {
                    if (pinned)
                    {
                        Shortcuts.Remove(page.Key);
                    }
                    else
                    {
                        Shortcuts.Add(page.Key);
                    }
                };
                submenu.Items.Add(item);
            }

            AddShortcutMenu.Items.Add(submenu);
        }
    }

    private static void Open(LensKind kind) => App.GetService<ShellViewModel>().Show(kind);

    // Tiles and attention items carry the page they open in their tag.
    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LensKind kind)
        {
            Open(kind);
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await ViewModel.CheckForUpdatesAsync();

    private void OpenUpdates_Click(object sender, RoutedEventArgs e) => Open(LensKind.Updates);

    private void OpenSystem_Click(object sender, RoutedEventArgs e) => Open(LensKind.SystemInfo);

    private void OpenLog_Click(object sender, RoutedEventArgs e) => Open(LensKind.UpdateLog);

    private void OpenHistory_Click(object sender, RoutedEventArgs e) => Open(LensKind.History);

    private void OpenOverview_Click(object sender, RoutedEventArgs e) => Open(LensKind.FirewallExposure);

    private async void FullReport_Click(object sender, RoutedEventArgs e)
    {
        FullReportButton.IsEnabled = false;
        FullReportLabel.Text = "Reading everything…";

        try
        {
            await ReportExport.FullAsync(XamlRoot);
        }
        finally
        {
            FullReportLabel.Text = "Full report";
            FullReportButton.IsEnabled = true;
        }
    }
}
