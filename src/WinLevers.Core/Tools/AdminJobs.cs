using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using WinLevers.Core.Updates;

namespace WinLevers.Core.Tools;

/// <summary>The jobs the small tools hand to the administrator helper, and the checks the helper makes before running one.</summary>
/// <remarks>
/// They ride the same one-prompt pipeline as updates and uninstalls. The
/// helper runs as an administrator on a file a standard user wrote, so every
/// job is checked against what WinLevers itself would have asked for: a
/// cleanup is a known category, never a path; a DNS change is addresses that
/// parse; a hosts file is lines that look like a hosts file.
/// </remarks>
public static partial class AdminJob
{
    /// <summary>The longest hosts file the helper writes.</summary>
    public const int MaxHostsLength = 4 * 1024 * 1024;

    /// <summary>Empty a cleanup category that needs administrator rights.</summary>
    public static UpdateJob Cleanup(string key, string name) => new(UpdateJobKind.Cleanup, key, null, name);

    /// <summary>Set one adapter's DNS servers, or hand them back to DHCP.</summary>
    public static UpdateJob Dns(int interfaceIndex, string adapter, DnsServers servers) =>
        new(UpdateJobKind.Dns, interfaceIndex.ToString(CultureInfo.InvariantCulture), null, adapter) { Payload = servers.Encode() };

    /// <summary>Replace the hosts file with this text.</summary>
    public static UpdateJob Hosts(string content) => new(UpdateJobKind.Hosts, "hosts", null, "Hosts file") { Payload = content };

    /// <summary>Make a restore point with this description.</summary>
    public static UpdateJob CreateRestorePoint(string description) => new(UpdateJobKind.RestorePoint, "create", null, "Restore point") { Payload = description };

    /// <summary>List the restore points; the answer comes back in the outcome's message.</summary>
    public static UpdateJob ListRestorePoints() => new(UpdateJobKind.RestorePoint, "list", null, "Restore points");

    /// <summary>Read a saved Wi-Fi network's password; it comes back in the outcome's message.</summary>
    public static UpdateJob WifiKey(string profile) => new(UpdateJobKind.Wifi, "key", null, profile) { Payload = profile };

    /// <summary>Forget a saved Wi-Fi network.</summary>
    public static UpdateJob WifiForget(string profile) => new(UpdateJobKind.Wifi, "forget", null, profile) { Payload = profile };

    /// <summary>Why the helper refuses a tool job, or null when it will run it.</summary>
    public static string? Refusal(UpdateJob job) => job.Kind switch
    {
        UpdateJobKind.Cleanup when !CleanupCatalog.AdminKeys.Contains(job.Id) => $"\"{job.Id}\" is not a cleanup WinLevers offers.",
        UpdateJobKind.Dns when !int.TryParse(job.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index <= 0 => "Not an adapter number.",
        UpdateJobKind.Dns when DnsServers.Decode(job.Payload) is null => "Not a list of DNS server addresses.",
        UpdateJobKind.Hosts when HostsProblem(job.Payload) is { } problem => problem,
        UpdateJobKind.RestorePoint when job.Id is not ("create" or "list") => "Unknown restore point job.",
        UpdateJobKind.RestorePoint when job.Id == "create" && !IsPlainText(job.Payload, 64) => "A restore point description is plain text up to 64 characters.",
        UpdateJobKind.Wifi when job.Id is not ("key" or "forget") => "Unknown Wi-Fi job.",
        UpdateJobKind.Wifi when !IsPlainText(job.Payload, 256) => "Not a Wi-Fi profile name.",
        _ => null,
    };

    /// <summary>Why this text is not a hosts file the helper will write, or null.</summary>
    public static string? HostsProblem(string? content)
    {
        if (content is null || content.Length > MaxHostsLength)
        {
            return "The hosts file is missing or too large.";
        }

        foreach (var raw in content.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();

            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var hash = line.IndexOf('#');
            var parts = (hash >= 0 ? line[..hash] : line).Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length < 2 || !IPAddress.TryParse(parts[0], out _) || parts.Skip(1).Any(h => !HostName().IsMatch(h)))
            {
                return $"Not a hosts file line: \"{(line.Length > 80 ? line[..80] + "…" : line)}\"";
            }
        }

        return null;
    }

    private static bool IsPlainText(string? text, int max) =>
        text is { Length: > 0 } && text.Length <= max && !text.Any(char.IsControl);

    // Host-name characters only. Real hosts files carry trailing dots
    // (fully qualified names) and odd entries Windows simply ignores; the
    // check is that the file is a hosts file, not that every name is valid.
    [GeneratedRegex(@"^[A-Za-z0-9_\-.*]{1,255}\z")]
    private static partial Regex HostName();
}

/// <summary>An adapter's DNS servers: either automatic (from DHCP or the router) or a list for IPv4 and one for IPv6.</summary>
/// <param name="Automatic">Whether the adapter takes its servers from DHCP.</param>
/// <param name="V4">IPv4 servers, in order.</param>
/// <param name="V6">IPv6 servers, in order.</param>
public sealed record DnsServers(bool Automatic, IReadOnlyList<string> V4, IReadOnlyList<string> V6)
{
    /// <summary>Back to DHCP.</summary>
    public static DnsServers Dhcp { get; } = new(true, [], []);

    /// <summary>"dhcp" or "v4=1.1.1.1,1.0.0.1;v6=2606:4700:4700::1111".</summary>
    public string Encode() => Automatic ? "dhcp" : $"v4={string.Join(',', V4)};v6={string.Join(',', V6)}";

    /// <summary>Reads <see cref="Encode"/> back, or null when anything does not parse: at most four of each, each the right family.</summary>
    public static DnsServers? Decode(string? text)
    {
        if (text == "dhcp")
        {
            return Dhcp;
        }

        var split = text?.IndexOf(";v6=", StringComparison.Ordinal) ?? -1;

        if (text is null || !text.StartsWith("v4=", StringComparison.Ordinal) || split < 0)
        {
            return null;
        }

        static string[]? List(string part, AddressFamily family)
        {
            var items = part.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return items.Length <= 4 && items.All(i => IPAddress.TryParse(i, out var ip) && ip.AddressFamily == family) ? items : null;
        }

        var v4 = List(text[3..split], AddressFamily.InterNetwork);
        var v6 = List(text[(split + 4)..], AddressFamily.InterNetworkV6);

        return v4 is null || v6 is null || v4.Length + v6.Length == 0 ? null : new DnsServers(false, v4, v6);
    }

    /// <summary>"1.1.1.1, 1.0.0.1" or "Automatic".</summary>
    public override string ToString() => Automatic ? "Automatic (from the network)" : string.Join(", ", V4.Concat(V6));
}
