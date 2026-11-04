using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Network;
using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.Network;

/// <summary>The Scanner page: every device on a local network, and what each one is.</summary>
/// <remarks>
/// Nothing is sent until Scan is pressed, and only on the local network:
/// a ping and an ARP request per address, a DNS lookup and a few TCP
/// connections per device found.
/// </remarks>
public sealed partial class ScannerViewModel(ILanScanner scanner) : ObservableObject, IReportable
{
    private CancellationTokenSource? _stop;

    /// <summary>The networks this PC is on.</summary>
    public ObservableCollection<LanNetwork> Networks { get; } = [];

    /// <summary>The devices found, in address order.</summary>
    public ObservableCollection<LanDeviceRow> Devices { get; } = [];

    /// <summary>The network to scan.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanScan))]
    public partial LanNetwork? Network { get; set; }

    /// <summary>The device whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    public partial LanDeviceRow? Selected { get; set; }

    /// <summary>Whether a scan is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanScan))]
    public partial bool IsScanning { get; set; }

    /// <summary>How far the scan has got, 0 to 100.</summary>
    [ObservableProperty]
    public partial double Percent { get; set; }

    /// <summary>What the page is doing, or what it found.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = "Pick a network and press Scan.";

    /// <summary>Whether details are shown.</summary>
    public bool HasSelected => Selected is not null;

    /// <summary>Whether Scan can be pressed.</summary>
    public bool CanScan => Network is not null && !IsScanning;

    /// <inheritdoc/>
    public string ReportTitle => "Local network devices";

    /// <inheritdoc/>
    public string ReportSlug => "network-devices";

    /// <summary>Lists the networks the first time the page is opened.</summary>
    public void Show()
    {
        if (Networks.Count > 0)
        {
            return;
        }

        foreach (var network in scanner.Networks())
        {
            Networks.Add(network);
        }

        Network = Networks.FirstOrDefault();
        Status = Network is null ? "This PC is not on a local IPv4 network." : "Pick a network and press Scan.";
    }

    /// <summary>Tries every address in the network; devices appear as they are found.</summary>
    public async Task ScanAsync()
    {
        if (Network is not { } network || IsScanning)
        {
            return;
        }

        IsScanning = true;
        Percent = 0;
        Devices.Clear();
        Selected = null;
        _stop = new CancellationTokenSource();
        Status = $"Scanning {network.Range}…";

        var total = network.HostCount;
        var found = new UiProgress<LanDevice>(Add);
        var tried = new UiProgress<int>(n => Percent = 100.0 * n / total);

        try
        {
            await scanner.ScanAsync(network, found, tried, _stop.Token);
            Status = Summary(network, stopped: false);
        }
        catch (OperationCanceledException)
        {
            Status = Summary(network, stopped: true);
        }
        finally
        {
            _stop.Dispose();
            _stop = null;
            IsScanning = false;
            Percent = 0;
        }
    }

    /// <summary>Stops the scan; what was found stays.</summary>
    public void Stop() => _stop?.Cancel();

