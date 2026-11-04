using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Firewall;
using WinLevers.Core.Network;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Network;

/// <summary>The Firewall overview: which servers can be reached, who can reach the internet, and who is connected now.</summary>
/// <remarks>
/// Reads Windows' socket tables and judges each listening program against
/// the firewall rules (<see cref="Exposure"/>). Reads only, and only when
/// asked: opening the page or pressing Check again.
/// </remarks>
public sealed partial class ExposureViewModel : ObservableObject, IReportable
{
    private readonly INetworkReader _reader;
    private readonly FirewallViewModel _firewall;
    private readonly Func<string, string> _expand;
    private List<ListenerRow> _listeners = [];
    private bool _loaded;

    /// <summary>Creates the page.</summary>
    /// <param name="reader">Reads the socket tables.</param>
    /// <param name="firewall">The rules and state, shared with the other Firewall pages.</param>
    /// <param name="expand">Expands %SystemRoot% and the like in rule paths.</param>
    public ExposureViewModel(INetworkReader reader, FirewallViewModel firewall, Func<string, string> expand)
    {
        _reader = reader;
        _firewall = firewall;
        _expand = expand;
    }

    /// <summary>The servers worth knowing about, each with whether it runs and who can reach it.</summary>
    public ObservableCollection<ServiceCard> Services { get; } = [];

    /// <summary>Every program waiting for connections, as the filter allows.</summary>
    public ObservableCollection<ListenerRow> Listeners { get; } = [];

    /// <summary>Programs connected to the internet now.</summary>
    public ObservableCollection<OnlineRow> Online { get; } = [];

    /// <summary>Connections other devices have made to this PC now.</summary>
    public ObservableCollection<IncomingRow> Incoming { get; } = [];

    /// <summary>Whether programs that listen on this PC only are listed too.</summary>
    [ObservableProperty]
    public partial bool ShowThisPcOnly { get; set; }

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>A one-line answer to "can this PC be reached".</summary>
    [ObservableProperty]
    public partial string Headline { get; set; } = string.Empty;

    /// <summary>Whether the headline is a warning.</summary>
    [ObservableProperty]
    public partial bool HeadlineIsWarning { get; set; }

    /// <summary>What outbound traffic is allowed, in words.</summary>
    [ObservableProperty]
    public partial string OutboundText { get; set; } = string.Empty;

    /// <summary>The programs rules keep off the network.</summary>
    [ObservableProperty]
    public partial string BlockedOutText { get; set; } = string.Empty;

    /// <summary>Why the sockets could not be read, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; set; } = string.Empty;

    /// <summary>Whether the sockets could not be read.</summary>
    public bool HasProblem => Problem.Length > 0;

    /// <summary>How many notable servers other devices can reach.</summary>
    public int ReachableServices => Services.Count(s => s.IsReachable);

    /// <summary>How many listening programs other devices can reach, notable or not.</summary>
    public int ReachableListeners => _listeners.Count(l => l.Verdict.Reach is Reach.Reachable or Reach.FirewallOff);

    /// <summary>How many programs are on the internet now.</summary>
    public int OnlineCount => Online.Count;

    /// <summary>Whether nothing is connected to this PC now.</summary>
    public bool NoIncoming => _loaded && Incoming.Count == 0;

    /// <summary>Whether the page has read at least once.</summary>
    public bool HasLoaded => _loaded;

    /// <inheritdoc/>
    public string ReportTitle => "Network exposure";

    /// <inheritdoc/>
    public string ReportSlug => "network-exposure";

