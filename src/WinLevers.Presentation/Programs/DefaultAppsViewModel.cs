using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Programs;
using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.Programs;

/// <summary>A group of defaults under one heading.</summary>
public sealed class DefaultAppGroup(string key, IEnumerable<DefaultApp> rows) : List<DefaultApp>(rows)
{
    /// <summary>The heading.</summary>
    public string Key { get; } = key;
}

/// <summary>The Default apps page: which app opens each file type and link, changing one through Windows' chooser, and what changed since last time.</summary>
/// <remarks>
/// WinLevers only reads defaults. Windows 11 blocks other programs writing
/// them, so a change goes through the chooser Windows itself shows, which
/// records "Always use this app" properly.
/// </remarks>
public sealed partial class DefaultAppsViewModel(IDefaultApps apps, IDefaultAppsSeenStore seen) : ObservableObject, IReportable
{
    private IReadOnlyList<DefaultApp> _all = [];

    /// <summary>The defaults the filters let through, by group.</summary>
    public ObservableCollection<DefaultAppGroup> Groups { get; } = [];

    /// <summary>Defaults that changed since WinLevers last looked.</summary>
    public ObservableCollection<DefaultAppChange> Changes { get; } = [];

    /// <summary>Whether any did.</summary>
    [ObservableProperty]
    public partial bool HasChanges { get; set; }

    /// <summary>Narrows to types or apps containing this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether every file type you chose a default for is listed, not just the everyday ones.</summary>
    [ObservableProperty]
    public partial bool ShowAllChosen { get; set; }

    /// <summary>The counts, or what happened.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string ReportTitle => "Default apps";

    /// <inheritdoc/>
    public string ReportSlug => "default-apps";

    /// <summary>Reads the defaults and compares them with the copy kept last time; the first time, keeps one.</summary>
    public void Refresh()
    {
        var types = DefaultAppTypes.Common.ToList();

        if (ShowAllChosen)
        {
            types.AddRange(apps.ChosenTypes().Where(t => types.All(c => !string.Equals(c.Type, t, StringComparison.OrdinalIgnoreCase))).Order().Select(t => (t, "Other types you chose")));
        }

        _all = apps.Read(types);
        var before = seen.Load();

        Changes.Clear();

        if (before is null)
        {
            Remember();
        }
        else
        {
            foreach (var change in DefaultAppTypes.Changes(before, _all))
            {
                Changes.Add(change);
            }
        }

        HasChanges = Changes.Count > 0;
        Apply();
        Status = HasChanges
            ? $"{(Changes.Count == 1 ? "1 default" : $"{Changes.Count} defaults")} changed since you last looked: an update or an installer may have reset them."
            : $"{_all.Count} types · {_all.Count(a => a.ProgId is not null)} chosen by you, the rest decided by Windows";
    }

    /// <summary>Takes the defaults as they are now as the copy to compare with next time.</summary>
    public void Remember()
    {
        var merged = (seen.Load() ?? new Dictionary<string, string>()).ToDictionary(StringComparer.OrdinalIgnoreCase);

        foreach (var app in _all)
        {
            merged[app.Type] = app.AppName;
        }

        seen.Save(merged);
        Changes.Clear();
        HasChanges = false;
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Default apps",
        "Which app opens each file type and link.",
        ["Type", "Group", "App", "Program", "Chosen by"],
        [.. _all.Select(a => (IReadOnlyList<string>)[a.Type, a.Group, a.AppName, a.AppPath ?? string.Empty, a.ProgId is null ? "Windows" : "You"])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    partial void OnSearchChanged(string value) => Apply();

    partial void OnShowAllChosenChanged(bool value) => Refresh();

    private void Apply()
    {
        var text = Search.Trim();
        Groups.Clear();

        foreach (var group in _all
            .Where(a => text.Length == 0 || a.Type.Contains(text, StringComparison.OrdinalIgnoreCase) || a.AppName.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .GroupBy(a => a.Group))
        {
            Groups.Add(new DefaultAppGroup(group.Key, group));
        }
    }
}