    /// <summary>Tries the device's ports again.</summary>
    public async Task RecheckAsync(LanDeviceRow row)
    {
        row.IsChecking = true;

        try
        {
            row.Device = row.Device with { OpenPorts = await scanner.PortsAsync(row.Device.Address, CancellationToken.None) };
        }
        finally
        {
            row.IsChecking = false;
        }
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Local network devices",
        Network is null ? null : $"Found on {Network.Range} by ping and ARP. The kind is a guess from the ports a device answers on.",
        ["Address", "Name", "Kind", "MAC address", "Ping (ms)", "Open ports"],
        [.. Devices.Select(d => (IReadOnlyList<string>)[d.AddressText, d.NameText, d.Kind, d.MacText, d.PingText, d.PortsText])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    private void Add(LanDevice device)
    {
        var row = new LanDeviceRow(device);
        var key = LanNetwork.ToUInt(device.Address);
        var index = 0;

        while (index < Devices.Count && LanNetwork.ToUInt(Devices[index].Device.Address) < key)
        {
            index++;
        }

        Devices.Insert(index, row);
        Status = $"Scanning {Network?.Range}… {Devices.Count} found so far";
    }

    private string Summary(LanNetwork network, bool stopped)
    {
        var quiet = Devices.Count(d => d.Device.RoundTripMs is null && !d.Device.IsThisPc);
        var text = $"{(Devices.Count == 1 ? "1 device" : $"{Devices.Count} devices")} on {network.Range}";

        if (quiet > 0)
        {
            text += $", {quiet} of them not answering ping (found by ARP)";
        }

        return (stopped ? "Stopped. " : string.Empty) + text + $" · scanned {DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture)}";
    }
}

/// <summary>Reports on the thread that made it: the UI's, or at once when there is no UI, as in tests.</summary>
/// <remarks>
/// Progress&lt;T&gt; without a synchronisation context posts to the thread
/// pool, where reports from a parallel scan would race each other into the list.
/// </remarks>
internal sealed class UiProgress<T>(Action<T> handler) : IProgress<T>
{
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly System.Threading.Lock _gate = new();

    public void Report(T value)
    {
        if (_context is null)
        {
            lock (_gate)
            {
                handler(value);
            }
        }
        else
        {
            _context.Post(_ => handler(value), null);
        }
    }
}

/// <summary>One device as a row.</summary>
public sealed partial class LanDeviceRow(LanDevice device) : ObservableObject
{
    /// <summary>The device.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PortsText), nameof(Kind), nameof(Services), nameof(WebAddress), nameof(HasWeb))]
    public partial LanDevice Device { get; set; } = device;

    /// <summary>Whether its ports are being tried again.</summary>
    [ObservableProperty]
    public partial bool IsChecking { get; set; }

    /// <summary>"192.168.1.20".</summary>
    public string AddressText => Device.Address.ToString();

    /// <summary>Its name, or a dash.</summary>
    public string NameText => Device.Name ?? (Device.IsThisPc ? Environment.MachineName : "–");

    /// <summary>A best guess at what it is.</summary>
    public string Kind => Device.Kind;

    /// <summary>"AA-BB-CC-DD-EE-FF", with a note when it is private.</summary>
    public string MacText => Device.Mac is { } mac ? (Device.IsRandomMac ? $"{mac} (private)" : mac) : "–";

    /// <summary>"3 ms", or "no answer".</summary>
    public string PingText => Device.RoundTripMs is { } ms ? $"{ms} ms" : Device.IsThisPc ? "–" : "no answer";

    /// <summary>"SSH, Web (HTTP)".</summary>
    public string PortsText => Device.OpenPorts.Count == 0 ? "none of those tried" : string.Join(", ", Device.OpenPorts.Select(LanPorts.Name));

    /// <summary>Each open port and its service, for the details pane.</summary>
    public IReadOnlyList<string> Services => [.. Device.OpenPorts.Select(p => $"{p} · {LanPorts.Name(p)}")];

    /// <summary>The page to open in a browser, when it has one.</summary>
    public string? WebAddress => Device.OpenPorts.FirstOrDefault(LanPorts.IsWeb) switch
    {
        0 => null,
        443 => $"https://{Device.Address}/",
        8443 => $"https://{Device.Address}:8443/",
        80 => $"http://{Device.Address}/",
        var port => $"http://{Device.Address}:{port}/",
    };

    /// <summary>Whether it has a web page.</summary>
    public bool HasWeb => WebAddress is not null;

    /// <summary>"Router", "This PC", or empty.</summary>
    public string Badge => Device.IsThisPc ? "This PC" : Device.IsGateway ? "Router" : string.Empty;

    /// <summary>What to search the web for: the maker of the hardware address.</summary>
    public string SearchQuery => Device.Oui is { } oui ? $"MAC address vendor {oui}" : $"{Kind} {NameText}";

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => $"{AddressText} {NameText}";
}
