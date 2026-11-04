using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Network;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Network;

/// <summary>A known network as a row, with the category chosen for it.</summary>
public sealed partial class KnownNetworkRow : ObservableObject
{
    internal KnownNetworkRow(KnownNetwork network)
    {
        Network = network;
        IsPrivate = network.Category == NetworkCategory.Private;
    }

    /// <summary>The network.</summary>
    public KnownNetwork Network { get; }

    /// <summary>Whether a work domain sets its category, so it cannot be changed here.</summary>
    public bool IsDomain => Network.Category == NetworkCategory.Domain;

    /// <summary>Whether it can be switched.</summary>
    public bool CanChange => !IsDomain;

    /// <summary>"Connected now" or "Last connected 2024-09-09".</summary>
    public string WhenText => Network.IsConnected ? "Connected now"
        : Network.LastConnectedUtc is { } last ? $"Last connected {last.ToLocalTime():yyyy-MM-dd}" : "Never connected";

    /// <summary>"First joined 2023-04-17".</summary>
    public string CreatedText => Network.CreatedUtc is { } created ? $"First joined {created.ToLocalTime():yyyy-MM-dd}" : string.Empty;

    /// <summary>Its category now, in words.</summary>
    public string NowText => NetworkCategories.Words(Network.Category);

    /// <summary>A tick for the one in use, a network otherwise.</summary>
    public string Glyph => Network.IsConnected ? "\uE73E" : "\uE968";

    /// <summary>Whether it is to be private rather than public.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged), nameof(ChoiceIndex))]
    public partial bool IsPrivate { get; set; }

    /// <summary>0 public, 1 private, for the box.</summary>
    public int ChoiceIndex
    {
        get => IsPrivate ? 1 : 0;
        set => IsPrivate = value == 1;
    }

    /// <summary>Whether the choice differs from Windows.</summary>
    public bool IsChanged => !IsDomain && (IsPrivate ? NetworkCategory.Private : NetworkCategory.Public) != Network.Category;
}

/// <summary>The Networks page: every network this PC has joined, made public or private as one previewed, undoable batch.</summary>
/// <remarks>
/// Public hides the PC from other devices and applies the firewall's public
/// rules; private lets devices find it, for sharing and casting. Windows asks
/// on first joining and seldom again; this is the list of every answer.
/// </remarks>
public sealed partial class KnownNetworksViewModel(INetworkCategories networks) : ObservableObject, IReportable
{
    /// <summary>The networks, the connected one first, then the most recently used.</summary>
    public ObservableCollection<KnownNetworkRow> Rows { get; } = [];

    /// <summary>Counts, and what is chosen.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Whether the list is being read.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Whether any choice differs from Windows.</summary>
    public bool HasChanges => Rows.Any(r => r.IsChanged);

    /// <inheritdoc/>
    public string ReportTitle => "Known networks";

    /// <inheritdoc/>
    public string ReportSlug => "networks";

    /// <summary>Reads the networks again, off the window's thread; choices not applied are dropped.</summary>
    public async Task RefreshAsync()
    {
        IsLoading = true;
        IReadOnlyList<KnownNetwork> list;

        try
        {
            list = await Task.Run(networks.List);
        }
        finally
        {
            IsLoading = false;
        }

        Rows.Clear();

        foreach (var network in list.OrderByDescending(n => n.IsConnected).ThenByDescending(n => n.LastConnectedUtc))
        {
            var row = new KnownNetworkRow(network);
            row.PropertyChanged += (_, _) => Describe();
            Rows.Add(row);
        }

        Describe();
    }

    /// <summary>The batch that gives the networks their chosen categories.</summary>
    public BatchPlan Plan() => NetworkCategories.Plan(Rows.Where(r => r.IsChanged)
        .Select(r => (r.Network, r.IsPrivate ? NetworkCategory.Private : NetworkCategory.Public)));

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Known networks",
        "Every network this PC has joined and how far it trusts each.",
        ["Network", "Category", "Connected", "First joined", "Last connected"],
        [.. Rows.Select(r => (IReadOnlyList<string>)[r.Network.Name, r.NowText, r.Network.IsConnected ? "Yes" : "No",
            r.Network.CreatedUtc?.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            r.Network.LastConnectedUtc?.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    private void Describe()
    {
        var open = Rows.Count(r => r.Network.Category == NetworkCategory.Private);
        var changes = Rows.Count(r => r.IsChanged);
        Status = Rows.Count == 0 ? "No networks found."
            : $"{Rows.Count} networks · {open} private" + (changes == 0 ? string.Empty : changes == 1 ? " · 1 change chosen" : $" · {changes} changes chosen");
        OnPropertyChanged(nameof(HasChanges));
    }
}
