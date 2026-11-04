using System.Collections.ObjectModel;
using System.Net;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Network;

namespace WinLevers.Presentation.Network;

/// <summary>The Tools page: ping, trace route, look up a name, check a port. Each runs only when its button is pressed.</summary>
public sealed partial class NetToolsViewModel(INetTools tools) : ObservableObject
{
    private const int MaxHops = 30;
    private CancellationTokenSource? _stop;

    /// <summary>The host the tools work on: a name or an address, with ":port" for a port check.</summary>
    [ObservableProperty]
    public partial string Target { get; set; } = "1.1.1.1";

    /// <summary>The port to check when the target does not name one.</summary>
    [ObservableProperty]
    public partial string Port { get; set; } = "443";

    /// <summary>Whether a tool is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    /// <summary>Which tool ran last.</summary>
    [ObservableProperty]
    public partial string Heading { get; set; } = "Results";

    /// <summary>A one-line summary of the last run.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = "Pick a tool. Nothing is sent until you press one.";

    /// <summary>Whether a button can be pressed.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The last run's lines.</summary>
    public ObservableCollection<string> Lines { get; } = [];

    /// <summary>Sends ten pings, one a second.</summary>
    public Task PingAsync() => RunAsync($"Ping {Host}", async token =>
    {
        var times = new List<long>();

        for (var i = 1; i <= 10 && !token.IsCancellationRequested; i++)
        {
            var (ms, problem, address) = await tools.PingAsync(Host, 128, 2000, token);
            Lines.Add(ms is { } t && problem is null ? $"{i,2}  reply from {address}  {t} ms" : $"{i,2}  {problem}");

            if (ms is { } time && problem is null)
            {
                times.Add(time);
            }

            await Task.Delay(1000, token);
        }

        var sent = Lines.Count;
        Summary = times.Count == 0
            ? $"No replies to {sent} pings."
            : $"{times.Count} of {sent} replied · lost {100 * (sent - times.Count) / sent}% · min {times.Min()} ms, avg {times.Average():0} ms, max {times.Max()} ms";
    });

    /// <summary>Finds each router on the way, by pinging with a rising time-to-live.</summary>
    public Task TraceAsync() => RunAsync($"Trace route to {Host}", async token =>
    {
        for (var ttl = 1; ttl <= MaxHops && !token.IsCancellationRequested; ttl++)
        {
            var (ms, problem, address) = await tools.PingAsync(Host, ttl, 3000, token);
            var name = address is null ? null : await tools.ReverseAsync(address, token);
            var who = address is null ? "*" : name is null ? address.ToString() : $"{name} ({address})";

            Lines.Add(ms is { } t ? $"{ttl,2}  {t,4} ms  {who}" : $"{ttl,2}     *     {problem}");

            if (problem is null && ms is not null)
            {
                Summary = $"Reached {Host} in {ttl} {(ttl == 1 ? "hop" : "hops")}.";
                return;
            }
        }

        Summary = $"Did not reach {Host} within {MaxHops} hops.";
    });

    /// <summary>Resolves the name to its addresses, and each address back to a name.</summary>
    public Task LookUpAsync() => RunAsync($"Look up {Host}", async token =>
    {
        var (addresses, problem) = await tools.LookUpAsync(Host, token);

        if (problem is not null)
        {
            Summary = problem;
            return;
        }

        foreach (var address in addresses)
        {
            var back = await tools.ReverseAsync(address, token);
            Lines.Add($"{(address.AddressFamily == AddressFamily.InterNetworkV6 ? "IPv6" : "IPv4")}  {address}{(back is null ? string.Empty : $"  ←  {back}")}");
        }

        Summary = addresses.Count == 1 ? "1 address." : $"{addresses.Count} addresses.";
    });

    /// <summary>Tries a TCP connection to the port.</summary>
    public Task CheckPortAsync() => RunAsync("Check a port", async token =>
    {
        var (host, port) = NetInput.HostAndPort(Target, int.TryParse(Port, out var p) ? p : null);

        if (port is null)
        {
            Summary = "Give a port between 1 and 65535.";
            return;
        }

        Heading = $"Port {port} on {host}";
        var (open, ms, problem) = await tools.PortAsync(host, port.Value, 4000, token);
        Lines.Add(open ? $"Open: accepted a connection in {ms} ms ({LanPorts.Name(port.Value)})" : $"Not open: {problem}");
        Summary = open ? "Open." : "Not open.";
    });

    /// <summary>Stops the tool that is running.</summary>
    public void Stop() => _stop?.Cancel();

    private string Host => NetInput.HostAndPort(Target).Host;

    private async Task RunAsync(string heading, Func<CancellationToken, Task> run)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(Host))
        {
            return;
        }

        IsBusy = true;
        Heading = heading;
        Summary = "Running…";
        Lines.Clear();
        _stop = new CancellationTokenSource();

        try
        {
            await run(_stop.Token);
        }
        catch (OperationCanceledException)
        {
            Summary = "Stopped.";
        }
        finally
        {
            _stop.Dispose();
            _stop = null;
            IsBusy = false;
        }
    }
}
