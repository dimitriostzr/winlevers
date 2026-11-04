using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.Filtering;
using WinLevers.Presentation.Scanning;
using WinLevers.Presentation.Settings;

namespace WinLevers.Presentation.ViewModels;

/// <summary>The main window: sidebar, grid, filters and selection.</summary>
/// <remarks>
/// Holds the one scan every lens is computed from, and the one row list every
/// filter is applied to. Selection lives on the rows rather than here, which is
/// what lets a user narrow by one lens, tick some apps, switch lens, tick more,
/// and edit all of them together.
/// </remarks>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly IRegistry _registry;
    private readonly ApplyService _apply;
    private readonly string? _systemRoot;
    private readonly TimeProvider _clock;

    private List<AppRowViewModel> _allRows = [];
    private IReadOnlySet<AppKey> _modified = new HashSet<AppKey>();

    /// <summary>Creates the shell over the machine it manages.</summary>
    /// <param name="registry">The registry to read and write.</param>
    /// <param name="apply">The apply and journal orchestration.</param>
    /// <param name="isElevated">Whether machine-scope levers can be written.</param>
    /// <param name="systemRoot">Where Windows lives, for flagging system apps.</param>
    /// <param name="clock">The clock the "recently used" filter counts back from.</param>
    /// <param name="features">Which areas and pages are on; all of them when not given.</param>
    public ShellViewModel(
        IRegistry registry,
        ApplyService apply,
        bool isElevated,
        string? systemRoot = null,
        TimeProvider? clock = null,
        Features? features = null)
    {
        _registry = registry;
        _apply = apply;
        _systemRoot = systemRoot;
        _clock = clock ?? TimeProvider.System;
        IsElevated = isElevated;
        Features = features ?? new Features();
        SelectedSection = MainSections[0];

        // The pages are rebuilt from the scan already held: turning an area
        // on or off reads nothing from the machine.
        Features.Changed += (_, _) => BuildLenses();
    }

    /// <summary>Whether this process can write machine scope.</summary>
    public bool IsElevated { get; }

    /// <summary>Which areas and pages the user has on.</summary>
    public Features Features { get; }

    /// <summary>Raised each time the pages are rebuilt: after a scan, and after an area or page is turned on or off.</summary>
    public event EventHandler? PagesChanged;

    /// <summary>The scan every lens and filter is computed from.</summary>
    public MachineScan Scan { get; private set; } = MachineScan.Empty;

    /// <summary>The sidebar, levers grouped and then the fixed entries.</summary>
    public ObservableCollection<LensViewModel> Lenses { get; } = [];

    /// <summary>The sidebar entries the search box leaves visible.</summary>
    /// <remarks>
    /// A second collection rather than a filter over <see cref="Lenses"/>, so
    /// the selected lens stays selected while it is scrolled out of the search:
    /// typing "cam" must not throw the user off the Bluetooth page.
    /// </remarks>
    public ObservableCollection<LensViewModel> VisibleLenses { get; } = [];

    /// <summary>The sidebar's search box.</summary>
    [ObservableProperty]
    public partial string LensSearch { get; set; } = string.Empty;

    /// <summary>The areas of the app, at the top of the left-most column.</summary>
    public IReadOnlyList<SectionViewModel> MainSections { get; } =
    [
        new(AppSection.Home, "Home", "Home", ""),
        new(AppSection.SystemInfo, "System", "System information", ""),
        new(AppSection.Storage, "Storage", "Storage", ""),
        new(AppSection.Permissions, "Privacy", "Privacy & permissions", ""),
        new(AppSection.Environment, "Environment", "Environment", ""),
        new(AppSection.Tweaks, "Tweaks", "Tweaks", ""),
        new(AppSection.Profiles, "Profiles", "Profiles", "\uE8F1"),
        new(AppSection.Startup, "Startup", "Startup", ""),
        new(AppSection.Tasks, "Tasks", "Scheduled tasks", ""),
        new(AppSection.Firewall, "Firewall", "Firewall", ""),
        new(AppSection.Defender, "Defender", "Microsoft Defender", ""),
        new(AppSection.Network, "Network", "Network", ""),
        new(AppSection.Devices, "Devices", "Devices", ""),
        new(AppSection.Programs, "Apps", "Installed apps", ""),
        new(AppSection.Updates, "Updates", "Updates", ""),
        new(AppSection.Logs, "Logs", "Event logs", ""),
    ];

    /// <summary>The entries that belong to the whole app, at the bottom of the left-most column.</summary>
    public IReadOnlyList<SectionViewModel> FooterSections { get; } =
    [
        new(AppSection.History, "History", "History", ""),
        new(AppSection.Settings, "Settings", "Settings", ""),
        new(AppSection.About, "About", "About", ""),
    ];

    /// <summary>The areas at the top of the column that are on and have a page to show.</summary>
    public ObservableCollection<SectionViewModel> VisibleMainSections { get; } = [];

    /// <summary>The areas at the bottom of the column that are on and have a page to show.</summary>
    public ObservableCollection<SectionViewModel> VisibleFooterSections { get; } = [];

    /// <summary>The pages other than the lever pages, in the order the column lists them.</summary>
    /// <remarks>
    /// The first four come before the lever pages, the rest after. Kept here
    /// rather than only in <see cref="BuildLenses"/> so Settings can name a
    /// page that is turned off, and so not among <see cref="Lenses"/>.
    /// </remarks>
    public static IReadOnlyList<(LensKind Kind, string Title)> FixedPages { get; } =
    [
        // First, so it is what the app opens on: the whole app at a glance.
        (LensKind.Home, "Home"),

        // The per-app area opens on its overview. All apps before the levers,
        // because thirty permissions below it would push it out of sight.
        (LensKind.Dashboard, "Overview"),
        (LensKind.Privacy, "Privacy advisor"),
        (LensKind.AllApps, "All apps"),

        (LensKind.Variables, "Variables"),
        (LensKind.Path, "PATH"),
        (LensKind.EnvProfiles, "Changes and profiles"),
        (LensKind.Tweaks, "Tweaks"),
        (LensKind.Power, "Power"),
        (LensKind.AppNotifications, "Notifications"),
        (LensKind.RegImport, "Import .reg"),
        (LensKind.ProfilesLibrary, "Saved profiles"),
        (LensKind.ProfileEditor, "Build or edit"),
        (LensKind.ProfileApply, "Review and apply"),
        (LensKind.StartupSignIn, "At sign-in"),
        (LensKind.StartupTasks, "Scheduled tasks"),
        (LensKind.StartupServices, "Services"),
        (LensKind.StartupShell, "Shell extensions"),
        (LensKind.FirewallExposure, "Overview"),
        (LensKind.FirewallConnections, "Connections"),
        (LensKind.FirewallRules, "Rules"),
        (LensKind.FirewallPackages, "Packages"),
        (LensKind.DefenderOverview, "Overview"),
        (LensKind.DefenderDetections, "Detections"),
        (LensKind.DefenderEvents, "Log"),
        (LensKind.NetworkScanner, "Scanner"),
        (LensKind.NetworkTools, "Tools"),
        (LensKind.NetworkDns, "DNS"),
        (LensKind.NetworkHosts, "Hosts"),
        (LensKind.NetworkWifi, "Wi-Fi"),
        (LensKind.KnownNetworks, "Networks"),
        (LensKind.StorageSpace, "Space"),
        (LensKind.StorageCleanup, "Cleanup"),
        (LensKind.AllDevices, "All devices"),
        (LensKind.UsbHistory, "USB history"),
        (LensKind.Bluetooth, "Bluetooth"),
        (LensKind.Programs, "Installed"),
        (LensKind.ProgramsRemoved, "Removed"),
        (LensKind.DefaultApps, "Default apps"),
        (LensKind.Updates, "Available"),
        (LensKind.UpdateLog, "Log"),
        (LensKind.UpdateChanges, "What changed"),
        (LensKind.EventLogs, "Event logs"),
        (LensKind.SystemInfo, "System information"),
        (LensKind.History, "History"),
        (LensKind.Journal, "Journal"),
        (LensKind.AppLog, "App log"),
        (LensKind.RestorePoints, "Restore points"),
        (LensKind.Settings, "Settings"),
        (LensKind.About, "About"),
    ];

    private const int PagesBeforeLevers = 4;

    /// <summary>The open section; the middle column lists its pages.</summary>
    [ObservableProperty]
    public partial SectionViewModel SelectedSection { get; set; }

    // The page last open in each section, by kind and lever, so returning to
    // a section lands where the user left it, across a rescan too.
    private readonly Dictionary<AppSection, (LensKind Kind, string? LeverId)> _lastPage = [];

    /// <summary>The rows the filters left visible, in the active lens.</summary>
    public ObservableCollection<AppRowViewModel> Rows { get; } = [];

    /// <summary>Which sidebar entry is active.</summary>
    [ObservableProperty]
    public partial LensViewModel? SelectedLens { get; set; }

    /// <summary>The free-text box above the grid.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Everything except the free text, which has its own property.</summary>
    [ObservableProperty]
    public partial AppFilter Filter { get; set; } = AppFilter.None;

    /// <summary>Whether a scan is running.</summary>
    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    /// <summary>Whether every second visible row is lightly shaded.</summary>
    [ObservableProperty]
    public partial bool AlternateRows { get; set; } = true;

    /// <summary>Whether a row denied under the active lens is tinted.</summary>
    [ObservableProperty]
    public partial bool TintDenied { get; set; } = true;

    /// <summary>Which column the grid is ordered by, and which way.</summary>
    [ObservableProperty]
    public partial TableSort Sort { get; set; } = TableSort.Default;

    /// <summary>The column headers as drawn, with the arrow on the sorted one.</summary>
    [ObservableProperty]
    public partial TableHeaders Headers { get; set; } = TableSort.Default.Headers("STATE");

    /// <summary>Sorts by a column, or flips the direction if it is the current one.</summary>
    public void SortBy(SortColumn column) => Sort = Sort.Toggle(column);

    /// <summary>How many apps are ticked, across every lens.</summary>
    public int SelectionCount => _allRows.Count(r => r.IsSelected);

    /// <summary>The selection bar's line.</summary>
    public string SelectionSummary =>
        SelectionCount == 1 ? "1 selected" : $"{SelectionCount} selected";

    /// <summary>Whether the selection bar should be visible at all.</summary>
    public bool HasSelection => SelectionCount > 0;

    /// <summary>The line under the grid: how much of the machine is shown.</summary>
    public string CountSummary => _allRows.Count == Rows.Count
        ? $"{Rows.Count} apps"
        : $"{Rows.Count} of {_allRows.Count} apps";

    /// <summary>The apps the user has ticked.</summary>
    public IReadOnlyList<AppIdentity> Selection =>
        [.. _allRows.Where(r => r.IsSelected).Select(r => r.App)];

    /// <summary>One button per value of the active lens, over the selection.</summary>
    /// <remarks>Empty on "All apps", which has no single lever to act on.</remarks>
    public IReadOnlyList<LensAction> LensActions { get; private set; } = [];

    /// <summary>Reads the machine and rebuilds the sidebar and the grid.</summary>
    /// <remarks>
    /// Drops the current selection, because the rows it referred to are gone.
    /// Silently carrying ticks across a rescan would let a user apply a change
    /// to an app they can no longer see, based on state read minutes ago.
    /// </remarks>
    public void Rescan()
    {
        IsScanning = true;

        try
        {
            Scan = MachineScan.Read(_registry, _systemRoot);
            _modified = _apply.ModifiedApps();
            _allRows = [.. Scan.Rows.Select(row => new AppRowViewModel(row))];

            // The grid ticks its own checkboxes, so the selection bar only
            // learns about a change if each row tells us. Subscribing here
            // keeps the view free of selection bookkeeping.
            foreach (var row in _allRows)
            {
                row.PropertyChanged += OnRowPropertyChanged;
            }

            BuildLenses();
            ApplyFilter();
            NotifySelectionChanged();
        }
        finally
        {
            IsScanning = false;
        }
    }

    /// <summary>Recomputes the visible rows from the current lens and filters.</summary>
    public void ApplyFilter()
    {
        var lens = SelectedLens?.Lever;
        var context = new FilterContext(lens, _modified, _clock.GetUtcNow());
        var filter = Filter with { Text = SearchText };

        Rows.Clear();
        Headers = Sort.Headers(lens is null ? "STATE" : lens.DisplayName.ToUpperInvariant());

        var visible = 0;

        foreach (var row in Ordered(_allRows, lens))
        {
            row.SetLens(lens);

            if (filter.Matches(row.Row, context))
            {
                row.Shade = ShadeFor(row, lens, visible++);
                Rows.Add(row);
            }
        }

        OnPropertyChanged(nameof(CountSummary));
    }

    // Denied wins over alternate: a red row is information, a grey one is a
    // reading aid, and the aid must not hide the information.
    private RowShade ShadeFor(AppRowViewModel row, ILever? lens, int index)
    {
        if (TintDenied && lens is not null
            && StateBadge.For(row.Row.StateOf(lens)).Tone == StateTone.Negative)
        {
            return RowShade.Denied;
        }

        return AlternateRows && index % 2 == 1 ? RowShade.Alternate : RowShade.None;
    }

    /// <summary>The rows in the chosen order, ties broken by name so it is stable.</summary>
    private IEnumerable<AppRowViewModel> Ordered(IEnumerable<AppRowViewModel> rows, ILever? lens)
    {
        var names = StringComparer.OrdinalIgnoreCase;

        // Never used sorts after every date whichever way the dates go: it is
        // an absence, not the oldest date there is.
        var start = Sort.Column == SortColumn.LastUsed
            ? rows.OrderBy(r => LastUsed(r, lens) is null)
            : rows.OrderBy(_ => 0);

        var ordered = Sort.Column switch
        {
            SortColumn.Publisher => Then(start, r => r.Row.App.Publisher ?? string.Empty, names),
            SortColumn.Type => Then(start, r => r.TypeLabel, names),
            SortColumn.State => Then(start, r => lens is null ? 0 : StateRank(r.Row.StateOf(lens), lens), Comparer<int>.Default),
            SortColumn.LastUsed => Then(start, r => LastUsed(r, lens) ?? DateTimeOffset.MinValue, Comparer<DateTimeOffset>.Default),
            _ => Then(start, r => r.DisplayName, names),
        };

        return ordered.ThenBy(r => r.DisplayName, names);
    }

    private IOrderedEnumerable<AppRowViewModel> Then<TKey>(
        IOrderedEnumerable<AppRowViewModel> rows, Func<AppRowViewModel, TKey> key, IComparer<TKey> comparer) =>
        Sort.Descending ? rows.ThenByDescending(key, comparer) : rows.ThenBy(key, comparer);

    private static DateTimeOffset? LastUsed(AppRowViewModel row, ILever? lens) =>
        lens is null ? null : row.Row.LastUsedOf(lens);

    // Set values in the order the lever offers them, then the states that
    // carry none: a permission column reads allowed, denied, not set.
    private static int StateRank(LeverState state, ILever lens)
    {
        switch (state.Kind)
        {
            case LeverStateKind.Set:
                for (var i = 0; i < lens.TargetableValues.Count; i++)
                {
                    if (lens.TargetableValues[i] == state.Value)
                    {
                        return i;
                    }
                }

                return 99;

            case LeverStateKind.NotSet:
                return 100;

            case LeverStateKind.Mixed:
                return 101;

            case LeverStateKind.Unrecognised:
                return 102;

            default:
                return 103;
        }
    }

    partial void OnSortChanged(TableSort value) => ApplyFilter();

    partial void OnAlternateRowsChanged(bool value) => ApplyFilter();

    partial void OnTintDeniedChanged(bool value) => ApplyFilter();

    /// <summary>Ticks every row the filters currently leave visible.</summary>
    /// <remarks>
    /// Visible rather than every row, so "select all" can never quietly include
    /// apps the user has filtered out and cannot see.
    /// </remarks>
    public void SelectAllVisible()
    {
        foreach (var row in Rows)
        {
            row.IsSelected = true;
        }

        NotifySelectionChanged();
    }

    /// <summary>Unticks everything, including rows the filters are hiding.</summary>
    public void ClearSelection()
    {
        foreach (var row in _allRows)
        {
            row.IsSelected = false;
        }

        NotifySelectionChanged();
    }

    /// <summary>Tells the shell a row's tick changed.</summary>
    public void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectionCount));
        OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(HasSelection));
        RecomputeLensActions();
    }

    /// <summary>The rows the grid is showing, as CSV with the columns it has.</summary>
    public string VisibleRowsCsv() =>
        Reporting.StatusReport.ToCsv(Scan, Rows.Select(r => r.Row), SelectedLens?.Lever);

    /// <summary>A file name for the grid export, naming the lens it came from.</summary>
    public string ExportFileName =>
        SelectedLens?.Lever is null
            ? "winlevers-all-apps"
            : $"winlevers-{SelectedLens.Lever.Id.Replace('.', '-')}";

    /// <summary>Opens bulk edit over the current selection.</summary>
    public BulkEditViewModel BeginBulkEdit() => new(Scan.Levers, Selection, IsElevated);

    /// <summary>Opens one app in full, for the per-app window.</summary>
    /// <remarks>
    /// Looked up in the current scan by key rather than taken from the row,
    /// so the window always shows the machine as last read even if the row
    /// it was opened from predates a rescan.
    /// </remarks>
    public AppDetailViewModel BeginAppDetail(AppRowViewModel row) =>
        new(Scan.Rows.FirstOrDefault(r => r.App.Key == row.App.Key) ?? row.Row, Scan.Levers, IsElevated);

    /// <summary>Re-raises every brush-backed binding after the theme changes.</summary>
    public void NotifyThemeChanged()
    {
        foreach (var row in _allRows)
        {
            row.NotifyThemeChanged();
        }

        RecomputeLensActions();
    }

    /// <summary>Opens bulk edit with one lever already set, from a selection-bar button.</summary>
    /// <remarks>
    /// The same panel and the same plan as the full edit, with one target
    /// filled in. The button saves two clicks; it does not get its own route
    /// to the registry, so it still cannot skip Preview.
    /// </remarks>
    public BulkEditViewModel BeginQuickEdit(LensAction action)
    {
        var panel = BeginBulkEdit();
        panel.Levers.Single(l => l.Lever.Id == action.Lever.Id).Target = action.Value;
        return panel;
    }

    private void RecomputeLensActions()
    {
        var lever = SelectedLens?.Lever;

        LensActions = lever is null
            ? []
            : LensAction.ForSelection(lever, [.. _allRows.Where(r => r.IsSelected).Select(r => r.Row)]);

        OnPropertyChanged(nameof(LensActions));
    }

    private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppRowViewModel.IsSelected))
        {
            NotifySelectionChanged();
        }
    }

    partial void OnSelectedLensChanged(LensViewModel? value)
    {
        if (value is not null)
        {
            _lastPage[value.Section] = (value.Kind, value.Lever?.Id);

            // A page chosen from another page, such as a dashboard tile that
            // opens a lever, brings its section with it.
            if (SelectedSection.Kind != value.Section)
            {
                SelectedSection = SectionFor(value.Section);
            }
        }

        ApplyFilter();
        RecomputeLensActions();
    }

    partial void OnSelectedSectionChanged(SectionViewModel value) => ApplyLensSearch();

    partial void OnLensSearchChanged(string value) => ApplyLensSearch();

    /// <summary>Opens a section, on the page that was open there last, or its first page.</summary>
    public void ShowSection(SectionViewModel section)
    {
        SelectedSection = section;

        var last = _lastPage.GetValueOrDefault(section.Kind);

        SelectedLens =
            Lenses.FirstOrDefault(l => l.Section == section.Kind && l.Kind == last.Kind && l.Lever?.Id == last.LeverId)
            ?? Lenses.FirstOrDefault(l => l.Section == section.Kind)
            ?? SelectedLens;
    }

    /// <summary>Chooses a lens by its lever, for a dashboard tile.</summary>
    public void ShowLens(ILever lever) =>
        SelectedLens = Lenses.FirstOrDefault(l => l.Lever?.Id == lever.Id) ?? SelectedLens;

    /// <summary>Chooses one of the fixed pages, for a button on another page.</summary>
    public void Show(LensKind kind) =>
        SelectedLens = Lenses.FirstOrDefault(l => l.Kind == kind) ?? SelectedLens;

    private SectionViewModel SectionFor(AppSection kind) =>
        MainSections.Concat(FooterSections).First(s => s.Kind == kind);

    private void ApplyLensSearch()
    {
        var text = LensSearch.Trim();

        VisibleLenses.Clear();

        foreach (var lens in Lenses)
        {
            if (lens.Section != SelectedSection.Kind)
            {
                continue;
            }

            // The fixed entries are always reachable; a search is for finding a
            // lever among thirty, not for hiding the way to the dashboard.
            if (text.Length == 0
                || lens.Lever is null
                || lens.Title.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                VisibleLenses.Add(lens);
            }
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnFilterChanged(AppFilter value) => ApplyFilter();

    private void BuildLenses()
    {
        var selectedId = SelectedLens?.Lever?.Id;
        var selectedKind = SelectedLens?.Kind;

        Lenses.Clear();

        // A page that is off, or in an area that is off, is not built at
        // all, so nothing can open it: not a Home tile, not a shortcut, not
        // a button on another page.
        void AddFixed(IEnumerable<(LensKind Kind, string Title)> pages)
        {
            foreach (var (kind, title) in pages)
            {
                if (Features.IsOn(kind))
                {
                    Lenses.Add(LensViewModel.Fixed(kind, title));
                }
            }
        }

        AddFixed(FixedPages.Take(PagesBeforeLevers));

        // Battery first, then permissions, matching the sidebar in the design.
        // Within a group the machine's own order is kept: it is alphabetical for
        // capabilities and meaningful for nothing else.
        LeverCategory? previous = null;

        foreach (var lever in Scan.Levers
            .Where(_ => Features.IsOn(LensKind.Lever))
            .OrderBy(l => l.Category == LeverCategory.Battery ? 0 : 1)
            .ThenBy(l => l.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            var lens = LensViewModel.For(lever);
            lens.Refresh(Scan);

            // The first lever of each category carries the group's header.
            if (lever.Category != previous)
            {
                lens.GroupTitle = lever.Category == LeverCategory.Battery ? "BATTERY" : "PERMISSIONS";
                previous = lever.Category;
            }

            Lenses.Add(lens);
        }

        AddFixed(FixedPages.Skip(PagesBeforeLevers));

        // An area shows in the column only while it has a page to open.
        ShowAreas(VisibleMainSections, MainSections);
        ShowAreas(VisibleFooterSections, FooterSections);

        ApplyLensSearch();

        // A rescan must not throw the user back to the top of the sidebar.
        SelectedLens =
            Lenses.FirstOrDefault(l => l.Lever?.Id == selectedId && selectedId is not null)
            ?? Lenses.FirstOrDefault(l => selectedId is null && l.Kind == selectedKind)
            ?? Lenses.FirstOrDefault();

        PagesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowAreas(ObservableCollection<SectionViewModel> visible, IReadOnlyList<SectionViewModel> all)
    {
        var shown = all.Where(s => Lenses.Any(l => l.Section == s.Kind)).ToList();

        // Left alone when nothing changed, so a rescan does not clear the
        // column's selection and refill it under the pointer.
        if (shown.SequenceEqual(visible))
        {
            return;
        }

        visible.Clear();

        foreach (var section in shown)
        {
            visible.Add(section);
        }
    }
}
