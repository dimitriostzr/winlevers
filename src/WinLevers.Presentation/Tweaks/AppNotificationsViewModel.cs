using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Tweaks;

/// <summary>An app that may send notifications, with its switch.</summary>
public sealed partial class NotificationAppRow : ObservableObject
{
    internal NotificationAppRow(AppNotificationEntry entry, string name)
    {
        Entry = entry;
        Name = name;
        On = entry.Enabled;
    }

    /// <summary>What Windows records.</summary>
    public AppNotificationEntry Entry { get; }

    /// <summary>Its name, as far as it can be told.</summary>
    public string Name { get; }

    /// <summary>"Last notified 2026-11-03 · Microsoft.WindowsStore_8wekyb3d8bbwe!App".</summary>
    public string Detail => (Entry.LastNotifiedUtc is { } last ? $"Last notified {last.ToLocalTime():yyyy-MM-dd}" : "No notification recorded") + $" · {Entry.Id}";

    /// <summary>Whether its notifications are to be on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged))]
    public partial bool On { get; set; }

    /// <summary>Whether the switch differs from what Windows has now.</summary>
    public bool IsChanged => On != Entry.Enabled;
}

/// <summary>The Notifications page: each app that has sent notifications, switched on or off as one previewed, undoable batch.</summary>
/// <remarks>
/// Windows lists an app here once it has sent a notification, the same list
/// Settings → Notifications shows. The switches for all notifications, the
/// lock screen and sounds are tweaks, in the Notifications group.
/// </remarks>
public sealed partial class AppNotificationsViewModel(IRegistry registry, ISettingStore store, ShellViewModel shell) : ObservableObject, IReportable
{
    private const string Push = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";

    private List<NotificationAppRow> _all = [];

    /// <summary>The apps the search lets through, by name.</summary>
    public ObservableCollection<NotificationAppRow> Rows { get; } = [];

    /// <summary>Narrows by name or id.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Counts, and what is chosen.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>A warning when every notification is off, which outranks the switches here.</summary>
    [ObservableProperty]
    public partial string AllOffNote { get; set; } = string.Empty;

    /// <summary>Whether any switch differs from Windows.</summary>
    public bool HasChanges => _all.Any(r => r.IsChanged);

    /// <inheritdoc/>
    public string ReportTitle => "Notifications from apps";

    /// <inheritdoc/>
    public string ReportSlug => "notifications";

    /// <summary>Reads the apps and their switches again; choices not applied are dropped.</summary>
    public void Refresh()
    {
        var packages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var programs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var app in shell.Scan.Rows.Select(r => r.App))
        {
            if (app.PackageFamilyName is { } family)
            {
                packages.TryAdd(family, app.DisplayName);
            }

            foreach (var path in app.ExecutablePaths)
            {
                programs.TryAdd(path[(path.LastIndexOf('\\') + 1)..], app.DisplayName);
            }
        }

        _all = [.. AppNotifications.Read(registry)
            .Select(e => new NotificationAppRow(e, AppNotifications.NameFor(e.Id, f => packages.GetValueOrDefault(f), x => programs.GetValueOrDefault(x))))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)];

        foreach (var row in _all)
        {
            row.PropertyChanged += (_, _) => Describe();
        }

        AllOffNote = registry.GetValue(RegistryHive.CurrentUser, Push, "ToastEnabled")?.AsInteger() == 0
            ? "All notifications are off (the \"No notifications at all\" tweak, or Settings), so none of these show whatever their switch says."
            : string.Empty;

        Apply();
    }

    /// <summary>Turns every app shown on or off.</summary>
    public void SetAll(bool on)
    {
        foreach (var row in Rows)
        {
            row.On = on;
        }
    }

    /// <summary>The batch that makes the switches so.</summary>
    public BatchPlan Plan() => AppNotifications.Plan(_all.Where(r => r.IsChanged).Select(r => (r.Entry.Id, r.Name, r.On)), store);

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Notifications from apps",
        "Every app Windows keeps notification settings for, and whether its notifications are on.",
        ["App", "Notifications", "Last notified", "App id"],
        [.. _all.Select(r => (IReadOnlyList<string>)[r.Name, r.Entry.Enabled ? "On" : "Off", r.Entry.LastNotifiedUtc?.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty, r.Entry.Id])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    partial void OnSearchChanged(string value) => Apply();

    private void Apply()
    {
        var text = Search.Trim();
        Rows.Clear();

        foreach (var row in _all.Where(r => text.Length == 0
            || r.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || r.Entry.Id.Contains(text, StringComparison.OrdinalIgnoreCase)))
        {
            Rows.Add(row);
        }

        Describe();
    }

    private void Describe()
    {
        var off = _all.Count(r => !r.Entry.Enabled);
        var changes = _all.Count(r => r.IsChanged);
        Status = $"{_all.Count} apps · {off} off" + (changes == 0 ? string.Empty : changes == 1 ? " · 1 change chosen" : $" · {changes} changes chosen");
        OnPropertyChanged(nameof(HasChanges));
    }
}
