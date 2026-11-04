using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Data.Journal;
using WinLevers.Data.Snapshots;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.ViewModels;
using WinLevers.Presentation.Privacy;
using WinLevers.Presentation.Updates;
using WinLevers.Presentation;
using WinLevers.Presentation.Lock;

namespace WinLevers.App.Views;

/// <summary>Preferences, and where this app keeps its records.</summary>
public sealed partial class SettingsView : UserControl
{
    private readonly UiSettingsStore _settings;
    private readonly Features _features;
    private readonly List<FeatureRow> _featureRows = [];
    private bool _loading;

    /// <summary>Creates the view.</summary>
    public SettingsView()
    {
        _settings = App.GetService<UiSettingsStore>();
        _features = App.GetService<Features>();

        InitializeComponent();

        _loading = true;
        ThemeBox.SelectedIndex = _settings.Current.Theme switch
        {
            AppTheme.Light => 1,
            AppTheme.Dark => 2,
            _ => 0,
        };
        SidebarBox.SelectedIndex = (int)_settings.Current.Sidebar;
        AlternateRowsSwitch.IsOn = _settings.Current.AlternateRowShading;
        TintDeniedSwitch.IsOn = _settings.Current.TintDeniedRows;

        var notify = _settings.Current.Notifications;
        NotifyUpdateEach.IsChecked = notify.UpdateEach;
        NotifyUpdateRun.IsChecked = notify.UpdateRun;
        NotifyUpdateFailed.IsChecked = notify.UpdateFailed;
        NotifyChangesApplied.IsChecked = notify.ChangesApplied;
        NotifyChangesFailed.IsChecked = notify.ChangesFailed;
        NotifyFirewallOff.IsChecked = notify.FirewallOff;
        NotifyNewKeyboard.IsChecked = notify.NewKeyboard;
        NotifyUninstallRun.IsChecked = notify.UninstallRun;
        NotifyOnlyInBackground.IsOn = notify.OnlyInBackground;
        CloseAppsSwitch.IsOn = _settings.Current.CloseAppsAfterUpdate;
        SearchEngineBox.SelectedIndex = (int)_settings.Current.SearchEngine;
        LockOnStartSwitch.IsOn = _settings.Current.Lock.LockOnStart;
        AutoLockBox.SelectedItem = AutoLockBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => (string)i.Tag == _settings.Current.Lock.AutoLockMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture))
            ?? AutoLockBox.Items[0];
        DescribeLock();
        BuildFeatures();
        _loading = false;

        JournalPath.Text = $"Journal: {SqliteApplyJournal.DefaultPath}";
        SnapshotPath.Text = $"Snapshots: {JsonSnapshotStore.DefaultRoot}";
        LogPath.Text = $"Logs: {AppDiagnostics.Directory}";

        // Say how machine-wide changes will be made before the user meets a
        // UAC prompt, and that the app itself never holds the rights.
        ElevationText.Text = App.GetService<ShellViewModel>().IsElevated
            ? "Running as administrator, so machine-wide changes are made here, without a "
              + "separate prompt."
            : "WinLevers runs without administrator rights. A batch that changes a machine-wide "
              + "setting asks for administrator approval once, and a short-lived helper makes "
              + "just those changes and exits. It never takes ownership of a key it was not "
              + "given access to.";
    }

    // One card per area, as Windows' own Settings draws them: the area's
    // icon, name and what it holds, its switch on the right. An area with
    // pages of its own opens to show a switch per page. Home, Settings and
    // About have nothing to switch, so they are not listed; History lists
    // its pages, which can go, under a header that says it stays on.
    private void BuildFeatures()
    {
        var shell = App.GetService<ShellViewModel>();

        foreach (var area in shell.MainSections.Concat(shell.FooterSections))
        {
            var pages = ShellViewModel.FixedPages.Where(p => SectionViewModel.Of(p.Kind) == area.Kind).ToList();
            var optional = pages.Count > 1 ? pages.Where(p => Features.CanTurnOff(p.Kind)).ToList() : [];

            if (!Features.CanTurnOff(area.Kind) && optional.Count == 0)
            {
                continue;
            }

            var row = new FeatureRow(area.Kind, optional.Count == pages.Count, optional.Count);
            var header = new Grid { ColumnSpacing = 16, MinHeight = 44 };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            header.Children.Add(new FontIcon { Glyph = area.Glyph, FontSize = 18, VerticalAlignment = VerticalAlignment.Center });

            var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = area.Title, FontSize = 14 });
            row.Subtitle = new TextBlock { Style = TextStyle("RowSecondaryTextStyle"), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None };
            words.Children.Add(row.Subtitle);
            Grid.SetColumn(words, 1);
            header.Children.Add(words);

            if (Features.CanTurnOff(area.Kind))
            {
                var toggle = Switch(area.Title);
                toggle.Toggled += (_, _) =>
                {
                    if (!_loading)
                    {
                        _features.Set(area.Kind, toggle.IsOn);
                        ShowFeatures();
                    }
                };
                row.Switch = toggle;
                Grid.SetColumn(toggle, 2);
                header.Children.Add(toggle);
            }
            else
            {
                var always = new TextBlock { Text = "Always on", Style = TextStyle("RowSecondaryTextStyle"), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(always, 2);
                header.Children.Add(always);
            }

            if (optional.Count == 0)
            {
                // Nothing to open: a plain card the height of an expander's header.
                FeatureList.Children.Add(new Border
                {
                    Style = BorderStyle("CardBorderStyle"),
                    Padding = new Thickness(16, 10, 16, 10),
                    CornerRadius = new CornerRadius(4),
                    Child = header,
                });
            }
            else
            {
                var list = new StackPanel();

                for (var i = 0; i < optional.Count; i++)
                {
                    var (kind, pageTitle) = optional[i];
                    var line = new Grid { ColumnSpacing = 16, MinHeight = 40, Padding = new Thickness(34, 4, 0, 4) };
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    // A hairline between pages, as Settings has between the
                    // rows of an expanded card.
                    if (i > 0)
                    {
                        line.BorderThickness = new Thickness(0, 1, 0, 0);
                        line.BorderBrush = Hairline;
                    }

                    line.Children.Add(new TextBlock { Text = pageTitle, VerticalAlignment = VerticalAlignment.Center });

                    var toggle = Switch($"{area.Title}: {pageTitle}");
                    toggle.Toggled += (_, _) =>
                    {
                        if (!_loading)
                        {
                            _features.Set(kind, toggle.IsOn);
                            ShowFeatures();
                        }
                    };
                    Grid.SetColumn(toggle, 1);
                    line.Children.Add(toggle);

                    row.Pages.Add((kind, toggle));
                    list.Children.Add(line);
                }

                FeatureList.Children.Add(new Expander
                {
                    Header = header,
                    Content = list,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(16, 4, 16, 4),
                });
            }

            _featureRows.Add(row);
        }

        ShowFeatures();
    }

    // Puts every switch in step with what is saved, and says under each
    // area what is on.
    private void ShowFeatures()
    {
        var wasLoading = _loading;
        _loading = true;

        try
        {
            foreach (var row in _featureRows)
            {
                var areaOn = _features.IsOn(row.Area);

                if (row.Switch is not null)
                {
                    row.Switch.IsOn = areaOn;
                }

                var pagesOn = row.Pages.Count(p => _features.IsPageSwitchOn(p.Page));

                foreach (var (page, toggle) in row.Pages)
                {
                    var on = _features.IsPageSwitchOn(page);
                    toggle.IsOn = on;

                    // An area whose every page can be turned off keeps its
                    // last one: an area with no pages is the area switch's job.
                    var last = row.AllPagesOptional && on && pagesOn == 1;
                    toggle.IsEnabled = areaOn && !last;
                    ToolTipService.SetToolTip(toggle, last ? "The area's last page: turn the area off instead" : null);
                }

                row.Subtitle!.Text = !areaOn ? $"{Blurb(row.Area)} · Off"
                    : row.PageCount == 0 || pagesOn == row.PageCount ? Blurb(row.Area)
                    : $"{Blurb(row.Area)} · {row.PageCount - pagesOn} of {row.PageCount} pages off";
            }

            var off = _features.OffCount;
            FeaturesSummary.Text = off == 0 ? "Everything is on." : off == 1 ? "1 area or page is off." : $"{off} areas and pages are off.";
            AllOnButton.IsEnabled = off > 0;
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private void AllOn_Click(object sender, RoutedEventArgs e)
    {
        _features.TurnAllOn();
        ShowFeatures();
    }

    // What each area holds, in a line, so a name like "Tasks" is not a guess.
    private static string Blurb(AppSection area) => area switch
    {
        AppSection.SystemInfo => "Hardware, Windows, addresses and live load",
        AppSection.Storage => "What takes disk space, and cleaning it up",
        AppSection.Permissions => "App permissions, the privacy advisor and battery settings",
        AppSection.Environment => "Environment variables, PATH and profiles",
        AppSection.Tweaks => "Windows tweaks and services, power, notifications and .reg import",
        AppSection.Profiles => "Sets of settings to keep, send to someone and apply",
        AppSection.Startup => "What starts at sign-in, services and shell extensions",
        AppSection.Tasks => "Every scheduled task",
        AppSection.Firewall => "Who can reach this PC, live connections, rules and packages",
        AppSection.Defender => "Microsoft Defender's status, scans, detections and log",
        AppSection.Network => "Scanner, tools, DNS, hosts file, Wi-Fi and known networks",
        AppSection.Devices => "Every device, USB history and Bluetooth",
        AppSection.Programs => "Installed and removed apps, and default apps",
        AppSection.Updates => "App, Store and Windows updates, their log and what they changed",
        AppSection.Logs => "Windows' event logs",
        AppSection.History => "What WinLevers changed, and undoing it",
        _ => string.Empty,
    };

    private static ToggleSwitch Switch(string name)
    {
        var toggle = new ToggleSwitch { OnContent = "On", OffContent = "Off", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, name);
        return toggle;
    }

    // Styles whose setters use theme resources, so what they draw follows a
    // theme change the way markup does.
    private static Style? TextStyle(string key) => Application.Current.Resources.TryGetValue(key, out var style) ? style as Style : null;

    private static Style? BorderStyle(string key) => TextStyle(key);

    // Neutral grey at low alpha, which reads on either theme without
    // following it, like the rows' hover colour.
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush Hairline = new(Microsoft.UI.ColorHelper.FromArgb(0x26, 0x80, 0x80, 0x80));

    private sealed class FeatureRow(AppSection area, bool allPagesOptional, int pageCount)
    {
        public AppSection Area { get; } = area;

        public bool AllPagesOptional { get; } = allPagesOptional;

        public int PageCount { get; } = pageCount;

        public ToggleSwitch? Switch { get; set; }

        public TextBlock? Subtitle { get; set; }

        public List<(LensKind Page, ToggleSwitch Switch)> Pages { get; } = [];
    }

    private void DescribeLock()
    {
        var has = App.GetService<AppLock>().HasPasscode;

        LockStatus.Text = has ? "A passcode is set." : "No passcode is set, so WinLevers never locks.";
        SetPasscodeButton.Content = has ? "Change passcode" : "Set a passcode";
        RemovePasscodeButton.Visibility = has ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        AutoLockBox.IsEnabled = has;
        LockOnStartSwitch.IsEnabled = has;
        (App.Shell as MainWindow)?.LockSettingsChanged();
    }

    private async void SetPasscode_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var appLock = App.GetService<AppLock>();
        var current = new PasswordBox { Header = "Current passcode" };
        var next = new PasswordBox { Header = $"New passcode, at least {AppLock.MinimumLength} characters" };
        var again = new PasswordBox { Header = "New passcode again" };
        var panel = new StackPanel { Spacing = 10, MinWidth = 340 };

        if (appLock.HasPasscode)
        {
            panel.Children.Add(current);
        }

        panel.Children.Add(next);
        panel.Children.Add(again);

        var dialog = new ContentDialog
        {
            Title = appLock.HasPasscode ? "Change passcode" : "Set a passcode",
            Content = panel,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var problem = next.Password != again.Password
            ? "The two new passcodes are not the same."
            : appLock.SetPasscode(current.Password, next.Password);

        if (problem is not null)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Passcode not saved", problem);
        }

        DescribeLock();
    }

    private async void RemovePasscode_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        var current = new PasswordBox { Header = "Current passcode", MinWidth = 340 };
        var dialog = new ContentDialog
        {
            Title = "Remove passcode",
            Content = current,
            PrimaryButtonText = "Remove",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(XamlRoot);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        if (App.GetService<AppLock>().RemovePasscode(current.Password) is { } problem)
        {
            await FileDialogs.MessageAsync(XamlRoot, "Passcode not removed", problem);
        }

        DescribeLock();
    }

    private void AutoLock_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || AutoLockBox.SelectedItem is not ComboBoxItem { Tag: string minutes })
        {
            return;
        }

        _settings.Current.Lock.AutoLockMinutes = int.Parse(minutes, System.Globalization.CultureInfo.InvariantCulture);
        _settings.Save();
    }

    private void LockOnStart_Toggled(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.Current.Lock.LockOnStart = LockOnStartSwitch.IsOn;
        _settings.Save();
    }

    private void Sidebar_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SidebarBox.SelectedIndex < 0)
        {
            return;
        }

        _settings.Current.Sidebar = (SidebarStyle)SidebarBox.SelectedIndex;
        _settings.Save();
        (App.Shell as MainWindow)?.ApplySidebarStyle();
    }

    private void SearchEngine_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SearchEngineBox.SelectedIndex < 0)
        {
            return;
        }

        _settings.Current.SearchEngine = (SearchEngine)SearchEngineBox.SelectedIndex;
        _settings.Save();
    }

    // Each tab is a panel of cards; the selected one is shown.
    /// <summary>Opens a tab by its panel's name, such as "FeaturesTab".</summary>
    internal void ShowTab(string panel) =>
        SettingsTabs.SelectedItem = SettingsTabs.Items.FirstOrDefault(i => i.Tag as string == panel) ?? SettingsTabs.SelectedItem;

    private void SettingsTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var selected = sender.SelectedItem?.Tag as string;

        foreach (var panel in new[] { GeneralTab, FeaturesTab, SecurityTab, NotificationsTab, UpdatesTab, StorageTab })
        {
            panel.Visibility = panel.Name == selected ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        }
    }

    // Read at each event by the notifier, so a change applies at once.
    private void Notify_Changed(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var notify = _settings.Current.Notifications;
        notify.UpdateEach = NotifyUpdateEach.IsChecked == true;
        notify.UpdateRun = NotifyUpdateRun.IsChecked == true;
        notify.UpdateFailed = NotifyUpdateFailed.IsChecked == true;
        notify.ChangesApplied = NotifyChangesApplied.IsChecked == true;
        notify.ChangesFailed = NotifyChangesFailed.IsChecked == true;
        notify.FirewallOff = NotifyFirewallOff.IsChecked == true;
        notify.NewKeyboard = NotifyNewKeyboard.IsChecked == true;
        notify.UninstallRun = NotifyUninstallRun.IsChecked == true;
        notify.OnlyInBackground = NotifyOnlyInBackground.IsOn;
        _settings.Save();
    }

    private void CloseApps_Toggled(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.Current.CloseAppsAfterUpdate = CloseAppsSwitch.IsOn;
        _settings.Save();
        App.GetService<UpdatesViewModel>().CloseLaunchedApps = CloseAppsSwitch.IsOn;
    }

    private void Rows_Toggled(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.Current.AlternateRowShading = AlternateRowsSwitch.IsOn;
        _settings.Current.TintDeniedRows = TintDeniedSwitch.IsOn;
        _settings.Save();

        // Pushed into the view models, which re-shade their rows themselves.
        var shell = App.GetService<ShellViewModel>();
        shell.AlternateRows = AlternateRowsSwitch.IsOn;
        shell.TintDenied = TintDeniedSwitch.IsOn;
        RowShading.Shade = AlternateRowsSwitch.IsOn;
        RowShading.Refresh();
        App.GetService<HistoryViewModel>().AlternateRows = AlternateRowsSwitch.IsOn;
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.Current.Theme = ThemeBox.SelectedIndex switch
        {
            1 => AppTheme.Light,
            2 => AppTheme.Dark,
            _ => AppTheme.System,
        };

        _settings.Save();

        // Applied to the window's root, so the change lands everywhere at once
        // rather than on this page only. The popup layer is the exception: it
        // keeps the theme the application launched with; see App.LaunchTheme.
        if (XamlRoot?.Content is Microsoft.UI.Xaml.FrameworkElement root)
        {
            root.RequestedTheme = _settings.Current.Theme.ToLiveElementTheme();
        }

        // ThemeResource bindings follow the root on their own. Converter-supplied
        // brushes do not, so the view models re-raise them.
        App.GetService<ShellViewModel>().NotifyThemeChanged();
        App.GetService<HistoryViewModel>().Refresh();
        App.GetService<DashboardViewModel>().Refresh();
        App.GetService<PrivacyAdvisorViewModel>().Refresh();
    }
}
