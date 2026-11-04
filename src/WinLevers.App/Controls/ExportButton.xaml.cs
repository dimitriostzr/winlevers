using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinLevers.App.Services;
using WinLevers.Presentation.Reporting;

namespace WinLevers.App.Controls;

/// <summary>The Export menu every page carries: CSV of what it lists, or a Markdown report.</summary>
public sealed partial class ExportButton : UserControl
{
    /// <summary>Creates the button.</summary>
    public ExportButton() => InitializeComponent();

    /// <summary>The page to export. Set by the page that holds the button.</summary>
    public IReportable? Source { get; set; }

    private async void Csv_Click(object sender, RoutedEventArgs e)
    {
        if (Source is { } page)
        {
            await ReportExport.CsvAsync(XamlRoot, page);
        }
    }

    private async void Markdown_Click(object sender, RoutedEventArgs e)
    {
        if (Source is { } page)
        {
            await ReportExport.MarkdownAsync(XamlRoot, page);
        }
    }
}
