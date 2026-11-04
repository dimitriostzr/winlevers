using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.Devices;

/// <summary>The USB history page as a report: the devices as filtered, then every part Windows installed.</summary>
public sealed partial class UsbHistoryViewModel : IReportable
{
    /// <inheritdoc/>
    public string ReportTitle => "USB device history";

    /// <inheritdoc/>
    public string ReportSlug => "usb-history";

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Devices",
        string.Join(" ", new[] { Status + ".", SinceText, Alert }.Where(s => s.Length > 1)),
        ["Device", "Can do", "Maker or USB id", "First plugged in", "Last connected", "Last removed", "Connected now", "New", "Worth a second look"],
        [
            .. Rows.Select(r => (IReadOnlyList<string>)
            [
                r.Name, r.RolesText, r.MakerText, Report.Date(r.Device.FirstConnectedUtc), Report.Date(r.Device.LastConnectedUtc),
                Report.Date(r.Device.LastRemovedUtc), r.Device.IsPresent ? "Yes" : "No", r.IsNew ? "Yes" : string.Empty, r.WarningText,
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        CsvTable(),
        new(
            "Parts and drivers",
            "Every device node Windows installed for the devices above.",
            ["Device", "Part", "Driver", "Instance id"],
            [.. Rows.SelectMany(r => r.Parts.Select(p => (IReadOnlyList<string>)[r.Name, p.Title, p.DriverText, p.InstanceId]))]),
    ];
}