    /// <summary>Reads the first time the page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded && !IsBusy)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads the firewall and the sockets again.</summary>
    public async Task RefreshAsync()
    {
        IsBusy = true;

        try
        {
            await _firewall.RefreshAsync();
            var snapshot = await Task.Run(_reader.Read);
            var rules = _firewall.AllRules;
            var state = _firewall.State;

            Problem = snapshot.Problem ?? string.Empty;
            _listeners =
            [
                .. Exposure.Listeners(snapshot).Select(l => new ListenerRow(l, Exposure.VerdictFor(l, rules, state, _expand))),
            ];

            Services.Clear();

            foreach (var service in Exposure.Notable)
            {
                Services.Add(new ServiceCard(service, [.. _listeners.Where(l => Exposure.Of(service, [l.Listener]).Count > 0)]));
            }

            Online.Clear();

            foreach (var (process, connections) in Exposure.OnlineNow(snapshot))
            {
                Online.Add(new OnlineRow(process, connections));
            }

            Incoming.Clear();

            foreach (var endpoint in Exposure.IncomingNow(snapshot))
            {
                Incoming.Add(new IncomingRow(endpoint, snapshot.ProcessOf(endpoint)));
            }

            DescribeOutbound(rules, state);
            _loaded = true;
            ApplyFilter();
            DescribeHeadline();
            OnPropertyChanged(string.Empty);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Listening programs",
        "Every program waiting for connections, and whether the firewall lets other devices reach it on the networks this PC is on now.",
        ["Protocol", "Port", "Program", "Path", "Listens on", "Reachable", "Who", "Why"],
        [
            .. Listeners.Select(l => (IReadOnlyList<string>)
            [
                l.Listener.Protocol.ToString().ToUpperInvariant(), l.PortText, l.ProgramText, l.Listener.Process.Path ?? string.Empty,
                l.BindingText, l.ReachText, l.Verdict.Who, l.Verdict.Reason,
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        new("Summary", null, ["Question", "Answer"],
        [
            ["Can this PC be reached?", Headline],
            ["Who can reach the internet?", OutboundText],
            ["Kept off the network", BlockedOutText],
        ]),
        new("Servers worth knowing about", null, ["Server", "State", "Details"],
            [.. Services.Select(s => (IReadOnlyList<string>)[s.Service.Name, s.StateText, s.DetailText])]),
        CsvTable(),
        new("On the internet now", null, ["Program", "Connections"],
            [.. Online.Select(o => (IReadOnlyList<string>)[o.Process.DisplayName, o.Connections.ToString(CultureInfo.InvariantCulture)])]),
        new("Connected to this PC now", null, ["Program", "Port", "From"],
            [.. Incoming.Select(i => (IReadOnlyList<string>)[i.ProgramText, i.Endpoint.LocalPort.ToString(CultureInfo.InvariantCulture), i.FromText])]),
    ];

    partial void OnShowThisPcOnlyChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        Listeners.Clear();

        foreach (var row in _listeners.Where(l => ShowThisPcOnly || l.Verdict.Reach != Reach.ThisPcOnly))
        {
            Listeners.Add(row);
        }
    }

    private void DescribeHeadline()
    {
        var reachable = Services.Where(s => s.IsReachable).Select(s => s.Service.Name).ToList();

        HeadlineIsWarning = reachable.Count > 0 || _firewall.IsPartlyOff;
        Headline = reachable.Count > 0
            ? $"Other devices can reach {string.Join(", ", reachable)} on this PC."
            : ReachableListeners > 0
                ? $"None of the servers below can be reached. {ReachableListeners} Windows services answer other devices, mostly for finding printers and PCs nearby."
                : "Nothing on this PC can be reached from the network.";
    }

    private void DescribeOutbound(IReadOnlyList<FirewallRule> rules, FirewallState state)
    {
        var current = state.Current == FirewallProfiles.None ? FirewallProfiles.All : state.Current;

        OutboundText = (state.OutboundBlockedByDefault & current) == current
            ? "Programs can reach the internet only where a rule allows it."
            : "Every program can reach the internet unless a rule blocks it. That is Windows' default.";

        var blocked = rules
            .Where(r => r.Enabled && r.Direction == FirewallDirection.Out && r.Action == FirewallAction.Block && !r.IsForAppPackage)
            .Select(r => r.Program.Length > 0 ? Path.GetFileName(r.Program) : r.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        BlockedOutText = blocked.Count == 0
            ? "No rule keeps a program off the network."
            : $"{blocked.Count} kept off by rules: {string.Join(", ", blocked.Take(8))}{(blocked.Count > 8 ? ", …" : string.Empty)}.";
    }
}

/// <summary>A notable server and what the page says about it.</summary>
public sealed class ServiceCard(NotableService service, IReadOnlyList<ListenerRow> listeners)
{
    /// <summary>The server.</summary>
    public NotableService Service { get; } = service;

    /// <summary>Its listeners.</summary>
    public IReadOnlyList<ListenerRow> Listeners { get; } = listeners;

    /// <summary>Whether it is fine: not running, for this PC only, or blocked.</summary>
    public bool IsOk => !IsReachable;

    /// <summary>Whether other devices can reach it.</summary>
    public bool IsReachable => Listeners.Any(l => l.Verdict.Reach is Reach.Reachable or Reach.FirewallOff);

    private ListenerRow? Worst => Listeners
        .OrderByDescending(l => l.Verdict.Reach switch { Reach.FirewallOff => 3, Reach.Reachable => 2, Reach.Blocked => 1, _ => 0 })
        .FirstOrDefault();

    /// <summary>"Not running", "Reachable by …" and so on.</summary>
    public string StateText => Worst?.Verdict.Reach switch
    {
        null => "Not running",
        Reach.ThisPcOnly => "Running, for this PC only",
        Reach.Blocked => "Running, the firewall blocks it",
        Reach.FirewallOff => "Reachable: the firewall is off",
        _ => $"Reachable by {Worst.Verdict.Who}",
    };

    /// <summary>How the state is drawn.</summary>
    public StateTone Tone => Worst?.Verdict.Reach switch
    {
        null or Reach.ThisPcOnly or Reach.Blocked => StateTone.Positive,
        _ => StateTone.Caution,
    };

    /// <summary>An icon that says the same as the colour, so the state is never colour alone.</summary>
    public string Glyph => Worst?.Verdict.Reach switch
    {
        null or Reach.ThisPcOnly or Reach.Blocked => "",
        _ => "",
    };

    /// <summary>Ports, programs and the rule that decided.</summary>
    public string DetailText => Worst is { } worst
        ? $"{string.Join(", ", Listeners.Select(l => $"{l.PortText} {l.Listener.Process.Name}").Distinct())}. {worst.Verdict.Reason}"
        : $"Nothing listens on {(Service.TcpPorts.Count > 0 ? "TCP " + string.Join(", ", Service.TcpPorts) : "UDP " + string.Join(", ", Service.UdpPorts))}.";

    /// <summary>What to search the web for.</summary>
    public string SearchQuery => $"Windows {Service.Name} port {string.Join(" ", Service.TcpPorts.Take(2))} security";
}

/// <summary>One listening program as a row.</summary>
public sealed class ListenerRow(Listener listener, Verdict verdict)
{
    /// <summary>The listener.</summary>
    public Listener Listener { get; } = listener;

    /// <summary>The firewall's verdict on it.</summary>
    public Verdict Verdict { get; } = verdict;

    /// <summary>"TCP 445".</summary>
    public string PortText => $"{Listener.Protocol.ToString().ToUpperInvariant()} {Listener.Port}";

    /// <summary>The program and its services.</summary>
    public string ProgramText => Listener.Process.DisplayName;

    /// <summary>Which addresses it waits on, in words.</summary>
    public string BindingText => Listener.Binding switch
    {
        Binding.AllAddresses => "All networks",
        Binding.SomeAddresses => Listener.Addresses,
        _ => "This PC only",
    };

    /// <summary>The verdict in a word or two.</summary>
    public string ReachText => Verdict.Reach switch
    {
        Reach.ThisPcOnly => "This PC only",
        Reach.Blocked => "Blocked",
        Reach.FirewallOff => "Reachable, firewall off",
        _ => Verdict.Who == "devices on your local network" ? "Local network" : "Reachable",
    };

    /// <summary>How the verdict is drawn.</summary>
    public StateTone ReachTone => Verdict.Reach switch
    {
        Reach.ThisPcOnly or Reach.Blocked => StateTone.Positive,
        Reach.FirewallOff => StateTone.Negative,
        _ => StateTone.Caution,
    };

    /// <summary>What to search the web for.</summary>
    public string SearchQuery => $"{Listener.Process.Name} {(Listener.Process.Services.Count > 0 ? Listener.Process.Services[0] + " " : string.Empty)}port {Listener.Port}";
}

/// <summary>A program on the internet now.</summary>
public sealed record OnlineRow(NetProcess Process, int Connections)
{
    /// <summary>"3 connections".</summary>
    public string ConnectionsText => Connections == 1 ? "1 connection" : $"{Connections} connections";

    /// <summary>What to search the web for.</summary>
    public string SearchQuery => Process.Name;
}

/// <summary>A connection another device has made to this PC.</summary>
public sealed record IncomingRow(NetEndpoint Endpoint, NetProcess Process)
{
    /// <summary>The program it reached.</summary>
    public string ProgramText => Process.DisplayName;

    /// <summary>Where it comes from.</summary>
    public string FromText => Endpoint.RemoteAddress is { } remote
        ? $"{Addresses.WithPort(remote, Endpoint.RemotePort)} ({Addresses.KindText(Endpoint.RemoteKind)})"
        : string.Empty;
}
