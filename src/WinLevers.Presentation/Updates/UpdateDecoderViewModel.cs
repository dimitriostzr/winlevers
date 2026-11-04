using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Levers;
using WinLevers.Core.Programs;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Updates;

/// <summary>One entry of Windows Update's history.</summary>
public sealed record InstalledUpdateRow(InstalledUpdate Update)
{
    /// <summary>"2026-10-29 03:12".</summary>
    public string WhenText => Update.When.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"Windows", "Driver", "Defender", "Other".</summary>
    public string KindText => Update.Kind.ToString();

    /// <summary>"Installed", "Failed", "Removed".</summary>
    public string ResultText => (Update.Uninstall, Update.Succeeded) switch
    {
        (true, true) => "Removed",
        (_, true) => "Installed",
        _ => "Failed",
    };

    /// <summary>How the result is drawn.</summary>
    public StateTone ResultTone => Update.Succeeded ? StateTone.Muted : StateTone.Negative;
}

/// <summary>A setting WinLevers set that holds something else now, as a row to tick.</summary>
public sealed partial class DriftRow(SettingDrift drift, DateTimeOffset? lastUpdate) : ObservableObject
{
    /// <summary>The drift.</summary>
    public SettingDrift Drift { get; } = drift;

    /// <summary>Ticked to put it back.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; } = true;

    /// <summary>The app or tweak it belongs to.</summary>
    public string Title => Drift.Op.AppDisplayName;

    /// <summary>What setting, and for whom.</summary>
    public string Setting => $"{Drift.Op.Target}{(Drift.Op.Address.Name.Length > 0 ? $" · {Drift.Op.Address.Name}" : string.Empty)}{(Drift.Op.Scope == LeverScope.Machine ? " · everyone" : string.Empty)}";

    /// <summary>What WinLevers wrote, and when.</summary>
    public string Set => $"{ValueText.Of(Drift.Op.NewValue)} on {Drift.SetUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    /// <summary>What it holds now.</summary>
    public string Now => ValueText.Of(Drift.Now);

    /// <summary>Whether an update has been installed since WinLevers set it, so it may be what reset it.</summary>
    public bool AfterUpdate { get; } = lastUpdate is { } update && update > drift.SetUtc;

    /// <summary>"An update came after" or "Changed by something else".</summary>
    public string Cause => AfterUpdate ? "An update has come since" : "Changed since";
}

/// <summary>An app WinLevers uninstalled that is back.</summary>
public sealed record ReturnedRow(ReturnedApp App)
{
    /// <summary>What it is called.</summary>
    public string Name => App.Program.Name;

    /// <summary>"Removed 2026-10-01 · now 1.2.3".</summary>
    public string Detail => $"Removed {App.RemovedUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                            (App.Program.Version is { Length: > 0 } version ? $" · back as {version}" : " · back") +
                            (App.Program.Publisher is { Length: > 0 } publisher ? $" · {publisher}" : string.Empty);
}

/// <summary>A startup item new since the last update.</summary>
public sealed record NewStartupRow(StartupItem Item)
{
    /// <summary>What it is called.</summary>
    public string Name => Item.Name;

    /// <summary>Where it starts from and what it runs.</summary>
    public string Detail => $"{Item.Kind} · {Item.Command}";
}

