using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.App.Views;
using WinLevers.Presentation;
using WinLevers.Presentation.Lock;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.SystemInfo;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App;

/// <summary>The main window: sidebar, grid, and the two other views.</summary>
public sealed partial class MainWindow : Window
{
    private readonly UiSettingsStore _settings;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _liveTimer;

    // The window's bounds are followed as they change, not read on the way
    // out. By the time Closed runs the window is being torn down, and bounds
    // read then cannot be trusted; these are what gets saved.
    private WindowPlacement? _normalBounds;
    private bool _isMaximized;

    // The launch gate is shown once per window, from Loaded. Loaded can fire
    // again — a theme change re-templates the tree — and a second gate over
    // an app the user is already using would be nonsense.
    private bool _disclaimerShown;

    // Set while the tabs are rebuilt or moved to follow the open page, so
    // the tabs' own selection event does not open a page in return.
    private bool _syncingTabs;

    private const double MinPagesWidth = 200;
    private const double MaxPagesWidth = 560;
    private double _pagesWidthAtDragStart;

    private readonly AppLock _lock;
    private readonly DispatcherTimer _idleCheck = new() { Interval = TimeSpan.FromSeconds(10) };

    /// <summary>Creates the window and runs the first scan.</summary>
    public MainWindow()
    {
        ViewModel = App.GetService<ShellViewModel>();
        _settings = App.GetService<UiSettingsStore>();
        _lock = App.GetService<AppLock>();

        InitializeComponent();

        Title = AppInfo.Name;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        ElevationNote.Visibility = ViewModel.IsElevated ? Visibility.Visible : Visibility.Collapsed;
        ShowVersion();

        ApplyTheme();
        SetWindowIcon();
        SetUpPagesSplitter();
        SetUpLock();

        // Notifications can stay quiet while this window is in front, where
        // the page already shows what happened.
        Activated += (_, e) => App.IsInFront = e.WindowActivationState != WindowActivationState.Deactivated;
        RestoreWindowPlacement();
        TrackWindowPlacement();

        // Turning an area on or off in Settings rebuilds the pages; the
        // column's selection and the tabs are put back to match.
        ViewModel.PagesChanged += (_, _) =>
        {
            ShowSection();
            ApplySidebarStyle();
        };

        // On Automatic the column redraws itself smaller as the window gets
        // shorter, rather than scrolling.
        SectionsArea.SizeChanged += (_, _) => ApplySidebarStyle();

        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.SelectedLens))
            {
                ShowViewForLens();
            }
            else if (e.PropertyName == nameof(ShellViewModel.SelectedSection))
            {
                ShowSection();
            }
        };

        // The first scan runs before the window is shown rather than on a
        // background thread: every view below it needs the lens list, and an
        // empty sidebar that fills in a moment later reads as a broken app.
        ViewModel.Rescan();
        ShowSection();
        ShowViewForLens();

        // Shown from Loaded rather than the constructor: a ContentDialog needs
        // a XamlRoot, and the root has none until the window's content is up.
        RootGrid.Loaded += async (_, _) => await ShowStartupDisclaimerAsync();
    }

    // The number in the title bar; the build it came from on hover, as on About.
    private void ShowVersion()
    {
        var assembly = typeof(App).Assembly;
        var informational = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(assembly)?.InformationalVersion;
        var version = assembly.GetName().Version?.ToString();

        VersionNote.Text = AppInfo.ShortVersion(informational, version);
        ToolTipService.SetToolTip(VersionNote, AppInfo.DescribeVersion(informational, version));
    }

    // The style the left-most column is drawn in; null until first drawn.
    private SidebarStyle? _sidebarShown;

    /// <summary>The Settings page, for the screenshots to open a tab of it.</summary>
    internal SettingsView SettingsPage => SettingsView;

    /// <summary>The shell's state, shared by every view in the window.</summary>
    public ShellViewModel ViewModel { get; }

    /// <summary>Re-reads the machine after a change made outside WinLevers.</summary>
    public void Rescan()
    {
        ViewModel.Rescan();
        HistoryView.Refresh();
        DashboardView.Refresh();
        PrivacyView.Refresh();

        if (ViewModel.SelectedLens?.Kind is LensKind.Variables or LensKind.Path)
        {
            _ = VariablesView.Section.RefreshAsync();
        }
    }

    private void Rescan_Click(object sender, RoutedEventArgs e) => Rescan();

    private void Lock_Click(object sender, RoutedEventArgs e) => _lock.Lock();

    private void LockShortcut_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        _lock.Lock();
        args.Handled = true;
    }

    /// <summary>Shows the Lock button once a passcode is set or removed in Settings.</summary>
    public void LockSettingsChanged()
    {
        LockButton.Visibility = _lock.HasPasscode ? Visibility.Visible : Visibility.Collapsed;
        ApplySidebarStyle();
    }

    /// <summary>Draws the left-most column in the style chosen in Settings; on Automatic, in the roomiest one whose areas fit the window's height.</summary>
    public void ApplySidebarStyle()
    {
        var locks = LockButton.Visibility == Visibility.Visible;
        var items = ViewModel.VisibleMainSections.Count + ViewModel.VisibleFooterSections.Count + (locks ? 1 : 0);

        // The column's own padding, and the gap above the Lock button, hold no area.
        var room = SectionsArea.ActualHeight - SectionsArea.Padding.Top - SectionsArea.Padding.Bottom - (locks ? 4 : 0);
        var style = SidebarLayout.Resolve(_settings.Current.Sidebar, room, items);

        if (style == _sidebarShown)
        {
            return;
        }

        _sidebarShown = style;

        var template = (DataTemplate)RootGrid.Resources[style switch
        {
            SidebarStyle.Compact => "SectionTemplateCompact",
            SidebarStyle.IconsOnly => "SectionTemplateIcons",
            _ => "SectionTemplate",
        }];

        SectionList.ItemTemplate = template;
        FooterList.ItemTemplate = template;
        SectionsColumn.Width = new GridLength(SidebarLayout.ColumnWidth(style));

        // The Lock button is drawn like an area, so it takes the same size.
        LockLabel.Visibility = style == SidebarStyle.IconsOnly ? Visibility.Collapsed : Visibility.Visible;
        LockButton.Height = SidebarLayout.ItemHeight(style) - 2;
    }

    // The lock screen covers the window and the page behind is taken out of
    // the tree's reach, so neither the pointer nor the Tab key gets to it.
    // Any input postpones the automatic lock; a timer checks every ten seconds.
    private void SetUpLock()
    {
        void Show()
        {
            var locked = _lock.IsLocked;
            LockScreen.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
            MainArea.Visibility = locked ? Visibility.Collapsed : Visibility.Visible;

            if (locked)
            {
                LockScreen.Prepare();
            }
        }

        _lock.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppLock.IsLocked))
            {
                Show();
            }
        };

        RootGrid.AddHandler(UIElement.PointerMovedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => _lock.Touch()), true);
        RootGrid.AddHandler(UIElement.KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler((_, _) => _lock.Touch()), true);
        _idleCheck.Tick += (_, _) => _lock.Tick();
        _idleCheck.Start();

        _lock.OnStart();
        LockSettingsChanged();
        Show();
    }

    // One-way plus this, rather than two-way. When the search box filters the
    // selected lens out of the list, the list reports a null selection, and a
    // two-way binding would push that null into the view model and throw the
    // user off the page they were reading.
    private void LensList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is LensViewModel lens)
        {
            ViewModel.SelectedLens = lens;
        }
    }

    // Both lists of the left-most column report here. A selection made by
    // ShowSection below to keep them in step is the open section already,
    // and is ignored.
    private void SectionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is SectionViewModel section && section != ViewModel.SelectedSection)
        {
            ViewModel.ShowSection(section);
        }
    }

    // The open section is highlighted in whichever list holds it and in no
    // other; the middle column shows only for a section with pages to pick,
    // and the scan tools only for the per-app section that scans.
    private void ShowSection()
    {
        var section = ViewModel.SelectedSection;

        SectionList.SelectedItem = ViewModel.VisibleMainSections.Contains(section) ? section : null;
        FooterList.SelectedItem = ViewModel.VisibleFooterSections.Contains(section) ? section : null;

        var column = section.HasPages && !section.UsesTabs;
        PagesColumn.Visibility = column ? Visibility.Visible : Visibility.Collapsed;
        PagesSplitter.Visibility = PagesColumn.Visibility;
        PermissionsTools.Visibility = section.Kind == AppSection.Permissions ? Visibility.Visible : Visibility.Collapsed;

        BuildTabs(section);
    }

    // One tab per page of an area with few pages; none otherwise.
    private void BuildTabs(SectionViewModel section)
    {
        _syncingTabs = true;

        try
        {
            PageTabs.Items.Clear();

            if (section.UsesTabs)
            {
                foreach (var lens in ViewModel.VisibleLenses)
                {
                    PageTabs.Items.Add(new SelectorBarItem
                    {
                        Text = lens.Title,
                        Icon = new FontIcon { Glyph = lens.Glyph },
                        Tag = lens,
                    });
                }
            }

            PageTabs.Visibility = section.UsesTabs ? Visibility.Visible : Visibility.Collapsed;
            SyncTabs();
        }
        finally
        {
            _syncingTabs = false;
        }
    }

    private void SyncTabs()
    {
        var wasSyncing = _syncingTabs;
        _syncingTabs = true;

        try
        {
            PageTabs.SelectedItem = PageTabs.Items.FirstOrDefault(i => i.Tag == ViewModel.SelectedLens);
        }
        finally
        {
            _syncingTabs = wasSyncing;
        }
    }

    private void PageTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (!_syncingTabs && sender.SelectedItem?.Tag is LensViewModel lens && lens != ViewModel.SelectedLens)
        {
            ViewModel.SelectedLens = lens;
        }
    }

    // The width is applied as the strip moves and saved when the drag ends.
    private void SetUpPagesSplitter()
    {
        PagesColumn.Width = Math.Clamp(_settings.Current.PagesColumnWidth, MinPagesWidth, MaxPagesWidth);

        PagesSplitter.PointerPressed += (_, _) => _pagesWidthAtDragStart = PagesColumn.ActualWidth;
        PagesSplitter.Dragged += (_, dx) => PagesColumn.Width = Math.Clamp(_pagesWidthAtDragStart + dx, MinPagesWidth, MaxPagesWidth);
        PagesSplitter.DragFinished += (_, _) =>
        {
            _settings.Current.PagesColumnWidth = PagesColumn.Width;
            _settings.Save();
        };
    }

    // Samples once a second while System or Home is open, and not at all
    // otherwise: WinLevers runs nothing in the background.
    private void LiveTicker(bool on)
    {
        if (on && _liveTimer is null)
        {
            var live = App.GetService<LiveLoad>();
            live.Start();

            _liveTimer = DispatcherQueue.CreateTimer();
            _liveTimer.Interval = TimeSpan.FromSeconds(1);
            _liveTimer.Tick += (_, _) => live.Tick();
            _liveTimer.Start();
        }
        else if (!on && _liveTimer is not null)
        {
            _liveTimer.Stop();
            _liveTimer = null;
        }
    }

    private void ShowViewForLens()
    {
        var kind = ViewModel.SelectedLens?.Kind ?? LensKind.AllApps;

        AppsView.Visibility = kind is LensKind.Lever or LensKind.AllApps
            ? Visibility.Visible
            : Visibility.Collapsed;

        SyncTabs();

        // Read every time it is shown: it summarises pages that change.
        HomeView.Visibility = kind == LensKind.Home ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.Home)
        {
            _ = HomeView.ViewModel.RefreshAsync();
        }

        HistoryView.Visibility = kind == LensKind.History ? Visibility.Visible : Visibility.Collapsed;

        // Read every time they are shown: both grow while the app runs.
        JournalView.Visibility = kind == LensKind.Journal ? Visibility.Visible : Visibility.Collapsed;
        AppLogView.Visibility = kind == LensKind.AppLog ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.Journal)
        {
            _ = JournalView.ViewModel.RefreshAsync();
        }

        if (kind == LensKind.AppLog)
        {
            _ = AppLogView.ViewModel.RefreshAsync();
        }

        // Lists the logs and reads the default filters once; after that,
        // reading is the user's to ask for.
        LogsView.Visibility = kind == LensKind.EventLogs ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.EventLogs)
        {
            _ = LogsView.ShowAsync();
        }

        // Read the first time it is opened; Check again reads it afresh.
        SystemInfoView.Visibility = kind == LensKind.SystemInfo ? Visibility.Visible : Visibility.Collapsed;

        // The live charts sample only while a page that shows them is open;
        // Home shows them only while System is on.
        LiveTicker(kind is LensKind.SystemInfo || (kind is LensKind.Home && ViewModel.Features.IsOn(LensKind.SystemInfo)));

        if (kind == LensKind.SystemInfo)
        {
            _ = SystemInfoView.ShowAsync();
        }

        SettingsView.Visibility = kind == LensKind.Settings ? Visibility.Visible : Visibility.Collapsed;
        AboutView.Visibility = kind == LensKind.About ? Visibility.Visible : Visibility.Collapsed;
        DashboardView.Visibility = kind == LensKind.Dashboard ? Visibility.Visible : Visibility.Collapsed;
        PrivacyView.Visibility = kind == LensKind.Privacy ? Visibility.Visible : Visibility.Collapsed;
        VariablesView.Visibility = kind == LensKind.Variables ? Visibility.Visible : Visibility.Collapsed;
        PathView.Visibility = kind == LensKind.Path ? Visibility.Visible : Visibility.Collapsed;
        EnvProfilesView.Visibility = kind == LensKind.EnvProfiles ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.EnvProfiles)
        {
            EnvProfilesView.Show();
        }

        TweaksView.Visibility = kind == LensKind.Tweaks ? Visibility.Visible : Visibility.Collapsed;
        RegImportView.Visibility = kind == LensKind.RegImport ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.Tweaks)
        {
            TweaksView.Show();
        }

        // Power is read each time: Settings may have changed the plan since.
        PowerView.Visibility = kind == LensKind.Power ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.Power)
        {
            PowerView.Show();
        }

        // Both read each time: Settings may have changed them since.
        AppNotificationsView.Visibility = kind == LensKind.AppNotifications ? Visibility.Visible : Visibility.Collapsed;
        KnownNetworksView.Visibility = kind == LensKind.KnownNetworks ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.AppNotifications)
        {
            AppNotificationsView.Show();
        }

        if (kind == LensKind.KnownNetworks)
        {
            _ = KnownNetworksView.ViewModel.RefreshAsync();
        }

        ProfilesLibraryView.Visibility = kind == LensKind.ProfilesLibrary ? Visibility.Visible : Visibility.Collapsed;
        ProfileEditorView.Visibility = kind == LensKind.ProfileEditor ? Visibility.Visible : Visibility.Collapsed;
        ProfileApplyView.Visibility = kind == LensKind.ProfileApply ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.ProfilesLibrary)
        {
            ProfilesLibraryView.Show();
        }

        if (kind == LensKind.ProfileEditor)
        {
            _ = ProfileEditorView.ShowAsync();
        }

        var startup = kind is LensKind.StartupSignIn or LensKind.StartupTasks or LensKind.StartupServices or LensKind.StartupShell;
        StartupView.Visibility = startup ? Visibility.Visible : Visibility.Collapsed;

        // Read once, the first time a Startup page is opened: checking every
        // signature takes seconds, so switching pages only filters.
        if (startup)
        {
            _ = StartupView.ShowAsync(kind);
        }

        FirewallRulesView.Visibility = kind == LensKind.FirewallRules ? Visibility.Visible : Visibility.Collapsed;
        FirewallPackagesView.Visibility = kind == LensKind.FirewallPackages ? Visibility.Visible : Visibility.Collapsed;

        // Both pages share one read, made the first time either is opened.
        if (kind is LensKind.FirewallRules or LensKind.FirewallPackages)
        {
            _ = FirewallRulesView.ShowAsync();
        }

        FirewallExposureView.Visibility = kind == LensKind.FirewallExposure ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.FirewallExposure)
        {
            _ = FirewallExposureView.ShowAsync();
        }

        // Sampled only while shown: WinLevers does nothing in the background.
        ConnectionsView.Visibility = kind == LensKind.FirewallConnections ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.FirewallConnections)
        {
            ConnectionsView.Shown();
        }
        else
        {
            ConnectionsView.Hidden();
        }

        UsbHistoryView.Visibility = kind == LensKind.UsbHistory ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.UsbHistory)
        {
            _ = UsbHistoryView.ShowAsync();
        }

        BluetoothView.Visibility = kind == LensKind.Bluetooth ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.Bluetooth)
        {
            _ = BluetoothView.ShowAsync();
        }

        // Defender is read the first time any of its pages opens; scans wait for a button.
        DefenderView.Visibility = kind == LensKind.DefenderOverview ? Visibility.Visible : Visibility.Collapsed;
        DefenderDetectionsView.Visibility = kind == LensKind.DefenderDetections ? Visibility.Visible : Visibility.Collapsed;
        DefenderEventsView.Visibility = kind == LensKind.DefenderEvents ? Visibility.Visible : Visibility.Collapsed;

        if (kind is LensKind.DefenderOverview or LensKind.DefenderDetections or LensKind.DefenderEvents)
        {
            _ = DefenderView.ViewModel.ShowAsync();
        }

        // The small tools read what they show each time they open; anything
        // that changes the PC waits for its button.
        DnsView.Visibility = kind == LensKind.NetworkDns ? Visibility.Visible : Visibility.Collapsed;
        HostsView.Visibility = kind == LensKind.NetworkHosts ? Visibility.Visible : Visibility.Collapsed;
        WifiView.Visibility = kind == LensKind.NetworkWifi ? Visibility.Visible : Visibility.Collapsed;
        SpaceView.Visibility = kind == LensKind.StorageSpace ? Visibility.Visible : Visibility.Collapsed;
        CleanupView.Visibility = kind == LensKind.StorageCleanup ? Visibility.Visible : Visibility.Collapsed;
        RestorePointsView.Visibility = kind == LensKind.RestorePoints ? Visibility.Visible : Visibility.Collapsed;
        AllDevicesView.Visibility = kind == LensKind.AllDevices ? Visibility.Visible : Visibility.Collapsed;

        switch (kind)
        {
            case LensKind.NetworkDns:
                DnsView.Show();
                break;
            case LensKind.NetworkHosts:
                HostsView.Show();
                break;
            case LensKind.NetworkWifi:
                WifiView.Show();
                break;
            case LensKind.StorageCleanup:
                _ = CleanupView.ShowAsync();
                break;
            case LensKind.RestorePoints:
                RestorePointsView.Show();
                break;
            case LensKind.AllDevices:
                _ = AllDevicesView.ShowAsync();
                break;
        }

        // The scanner lists networks when shown and scans only on its button.
        ScannerView.Visibility = kind == LensKind.NetworkScanner ? Visibility.Visible : Visibility.Collapsed;
        NetToolsView.Visibility = kind == LensKind.NetworkTools ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.NetworkScanner)
        {
            ScannerView.Show();
        }

        // The list is read the first time; the Removed page every time, as
        // it grows while the app runs.
        ProgramsView.Visibility = kind == LensKind.Programs ? Visibility.Visible : Visibility.Collapsed;
        RemovedAppsView.Visibility = kind == LensKind.ProgramsRemoved ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.Programs)
        {
            _ = ProgramsView.ShowAsync();
        }

        DefaultAppsView.Visibility = kind == LensKind.DefaultApps ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.DefaultApps)
        {
            DefaultAppsView.Show();
        }

        if (kind == LensKind.ProgramsRemoved)
        {
            RemovedAppsView.ViewModel.Refresh();
        }

        UpdatesView.Visibility = kind == LensKind.Updates ? Visibility.Visible : Visibility.Collapsed;

        // Checked the first time only: asking winget and Windows Update takes
        // a while, and "Check again" is there for later.
        if (kind == LensKind.Updates)
        {
            _ = UpdatesView.ShowAsync();
        }

        // Read every time it is shown: a run on the other page adds to it.
        UpdateLogView.Visibility = kind == LensKind.UpdateLog ? Visibility.Visible : Visibility.Collapsed;
        UpdateDecoderView.Visibility = kind == LensKind.UpdateChanges ? Visibility.Visible : Visibility.Collapsed;

        if (kind == LensKind.UpdateChanges)
        {
            UpdateDecoderView.Show();
        }

        if (kind == LensKind.UpdateLog)
        {
            _ = UpdateLogView.ViewModel.RefreshAsync();
        }

        // Read when shown, like History: a variable may have been changed by
        // an installer, or undone from History, since the page was last open.
        if (kind is LensKind.Variables or LensKind.Path)
        {
            _ = VariablesView.Section.RefreshAsync();
        }

        // Both read the journal, so they are refreshed when shown rather than
        // on every write, which would make Apply pay for a page nobody is on.
        if (kind == LensKind.History)
        {
            HistoryView.Refresh();
        }

        if (kind == LensKind.Dashboard)
        {
            DashboardView.Refresh();
        }

        if (kind == LensKind.Privacy)
        {
            PrivacyView.Refresh();
        }
    }

    /// <summary>Puts the risk notice in front of the user before anything else.</summary>
    /// <remarks>
    /// Fails closed. Anything other than the primary button — Esc, the close
    /// button, a dialog that could not be shown at all — closes the window,
    /// which for the only window in the process ends the app. A user who did
    /// not tick the box, or never saw it, has not accepted the risk, and this
    /// app writes to other applications' registry keys.
    /// </remarks>
    private async Task ShowStartupDisclaimerAsync()
    {
        if (_disclaimerShown)
        {
            return;
        }

        _disclaimerShown = true;

        // The demo changes nothing on this PC, so it has no risk to accept;
        // with --screenshots it takes its pictures and closes.
        if (Demo.DemoMode.IsOn)
        {
            Title = $"{AppInfo.Name} (demo)";

            if (Demo.DemoMode.ScreenshotFolder is { } folder)
            {
                await Demo.Screenshots.TakeAsync(this, RootGrid, folder);
            }

            return;
        }

        // A dialog sits above the lock screen, so the notice waits for the
        // passcode when the app starts locked.
        await _lock.WhenUnlockedAsync();

        try
        {
            var dialog = new StartupDisclaimerDialog().In(RootGrid.XamlRoot);

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                // Profiles double-clicked while this window is open come
                // here, once the notice is accepted.
                SingleInstance.Listen(path => DispatcherQueue.TryEnqueue(async () =>
                {
                    Activate();
                    await _lock.WhenUnlockedAsync();
                    await ProfileFlow.OpenPathAsync(RootGrid.XamlRoot, path);
                }));

                if (App.ProfileToOpen is { } path)
                {
                    App.ProfileToOpen = null;
                    await ProfileFlow.OpenPathAsync(RootGrid.XamlRoot, path);
                }

                return;
            }
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("StartupDisclaimer", exception);
        }

        Close();
    }

    /// <summary>Applies the stored theme to the whole window.</summary>
    /// <remarks>
    /// Set on the root element rather than per page, so one assignment covers
    /// every view. <see cref="ElementTheme.Default"/> follows Windows live.
    /// </remarks>
    public void ApplyTheme()
    {
        RootGrid.RequestedTheme = _settings.Current.Theme.ToElementTheme();
    }

    /// <summary>Gives the taskbar button and Alt-Tab the app's own icon.</summary>
    /// <remarks>
    /// The exe carries the icon too, but a running window shows its window
    /// class's icon, which for WinUI is the generic one, until told otherwise.
    /// </remarks>
    private void SetWindowIcon()
    {
        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "WinLevers.ico"));
        }
        catch (Exception exception)
        {
            // Cosmetic. A missing icon is not a reason to fail to open.
            AppDiagnostics.Log("SetWindowIcon", exception);
        }
    }

    /// <summary>Puts the window where it was last closed, or somewhere sensible.</summary>
    private void RestoreWindowPlacement()
    {
        var saved = _settings.Current.Window;
        WindowPlacement placement;

        if (saved is { IsUsable: true })
        {
            // Fitted into the nearest display, so an unplugged monitor cannot
            // leave the window stranded off-screen with no way to reach it.
            var display = DisplayArea.GetFromRect(ToRect(saved), DisplayAreaFallback.Nearest);
            placement = saved.FitInto(ToScreenRect(display.WorkArea));
        }
        else
        {
            var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            placement = WindowPlacement.Default(ToScreenRect(display.WorkArea));
            placement.IsMaximized = saved?.IsMaximized ?? false;
        }

        MoveAndResize(placement);

        if (placement.IsMaximized && AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }
    }

    /// <summary>Moves the window, and once more if the move rescaled it.</summary>
    /// <remarks>
    /// The window is created at the primary display's scale. Landing on a
    /// display with a different scale makes Windows rescale it on arrival, so
    /// what was asked for and what it ended up with can differ; asking again
    /// from the new display lands exactly.
    /// </remarks>
    private void MoveAndResize(WindowPlacement placement)
    {
        var target = ToRect(placement);
        AppWindow.MoveAndResize(target);

        var position = AppWindow.Position;
        var size = AppWindow.Size;

        if (position.X != target.X || position.Y != target.Y || size.Width != target.Width || size.Height != target.Height)
        {
            AppWindow.MoveAndResize(target);
        }
    }

    /// <summary>Follows the window's bounds so closing has them to hand.</summary>
    private void TrackWindowPlacement()
    {
        RecordPlacement();

        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange || e.DidSizeChange || e.DidPresenterChange)
            {
                RecordPlacement();
            }
        };

        // Closing fires while the window is still whole; Closed is the
        // fallback for a close that skipped it. Both write the same data.
        AppWindow.Closing += (_, _) => SaveWindowPlacement();
        Closed += (_, _) => SaveWindowPlacement();
    }

    private void RecordPlacement()
    {
        var state = (AppWindow.Presenter as OverlappedPresenter)?.State ?? OverlappedPresenterState.Restored;

        switch (state)
        {
            case OverlappedPresenterState.Maximized:
                // The bounds belong to the screen, not to the window. Keep
                // the last un-maximised ones and remember only the flag.
                _isMaximized = true;
                break;

            case OverlappedPresenterState.Restored:
                _isMaximized = false;
                var position = AppWindow.Position;
                var size = AppWindow.Size;

                if (size.Width > 0 && size.Height > 0)
                {
                    _normalBounds = new WindowPlacement
                    {
                        X = position.X,
                        Y = position.Y,
                        Width = size.Width,
                        Height = size.Height,
                    };
                }

                break;

            // Minimised says nothing about what the window will be when it
            // comes back, so it changes nothing here.
        }
    }

    private void SaveWindowPlacement()
    {
        try
        {
            // No un-maximised bounds were ever seen, which happens when the
            // window opened maximised and stayed so: keep the ones on file.
            var bounds = _normalBounds ?? _settings.Current.Window ?? new WindowPlacement();

            _settings.Current.Window = new WindowPlacement
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.Width,
                Height = bounds.Height,
                IsMaximized = _isMaximized,
            };

            _settings.Save();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("SaveWindowPlacement", exception);
        }
    }

    private static global::Windows.Graphics.RectInt32 ToRect(WindowPlacement placement) =>
        new(placement.X, placement.Y, placement.Width, placement.Height);

    private static ScreenRect ToScreenRect(global::Windows.Graphics.RectInt32 rect) =>
        new(rect.X, rect.Y, rect.Width, rect.Height);
}
