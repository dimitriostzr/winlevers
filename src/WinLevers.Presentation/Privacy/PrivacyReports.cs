using System.Globalization;
using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.Privacy;

/// <summary>The privacy advisor as a report: one line per permission, then every app allowed one.</summary>
public sealed partial class PrivacyAdvisorViewModel : IReportable
{
    /// <inheritdoc/>
    public string ReportTitle => "Privacy advisor";

    /// <inheritdoc/>
    public string ReportSlug => "privacy";

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Apps allowed a sensitive permission",
        "An app with no setting is not refused: Windows decides when it asks.",
        ["Permission", "Concern", "Application", "Publisher", "Type", "Last used"],
        [
            .. Findings.SelectMany(f => f.Allowed.Select(app => (IReadOnlyList<string>)
                [f.Title, Concern(f), app.DisplayName, app.Publisher, app.TypeLabel, app.LastUsedText])),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        new(
            "Permissions",
            $"{Summary} {Posture.OpenPercentText} of possible grants are open. {Posture.Headline}",
            ["Permission", "Concern", "Allowed", "Denied", "Not set", "Verdict"],
            [
                .. Findings.Select(f => (IReadOnlyList<string>)
                [
                    f.Title, Concern(f), Number(f.AllowedCount), Number(f.DeniedCount), Number(f.NotSetCount), f.Headline,
                ]),
            ]),
        CsvTable(),
    ];

    private static string Concern(PrivacyFinding finding) => finding.Tier == PrivacyTier.High ? "High" : "Medium";

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
}