/// <summary>
/// The What updates changed page: Windows Update's recent history, and,
/// against what WinLevers knows, what has changed since: settings it set
/// that moved, apps it removed that are back, new startup items, defaults
/// and environment variables changed.
/// </summary>
/// <remarks>
/// Windows does not say what an update changed, only that it ran; this page
/// compares what WinLevers recorded with what is there now and puts the
/// update dates beside it, and says "may" rather than claiming the cause.
/// </remarks>
public sealed partial class UpdateDecoderViewModel(
    IUpdateHistory history,
    Func<IEnumerable<JournaledWrite>> journal,
    ISettingStore store,
    IUpdateLog uninstalls,
    IProgramInventory programs,
    Func<IReadOnlyList<StartupItem>> startup,
    IStartupHistoryStore startupHistory,
    Func<int>? defaultsChanged = null,
    Func<int>? environmentChanged = null) : ObservableObject, IReportable
{
    /// <summary>How far back the history is listed.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(45);

    /// <summary>The recent updates, newest first.</summary>
    public ObservableCollection<InstalledUpdateRow> Updates { get; } = [];

    /// <summary>Settings WinLevers set that hold something else now.</summary>
    public ObservableCollection<DriftRow> Drifts { get; } = [];

    /// <summary>Apps WinLevers uninstalled that are installed again.</summary>
    public ObservableCollection<ReturnedRow> Returned { get; } = [];

    /// <summary>Startup items that appeared since the last update.</summary>
    public ObservableCollection<NewStartupRow> NewStartup { get; } = [];

    /// <summary>The last Windows or driver update installed, not counting Defender's daily intelligence or Store apps.</summary>
    [ObservableProperty]
    public partial DateTimeOffset? LastUpdate { get; set; }

    /// <summary>The page in a sentence.</summary>
    [ObservableProperty]
    public partial string Headline { get; set; } = "Reading Windows Update's history…";

    /// <summary>Defaults and environment, which have their own pages.</summary>
    [ObservableProperty]
    public partial string Elsewhere { get; set; } = string.Empty;

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    /// <summary>Whether no read is under way.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>Whether any setting moved.</summary>
    [ObservableProperty]
    public partial bool HasDrifts { get; set; }

    /// <summary>Whether any removed app is back.</summary>
    [ObservableProperty]
    public partial bool HasReturned { get; set; }

    /// <summary>Whether any startup item is new.</summary>
    [ObservableProperty]
    public partial bool HasNewStartup { get; set; }

    /// <inheritdoc/>
    public string ReportTitle => "What updates changed";

    /// <inheritdoc/>
    public string ReportSlug => "update-changes";

    /// <summary>Reads everything again.</summary>
    public async Task RefreshAsync(DateTimeOffset? now = null)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;

        try
        {
            var clock = now ?? DateTimeOffset.UtcNow;
            var updates = await history.ReadAsync(200);
            var installed = (await programs.ReadAsync()).Programs;
            var items = await Task.Run(startup);

            Updates.Clear();

            foreach (var update in updates.Where(u => u.When >= clock - Window))
            {
                Updates.Add(new InstalledUpdateRow(update));
            }

            LastUpdate = updates
                .Where(u => u.Succeeded && !u.Uninstall && u.Kind is InstalledUpdateKind.Windows or InstalledUpdateKind.Driver)
                .Select(u => (DateTimeOffset?)u.When)
                .Max();

            Drifts.Clear();

            foreach (var drift in UpdateDecoder.Drift(journal(), store))
            {
                Drifts.Add(new DriftRow(drift, LastUpdate));
            }

            Returned.Clear();

            foreach (var app in UpdateDecoder.Returned(uninstalls.Read(), installed))
            {
                Returned.Add(new ReturnedRow(app));
            }

            NewStartup.Clear();

            if (LastUpdate is { } since)
            {
                foreach (var item in UpdateDecoder.NewStartup(items, startupHistory.Load(), since))
                {
                    NewStartup.Add(new NewStartupRow(item));
                }
            }

            HasDrifts = Drifts.Count > 0;
            HasReturned = Returned.Count > 0;
            HasNewStartup = NewStartup.Count > 0;

            var elsewhere = new List<string>();

            if (defaultsChanged?.Invoke() is > 0 and var defaults)
            {
                elsewhere.Add($"{Count(defaults, "default app", "default apps")} changed: see Apps › Default apps.");
            }

            if (environmentChanged?.Invoke() is > 0 and var variables)
            {
                elsewhere.Add($"{Count(variables, "environment variable", "environment variables")} changed: see Environment › Changes and profiles.");
            }

            Elsewhere = string.Join(" ", elsewhere);
            Headline = Sum(clock);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The batch that writes the ticked settings back to what WinLevers set.</summary>
    public BatchPlan PlanPutBack() => UpdateDecoder.PutBack(Drifts.Where(d => d.IsTicked).Select(d => d.Drift));

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Settings changed since WinLevers set them",
        "Each setting WinLevers wrote that holds something else now.",
        ["App", "Setting", "WinLevers set", "Now", "Update since"],
        [.. Drifts.Select(d => (IReadOnlyList<string>)[d.Title, d.Setting, d.Set, d.Now, d.AfterUpdate ? "yes" : "no"])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        new ReportTable(
            "Windows Update history",
            $"The last {Window.Days} days.",
            ["When", "Update", "Kind", "Result"],
            [.. Updates.Select(u => (IReadOnlyList<string>)[u.WhenText, u.Update.Title, u.KindText, u.ResultText])]),
        CsvTable(),
        new ReportTable(
            "Uninstalled apps that are back",
            "Apps WinLevers uninstalled that are installed again.",
            ["App", "Detail"],
            [.. Returned.Select(r => (IReadOnlyList<string>)[r.Name, r.Detail])]),
        new ReportTable(
            "New startup items",
            "Startup items first seen since the last update.",
            ["Item", "Detail"],
            [.. NewStartup.Select(s => (IReadOnlyList<string>)[s.Name, s.Detail])]),
    ];

    private string Sum(DateTimeOffset now)
    {
        if (LastUpdate is not { } last)
        {
            return Updates.Count == 0
                ? "Windows Update's history could not be read, or is empty. What WinLevers set is still compared below."
                : "No Windows or driver update installed recently.";
        }

        var days = (int)(now - last).TotalDays;
        var when = days switch
        {
            0 => "today",
            1 => "yesterday",
            _ => $"{days} days ago",
        };

        var found = new List<string>();

        if (Drifts.Count > 0)
        {
            found.Add($"{Count(Drifts.Count, "setting", "settings")} WinLevers set changed back");
        }

        if (Returned.Count > 0)
        {
            found.Add($"{Count(Returned.Count, "removed app", "removed apps")} back");
        }

        if (NewStartup.Count > 0)
        {
            found.Add($"{Count(NewStartup.Count, "new startup item", "new startup items")}");
        }

        return $"The last update was installed {when}, {last.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}. " +
               (found.Count == 0 ? "Nothing WinLevers keeps track of has changed." : string.Join(", ", found) + ".");
    }

    private static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
}
