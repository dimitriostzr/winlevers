using WinLevers.Core.EnvVars;
using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.EnvVars;

/// <summary>The Variables page as a report: the list it shows, as filtered.</summary>
public sealed partial class VariablesViewModel : IReportable
{
    /// <inheritdoc/>
    public string ReportTitle => $"Environment variables: {SelectedScope.Name}";

    /// <inheritdoc/>
    public string ReportSlug => $"variables-{SelectedScope.Name.ToLowerInvariant()}";

    /// <inheritdoc/>
    public ReportTable CsvTable() => Table(SelectedScope, Variables,
        Filter.Trim().Length > 0 ? $"Only variables matching \"{Filter.Trim()}\"." : null);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    /// <summary>The user and machine variables, unfiltered, for the full report.</summary>
    public IReadOnlyList<ReportTable> FullReportTables()
    {
        if (_analysis is null || _fileSystem is null)
        {
            return [];
        }

        return
        [
            .. Scopes
                .Where(s => s.IsEditable)
                .Select(scope => Table(scope,
                    _analysis.State.Get(scope.Scope)
                        .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(v => new VariableRow(v, Context(scope.Scope), _fileSystem)),
                    null)),
        ];
    }

    private static ReportTable Table(ScopeOption scope, IEnumerable<VariableRow> rows, string? filter) => new(
        $"{scope.Name} variables",
        string.Join(" ", new[] { scope.Note, filter }.Where(s => s is not null)),
        ["Name", "Type", "Value", "Expands to", "From"],
        [.. rows.Select(r => (IReadOnlyList<string>)[r.Name, r.KindDisplay, r.Raw, r.ExpandsDifferently ? r.Expanded : string.Empty, r.Origin])]);
}

/// <summary>The PATH page as a report: every entry with its status, then the findings.</summary>
public sealed partial class PathHealthViewModel : IReportable
{
    /// <inheritdoc/>
    public string ReportTitle => "PATH health check";

    /// <inheritdoc/>
    public string ReportSlug => "path";

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "PATH entries",
        $"{Headline}. {Details} Length: {LengthText}. Machine entries are searched first, then user entries.",
        ["#", "PATH", "Entry", "Expands to", "Status"],
        [
            .. MachineEntries.Select(e => Row(e, "Machine")),
            .. UserEntries.Select(e => Row(e, "User")),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        CsvTable(),
        new(
            "Findings",
            null,
            ["Severity", "Finding", "Why it matters", "Suggested fix"],
            [.. _findings.Select(f => (IReadOnlyList<string>)[f.SeverityLabel, f.Title, f.Explanation, f.FixDescription])]),
    ];

    private static IReadOnlyList<string> Row(PathEntryRow entry, string scope) =>
        [entry.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), scope, entry.Raw, entry.Expanded, entry.Status];
}
