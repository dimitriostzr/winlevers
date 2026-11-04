using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.History;

/// <summary>One entry of WinLevers' own diagnostic log.</summary>
/// <param name="AtUtc">When.</param>
/// <param name="Context">Where in the app, such as UnhandledException or Notifications.</param>
/// <param name="Text">The message and, for an error, its stack.</param>
/// <param name="File">The log file it came from.</param>
public sealed record AppLogEntry(DateTimeOffset AtUtc, string Context, string Text, string File)
{
    /// <summary>When, in local time.</summary>
    public string WhenText => AtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);

    /// <summary>The first line of the text.</summary>
    public string Headline => Text.Split('\n', 2)[0].Trim() is { Length: > 0 } first ? first : "(no message)";

    /// <summary>What to search the web for: the error's first line.</summary>
    public string SearchQuery => $"WinUI {Headline}";
}

/// <summary>Reads WinLevers' diagnostic log files.</summary>
public static partial class AppLog
{
    /// <summary>The entries in a log file's lines; a line that does not start an entry continues the one before.</summary>
    public static IReadOnlyList<AppLogEntry> Parse(IEnumerable<string> lines, string file)
    {
        var entries = new List<AppLogEntry>();
        DateTimeOffset at = default;
        string? context = null;
        var text = new List<string>();

        void Flush()
        {
            if (context is not null)
            {
                entries.Add(new AppLogEntry(at, context, string.Join('\n', text).TrimEnd(), file));
            }
        }

        foreach (var line in lines)
        {
            var match = Start().Match(line);

            if (match.Success && DateTimeOffset.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when))
            {
                Flush();
                at = when;
                context = match.Groups[2].Value;
                text = [match.Groups[3].Value];
            }
            else if (context is not null)
            {
                text.Add(line);
            }
        }

        Flush();
        return entries;
    }

    // "2026-09-08T13:06:23.3447949Z  UnhandledException  Microsoft.UI.Xaml...", as AppDiagnostics writes it.
    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2}T\S+)  (\S+)  ?(.*)$")]
    private static partial Regex Start();
}

/// <summary>The App log page: what WinLevers itself logged, newest first.</summary>
/// <remarks>
/// The log holds faults: exceptions caught and kept, notifications that
/// could not be shown. It never holds what is on the machine, so it is
/// safe to read and to send to someone helping you.
/// </remarks>
public sealed partial class AppLogViewModel(Func<string> directory) : ObservableObject, IReportable
{
    private List<AppLogEntry> _all = [];

    /// <summary>The entries the filter lets through, newest first.</summary>
    public ObservableCollection<AppLogEntry> Rows { get; } = [];

    /// <summary>Narrows to contexts and text that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>The entry whose text is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial AppLogEntry? Selected { get; set; }

    /// <summary>Whether an entry's text is shown.</summary>
    public bool HasDetails => Selected is not null;

    /// <summary>What the list holds.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Where the log files are.</summary>
    public string Folder => directory();

    /// <inheritdoc/>
    public string ReportTitle => "WinLevers diagnostic log";

    /// <inheritdoc/>
    public string ReportSlug => "app-log";

    /// <summary>Reads every log file again.</summary>
    public async Task RefreshAsync()
    {
        _all = await Task.Run(Read);
        ApplyFilter();
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Diagnostic log",
        "What WinLevers itself logged, newest first. It records faults in the app, never what is on the machine.",
        ["When", "Where", "Message", "File"],
        [.. Rows.Select(e => (IReadOnlyList<string>)[e.WhenText, e.Context, e.Text, Path.GetFileName(e.File)])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    partial void OnSearchChanged(string value) => ApplyFilter();

    private List<AppLogEntry> Read()
    {
        try
        {
            if (!Directory.Exists(Folder))
            {
                return [];
            }

            return
            [
                .. Directory.EnumerateFiles(Folder, "*.log")
                    .SelectMany(file =>
                    {
                        try
                        {
                            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                            using var reader = new StreamReader(stream);
                            return AppLog.Parse(reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'), file);
                        }
                        catch (IOException)
                        {
                            return [];
                        }
                    })
                    .OrderByDescending(e => e.AtUtc),
            ];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var entry in _all)
        {
            if (text.Length == 0
                || entry.Context.Contains(text, StringComparison.OrdinalIgnoreCase)
                || entry.Text.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                Rows.Add(entry);
            }
        }

        Status = _all.Count == 0
            ? "Nothing logged: WinLevers has not run into a fault it kept a record of."
            : $"{(Rows.Count == 1 ? "1 entry" : $"{Rows.Count} entries")} · since {_all[^1].WhenText}";
    }
}
