using WinLevers.Core.Startup;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Startup;

/// <summary>The Startup pages as reports: the open page as filtered, or every page for the full report.</summary>
public sealed partial class StartupViewModel : IReportable
{
    private static readonly LensKind[] Pages = [LensKind.StartupSignIn, LensKind.StartupTasks, LensKind.StartupServices, LensKind.StartupShell];

    /// <inheritdoc/>
    public string ReportTitle => $"Startup: {Title.ToLowerInvariant()}";

    /// <inheritdoc/>
    public string ReportSlug => Page switch
    {
        LensKind.StartupTasks => "startup-tasks",
        LensKind.StartupServices => "startup-services",
        LensKind.StartupShell => "startup-shell-extensions",
        _ => "startup-sign-in",
    };

    /// <inheritdoc/>
    public ReportTable CsvTable()
    {
        var filters = new List<string>();

        if (HideMicrosoft)
        {
            filters.Add("items with a verified Microsoft signature are left out");
        }

        if (OnlyNew)
        {
            filters.Add("only items new since the previous check");
        }

        if (Search.Trim().Length > 0)
        {
            filters.Add($"only items matching \"{Search.Trim()}\"");
        }

        var intro = Status + (filters.Count > 0 ? ". Filtered: " + string.Join("; ", filters) + "." : ".");
        return Table(Title, intro, Rows);
    }

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    /// <summary>Reads the machine if no page has yet, without changing the open page.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Every page, leaving out what a verified Microsoft signature covers, for the full report.</summary>
    public IReadOnlyList<ReportTable> FullReportTables() =>
    [
        .. Pages.Select(page =>
        {
            var kinds = KindsOf(page);
            var all = _all.Where(r => kinds.Contains(r.Item.Kind)).ToList();
            var microsoft = all.Count(r => r.Item.IsMicrosoft);

            return Table(
                TitleOf(page),
                $"{all.Count} in all, {microsoft} with a verified Microsoft signature, which are left out here.",
                all.Where(r => !r.Item.IsMicrosoft));
        }),
    ];

    private static ReportTable Table(string title, string intro, IEnumerable<StartupRowViewModel> rows) => new(
        title,
        intro,
        ["Name", "State", "Where", "When it runs", "Runs", "File", "Signature", "Publisher", "Registered by", "Added", "First seen by WinLevers", "New"],
        [
            .. rows.Select(r => (IReadOnlyList<string>)
            [
                r.Name, r.StateLabel, r.Location, r.Trigger, r.Command, r.Item.ImagePath ?? string.Empty,
                r.SignatureLabel, r.Publisher, r.Item.Author ?? string.Empty, Report.Date(r.Item.AddedUtc),
                Report.Date(r.FirstSeen), r.IsNew ? "Yes" : string.Empty,
            ]),
        ]);

    private static StartupKind[] KindsOf(LensKind page) => page switch
    {
        LensKind.StartupTasks => [StartupKind.ScheduledTask],
        LensKind.StartupServices => [StartupKind.Service],
        LensKind.StartupShell => [StartupKind.ShellExtension],
        _ => [StartupKind.RunKey, StartupKind.StartupFolder],
    };

    private static string TitleOf(LensKind page) => page switch
    {
        LensKind.StartupTasks => "Scheduled tasks",
        LensKind.StartupServices => "Services",
        LensKind.StartupShell => "Shell extensions",
        _ => "At sign-in",
    };
}
