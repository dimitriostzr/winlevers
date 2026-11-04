using System.Globalization;
using System.Text;

namespace WinLevers.Presentation.Reporting;

/// <summary>One titled table of a report, the same data whether it is written as CSV or Markdown.</summary>
/// <param name="Title">The table's heading.</param>
/// <param name="Intro">A sentence under the heading, or null.</param>
/// <param name="Headers">The column names.</param>
/// <param name="Rows">The rows, each with one value per column.</param>
public sealed record ReportTable(string Title, string? Intro, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>The table as CSV, with a header row.</summary>
    public string ToCsv()
    {
        var sb = new StringBuilder();

        Csv.Row(sb, Headers);

        foreach (var row in Rows)
        {
            Csv.Row(sb, row);
        }

        return sb.ToString();
    }
}

/// <summary>A page that can be exported.</summary>
public interface IReportable
{
    /// <summary>The report's title, such as "Startup: scheduled tasks".</summary>
    string ReportTitle { get; }

    /// <summary>The start of the file name offered, such as "startup-tasks".</summary>
    string ReportSlug { get; }

    /// <summary>The one table a CSV export holds: what the page lists, as filtered.</summary>
    ReportTable CsvTable();

    /// <summary>Every table a Markdown export holds, in order.</summary>
    IReadOnlyList<ReportTable> ReportTables();
}

/// <summary>Writes reports as Markdown, and names their files.</summary>
public static class Report
{
    /// <summary>The line every report carries about what it contains and where it went.</summary>
    public const string PrivacyNote =
        "Contains the names of programs, folders and devices on this PC. WinLevers wrote it only to this file and sends nothing anywhere.";

    /// <summary>The file name offered for a report, such as <c>winlevers-startup-tasks-20261030-1402</c>.</summary>
    public static string FileName(string slug, DateTimeOffset when) =>
        string.Create(CultureInfo.InvariantCulture, $"winlevers-{slug}-{when:yyyyMMdd-HHmm}");

    /// <summary>A whole Markdown document for one page.</summary>
    public static string Markdown(IReportable page, DateTimeOffset when, string machineName)
    {
        var sb = new StringBuilder();
        Header(sb, page.ReportTitle, when, machineName);

        foreach (var table in page.ReportTables())
        {
            Append(sb, table, 2);
        }

        return sb.ToString();
    }

    /// <summary>The title and the who, when and what-it-holds lines that open every report.</summary>
    public static void Header(StringBuilder sb, string title, DateTimeOffset when, string machineName)
    {
        sb.AppendLine(CultureInfo.InvariantCulture, $"# {title}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Machine: **{Cell(machineName)}** · Written: {when:yyyy-MM-dd HH:mm} · WinLevers");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"_{PrivacyNote}_");
    }

    /// <summary>One table as a Markdown section at the given heading level.</summary>
    public static void Append(StringBuilder sb, ReportTable table, int level)
    {
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{new string('#', level)} {table.Title}");
        sb.AppendLine();

        if (table.Intro is { Length: > 0 } intro)
        {
            sb.AppendLine(intro);
            sb.AppendLine();
        }

        if (table.Rows.Count == 0)
        {
            sb.AppendLine("Nothing to list.");
            return;
        }

        sb.AppendLine("| " + string.Join(" | ", table.Headers.Select(Cell)) + " |");
        sb.AppendLine("|" + string.Concat(table.Headers.Select(_ => "---|")));

        foreach (var row in table.Rows)
        {
            sb.AppendLine("| " + string.Join(" | ", row.Select(Cell)) + " |");
        }
    }

    /// <summary>Text made safe for a Markdown table cell.</summary>
    /// <remarks>
    /// Only the pipe is escaped. Backslashes are left alone so that paths read
    /// as paths in the file itself; <c>\W</c> and the like are not Markdown escapes.
    /// </remarks>
    public static string Cell(string text) =>
        text.Replace("|", "\\|").Replace("\r", string.Empty).Replace("\n", " ");

    /// <summary>A date as reports write it, or empty.</summary>
    public static string Date(DateTimeOffset? at) =>
        at is { } value ? value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : string.Empty;
}
