using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.SystemInfo;
using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.SystemInfo;

/// <summary>The System page: the PC's hardware, Windows, and network addresses, in one place.</summary>
/// <remarks>
/// Read when the page is first opened and on Check again; nothing here
/// changes the PC. The public address is the one thing that needs the
/// internet, so it is looked up only when the user presses the button.
/// </remarks>
public sealed partial class SystemInfoViewModel(ISystemInfoReader reader, IPublicAddress publicAddress) : ObservableObject, IReportable
{
    private SystemReport _report = new([], []);
    private bool _loaded;

    /// <summary>The groups of facts the search lets through.</summary>
    public ObservableCollection<InfoSectionRow> Sections { get; } = [];

    /// <summary>The facts most people come for, across the top.</summary>
    public ObservableCollection<InfoItem> Highlights { get; } = [];

    /// <summary>Narrows to facts whose name or value contains this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>When it was read, or what went wrong.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>The address the internet sees, once looked up.</summary>
    [ObservableProperty]
    public partial string PublicAddress { get; set; } = "Not looked up";

    /// <summary>Whether the public address is being looked up.</summary>
    [ObservableProperty]
    public partial bool IsLookingUp { get; set; }

    /// <inheritdoc/>
    public string ReportTitle => "System information";

    /// <inheritdoc/>
    public string ReportSlug => "system-info";

    /// <summary>Reads the first time the page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded && !IsBusy)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads everything again.</summary>
    public async Task RefreshAsync()
    {
        IsBusy = true;

        try
        {
            _report = await reader.ReadAsync();
            _loaded = true;
            BuildHighlights();
            ApplyFilter();
            Status = $"Read at {DateTime.Now:HH:mm}" + (_report.Problems.Count > 0 ? $" · could not read: {string.Join("; ", _report.Problems)}" : string.Empty);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Asks a public service which address the internet sees. The only network request on this page.</summary>
    public async Task LookUpPublicAddressAsync()
    {
        IsLookingUp = true;
        PublicAddress = "Looking up…";

        try
        {
            var (address, problem) = await publicAddress.LookUpAsync();
            PublicAddress = address ?? problem ?? "Unknown";
        }
        finally
        {
            IsLookingUp = false;
        }
    }

    /// <summary>Everything as plain text, for the clipboard.</summary>
    public string AsText()
    {
        var sb = new StringBuilder();

        foreach (var section in _report.Sections)
        {
            sb.AppendLine(section.Title);

            foreach (var item in section.Items)
            {
                sb.AppendLine($"  {item.Label}: {item.Value}");
            }

            sb.AppendLine();
        }

        sb.AppendLine($"Public address: {PublicAddress}");
        return sb.ToString();
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "System information",
        "What Windows reports about this PC.",
        ["Section", "Item", "Value"],
        [.. _report.Sections.SelectMany(s => s.Items.Select(i => (IReadOnlyList<string>)[s.Title, i.Label, i.Value]))]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        .. _report.Sections.Select(s => new ReportTable(s.Title, null, ["Item", "Value"], [.. s.Items.Select(i => (IReadOnlyList<string>)[i.Label, i.Value])])),
    ];

    partial void OnSearchChanged(string value) => ApplyFilter();

    private void BuildHighlights()
    {
        Highlights.Clear();

        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                Highlights.Add(new InfoItem(label, value));
            }
        }

        Add("Computer", _report.Find("Computer", "Name"));
        Add("Windows", $"{_report.Find("Windows", "Edition")} {_report.Find("Windows", "Version")}".Trim());
        Add("Processor", _report.Find("Processor", "Model"));
        Add("Memory", _report.Find("Memory", "Installed"));
        Add("Up for", _report.Find("Windows", "Up for"));
        Add("Local address", _report.Sections.Where(s => s.Title.StartsWith("Network", StringComparison.Ordinal))
            .SelectMany(s => s.Items).FirstOrDefault(i => i.Label == "IPv4 address")?.Value);
    }

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Sections.Clear();

        foreach (var section in _report.Sections)
        {
            var items = text.Length == 0 || section.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                ? section.Items
                : [.. section.Items.Where(i => i.Label.Contains(text, StringComparison.CurrentCultureIgnoreCase) || i.Value.Contains(text, StringComparison.CurrentCultureIgnoreCase))];

            if (items.Count > 0)
            {
                Sections.Add(new InfoSectionRow(section.Title, section.Glyph, [.. items.Select(i => new InfoItemRow(i))]));
            }
        }
    }
}

/// <summary>A group of facts as a card.</summary>
public sealed record InfoSectionRow(string Title, string Glyph, IReadOnlyList<InfoItemRow> Items)
{
    /// <summary>The card as plain text, for its copy button.</summary>
    public string AsText() => Title + "\n" + string.Join("\n", Items.Select(i => $"  {i.Item.Label}: {i.Item.Value}"));
}

/// <summary>One fact as a line, with a search for the hardware names worth looking up.</summary>
public sealed record InfoItemRow(InfoItem Item)
{
    private static readonly HashSet<string> Searchable = ["Model", "Card", "Adapter", "Motherboard", "Firmware", "Edition", "Build"];

    /// <summary>The fact's name.</summary>
    public string Label => Item.Label;

    /// <summary>Its value.</summary>
    public string Value => Item.Value;

    /// <summary>Whether a search button is worth showing beside it.</summary>
    public bool HasSearch => Searchable.Contains(Item.Label);

    /// <summary>What the search button looks up.</summary>
    public string SearchQuery => Item.Label == "Build" ? $"Windows build {Item.Value}" : Item.Value;
}
