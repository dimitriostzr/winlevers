using System.Net;
using System.Net.Sockets;
using WinLevers.Core.Network;

namespace WinLevers.Windows.Network;

/// <summary>Reverse DNS through Windows' resolver, with a short timeout.</summary>
public sealed class DnsHostNames : IHostNames
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    /// <inheritdoc/>
    public async Task<string?> NameOfAsync(IPAddress address)
    {
        try
        {
            using var cancel = new CancellationTokenSource(Timeout);
            var entry = await Dns.GetHostEntryAsync(address.ToString(), cancel.Token);
            return string.IsNullOrEmpty(entry.HostName) || entry.HostName == address.ToString() ? null : entry.HostName;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }
}
