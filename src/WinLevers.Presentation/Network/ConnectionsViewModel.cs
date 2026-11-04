using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Network;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Network;

/// <summary>The Connections page: a sampler of every TCP connection, live while the page is open.</summary>
/// <remarks>
/// Samples Windows' socket tables every two seconds and keeps one row per
/// connection: its program, both ends, its state, and when it was first and
/// last seen. Connections that close stay in the list, greyed, while
/// "Keep closed ones" is on, which turns the page into a recording.
/// Sampling runs only while the page is shown: WinLevers does nothing in the
/// background. Host names are looked up only when asked, because a lookup is
/// a DNS query sent for every address.
/// </remarks>
public sealed partial class ConnectionsViewModel : ObservableObject, IReportable
{
    /// <summary>The refresh rates offered, in seconds.</summary>
    public static IReadOnlyList<int> Rates { get; } = [1, 2, 5, 10, 30];

    private const int MaxRows = 3000;

    private readonly INetworkReader _reader;
    private readonly IHostNames _names;
    private readonly TimeProvider _clock;
    private readonly Dictionary<string, ConnectionRow> _all = new(StringComparer.Ordinal);
    private readonly Dictionary<IPAddress, string?> _hostCache = [];
    private CancellationTokenSource? _sampling;

    /// <summary>Creates the page.</summary>
    public ConnectionsViewModel(INetworkReader reader, IHostNames names, TimeProvider? clock = null)
    {
        _reader = reader;
        _names = names;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The connections the filters let through, newest first.</summary>
    public ObservableCollection<ConnectionRow> Rows { get; } = [];

    /// <summary>Narrows the list to programs, addresses and host names that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether connections within this PC itself are hidden.</summary>
    [ObservableProperty]
    public partial bool HideLoopback { get; set; } = true;

    /// <summary>Whether only connections to the internet are listed.</summary>
    [ObservableProperty]
    public partial bool OnlyInternet { get; set; }

    /// <summary>Whether closed connections stay in the list.</summary>
    [ObservableProperty]
    public partial bool KeepClosed { get; set; } = true;

    /// <summary>Whether host names are looked up for remote addresses.</summary>
    [ObservableProperty]
    public partial bool LookUpNames { get; set; }

    /// <summary>Seconds between samples.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RateIndex))]
    public partial int IntervalSeconds { get; set; } = 2;

    /// <summary>The rate as an index into <see cref="Rates"/>, for the picker.</summary>
    public int RateIndex
    {
        get => Math.Max(0, Rates.ToList().IndexOf(IntervalSeconds));
        set => IntervalSeconds = Rates[Math.Clamp(value, 0, Rates.Count - 1)];
    }

    /// <summary>Whether sampling is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PauseLabel))]
    public partial bool IsSampling { get; set; }

    /// <summary>What the list holds.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>The pause button's label.</summary>
    public string PauseLabel => IsSampling ? "Pause" : "Resume";

    /// <summary>How many connections are open now.</summary>
    public int OpenCount => _all.Values.Count(r => r.IsOpen);

    /// <inheritdoc/>
    public string ReportTitle => "Network connections";

    /// <inheritdoc/>
    public string ReportSlug => "connections";

    /// <summary>Starts sampling, if it is not running.</summary>
    public void Start()
    {
        if (_sampling is not null)
        {
            return;
        }

        _sampling = new CancellationTokenSource();
        IsSampling = true;
        _ = SampleLoopAsync(_sampling.Token);
    }

    /// <summary>Stops sampling; the list stays.</summary>
    public void Pause()
    {
        _sampling?.Cancel();
        _sampling?.Dispose();
        _sampling = null;
        IsSampling = false;
        Describe();
    }

    /// <summary>Forgets every row.</summary>
    public void Clear()
    {
        _all.Clear();
        ApplyFilter();
    }

    /// <summary>Takes one sample and merges it into the list.</summary>
    public async Task SampleAsync()
    {
        var snapshot = await Task.Run(_reader.Read);
        Merge(snapshot);
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Connections",
        "TCP connections sampled every two seconds while the page was open, with when each was first and last seen.",
        ["Program", "Path", "PID", "Direction", "Local", "Remote", "Host name", "Network", "State", "First seen", "Last seen", "Open"],
        [
            .. Rows.Select(r => (IReadOnlyList<string>)
            [
                r.ProgramText, r.Process.Path ?? string.Empty, r.Process.Id.ToString(CultureInfo.InvariantCulture), r.DirectionText,
                r.LocalText, r.RemoteText, r.HostName ?? string.Empty, r.NetworkText, r.StateText,
                r.FirstSeenText, r.LastSeenText, r.IsOpen ? "yes" : "no",
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    partial void OnIntervalSecondsChanged(int value) => Describe();

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnHideLoopbackChanged(bool value) => ApplyFilter();

    partial void OnOnlyInternetChanged(bool value) => ApplyFilter();

    partial void OnKeepClosedChanged(bool value)
    {
        if (!value)
        {
            foreach (var key in _all.Where(p => !p.Value.IsOpen).Select(p => p.Key).ToList())
            {
                _all.Remove(key);
            }
        }

        ApplyFilter();
    }

    partial void OnLookUpNamesChanged(bool value)
    {
        if (value)
        {
            _ = ResolveAsync([.. _all.Values]);
        }
    }

    private async Task SampleLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await SampleAsync();

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, IntervalSeconds)), token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Merge(NetworkSnapshot snapshot)
    {
        var now = _clock.GetUtcNow();
        var listening = snapshot.Endpoints
            .Where(e => e.Protocol == NetProtocol.Tcp && e.State == TcpState.Listen)
            .Select(e => (e.LocalPort, e.ProcessId))
            .ToHashSet();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var added = new List<ConnectionRow>();

        foreach (var endpoint in snapshot.Endpoints.Where(e => e.Protocol == NetProtocol.Tcp && e.State != TcpState.Listen && e.RemoteAddress is not null))
        {
            var key = $"{endpoint.ProcessId}|{endpoint.LocalAddress}|{endpoint.LocalPort}|{endpoint.RemoteAddress}|{endpoint.RemotePort}";
            seen.Add(key);

            if (_all.TryGetValue(key, out var row))
            {
                row.Update(endpoint.State, now);
            }
            else
            {
                row = new ConnectionRow(endpoint, snapshot.ProcessOf(endpoint), listening.Contains((endpoint.LocalPort, endpoint.ProcessId)), now);
                _all[key] = row;
                added.Add(row);
            }
        }

        foreach (var (key, row) in _all.ToList())
        {
            if (!seen.Contains(key) && row.IsOpen)
            {
                if (KeepClosed)
                {
                    row.Close();
                }
                else
                {
                    _all.Remove(key);
                }
            }
        }

        // Oldest closed rows go first when the recording grows too long.
        foreach (var old in _all.Where(p => !p.Value.IsOpen).OrderBy(p => p.Value.LastSeenUtc).Take(Math.Max(0, _all.Count - MaxRows)).Select(p => p.Key).ToList())
        {
            _all.Remove(old);
        }

        ApplyFilter();

        if (LookUpNames && added.Count > 0)
        {
            _ = ResolveAsync(added);
        }
    }

    private async Task ResolveAsync(IReadOnlyList<ConnectionRow> rows)
    {
        foreach (var row in rows.Where(r => r.HostName is null && r.Endpoint.RemoteKind is AddressKind.Internet or AddressKind.Local))
        {
            var address = row.Endpoint.RemoteAddress!;

            if (!_hostCache.TryGetValue(address, out var name))
            {
                name = await _names.NameOfAsync(address);
                _hostCache[address] = name;
            }

            row.HostName = name;
        }
    }

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var row in _all.Values.OrderByDescending(r => r.IsOpen).ThenByDescending(r => r.FirstSeenUtc))
        {
            var kind = row.Endpoint.RemoteKind;

            if ((HideLoopback && kind == AddressKind.Loopback)
                || (OnlyInternet && kind != AddressKind.Internet))
            {
                continue;
            }

            if (text.Length == 0
                || row.ProgramText.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.RemoteText.Contains(text, StringComparison.OrdinalIgnoreCase)
                || (row.HostName?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                Rows.Add(row);
            }
        }

        Describe();
    }

    private void Describe()
    {
        var open = _all.Values.Where(r => r.IsOpen).ToList();
        var programs = open.Select(r => r.Process.Id).Distinct().Count();

        Status = $"{(open.Count == 1 ? "1 open connection" : $"{open.Count} open connections")} from {(programs == 1 ? "1 program" : $"{programs} programs")}"
                 + (_all.Count > open.Count ? $" · {_all.Count - open.Count} closed kept" : string.Empty)
                 + (IsSampling ? $" · sampling every {IntervalSeconds} s" : " · paused");
        OnPropertyChanged(nameof(OpenCount));
    }
}

/// <summary>One connection as a row, updated as samples come in.</summary>
public sealed partial class ConnectionRow : ObservableObject
{
    /// <summary>Creates the row from its first sighting.</summary>
    public ConnectionRow(NetEndpoint endpoint, NetProcess process, bool isIncoming, DateTimeOffset seenUtc)
    {
        Endpoint = endpoint;
        Process = process;
        IsIncoming = isIncoming;
        FirstSeenUtc = seenUtc;
        LastSeenUtc = seenUtc;
        State = endpoint.State;
        IsOpen = true;
    }

    /// <summary>The connection as first seen.</summary>
    public NetEndpoint Endpoint { get; }

    /// <summary>Its program.</summary>
    public NetProcess Process { get; }

    /// <summary>Whether another device opened it, to one of this PC's servers.</summary>
    public bool IsIncoming { get; }

    /// <summary>When it was first seen.</summary>
    public DateTimeOffset FirstSeenUtc { get; }

    /// <summary>When it was last seen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastSeenText))]
    public partial DateTimeOffset LastSeenUtc { get; private set; }

    /// <summary>Its state at the last sample.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial TcpState State { get; private set; }

    /// <summary>Whether it was there at the last sample.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(RowTone))]
    public partial bool IsOpen { get; private set; }

    /// <summary>The remote end's host name, once looked up.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoteDetail), nameof(SearchQuery))]
    public partial string? HostName { get; set; }

    /// <summary>The program, with its services.</summary>
    public string ProgramText => Process.DisplayName;

    /// <summary>"In" or "Out".</summary>
    public string DirectionText => IsIncoming ? "In" : "Out";

    /// <summary>This PC's end.</summary>
    public string LocalText => Addresses.WithPort(Endpoint.LocalAddress, Endpoint.LocalPort);

    /// <summary>The other end.</summary>
    public string RemoteText => Endpoint.RemoteAddress is { } remote ? Addresses.WithPort(remote, Endpoint.RemotePort) : string.Empty;

    /// <summary>The host name, or what kind of network it is on.</summary>
    public string RemoteDetail => HostName ?? NetworkText;

    /// <summary>Internet, local network or this PC.</summary>
    public string NetworkText => Addresses.KindText(Endpoint.RemoteKind);

    /// <summary>"Connected", "Closing", "Closed".</summary>
    public string StateText => !IsOpen ? "Closed" : State switch
    {
        TcpState.Established => "Connected",
        TcpState.SynSent => "Connecting",
        TcpState.SynReceived => "Being connected",
        TcpState.TimeWait => "Closed, waiting",
        TcpState.CloseWait or TcpState.FinWait1 or TcpState.FinWait2 or TcpState.LastAck or TcpState.Closing => "Closing",
        _ => State.ToString(),
    };

    /// <summary>Closed rows are drawn muted; open ones as ordinary text.</summary>
    public StateTone? RowTone => IsOpen ? null : StateTone.Muted;

    /// <summary>When it was first seen, local time.</summary>
    public string FirstSeenText => FirstSeenUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);

    /// <summary>When it was last seen, local time.</summary>
    public string LastSeenText => LastSeenUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);

    /// <summary>What to search the web for: the host if known, else the address, with the program.</summary>
    public string SearchQuery => $"{HostName ?? Endpoint.RemoteAddress?.ToString()} {Process.Name}";

    /// <summary>Takes in a later sample.</summary>
    public void Update(TcpState state, DateTimeOffset seenUtc)
    {
        State = state;
        LastSeenUtc = seenUtc;
        IsOpen = true;
    }

    /// <summary>Marks it gone from the last sample.</summary>
    public void Close() => IsOpen = false;

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => $"{ProgramText} to {RemoteText}";
}
