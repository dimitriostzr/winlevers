using Microsoft.UI.Xaml;
using WinLevers.Presentation.Reporting;

namespace WinLevers.App.Services;

/// <summary>Saves a page's report, as CSV or Markdown, wherever the user picks.</summary>
/// <remarks>
/// Every page's Export menu ends here, so file names, the machine name and the
/// time stamp are written the same way everywhere. Nothing is written until a
/// file has been chosen, and nothing goes anywhere but that file.
/// </remarks>
internal static class ReportExport
{
    /// <summary>Saves the page's main table as CSV.</summary>
    public static Task<bool> CsvAsync(XamlRoot root, IReportable page) =>
        FileDialogs.SaveTextAsync(root, "CSV", ".csv", Report.FileName(page.ReportSlug, DateTimeOffset.Now), _ => page.CsvTable().ToCsv());

    /// <summary>Builds the full report of every area and saves it as Markdown.</summary>
    /// <remarks>
    /// Built before the save dialog opens: areas not yet opened are read
    /// first, and Startup checks every signature, which takes a few seconds.
    /// </remarks>
    public static async Task<bool> FullAsync(XamlRoot root)
    {
        var when = DateTimeOffset.Now;
        var markdown = await App.GetService<FullReport>().BuildAsync(when, Environment.MachineName);

        return await FileDialogs.SaveTextAsync(root, "Markdown", ".md", Report.FileName(FullReport.SlugName, when), _ => markdown);
    }

    /// <summary>Saves the page's report as Markdown.</summary>
    public static Task<bool> MarkdownAsync(XamlRoot root, IReportable page)
    {
        var when = DateTimeOffset.Now;

        return FileDialogs.SaveTextAsync(root, "Markdown", ".md", Report.FileName(page.ReportSlug, when),
            _ => Report.Markdown(page, when, Environment.MachineName));
    }
}
