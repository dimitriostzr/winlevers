namespace WinLevers.Core.Tools;

/// <summary>A network adapter and the DNS servers it uses.</summary>
/// <param name="Index">Its interface index, which netsh accepts.</param>
/// <param name="Name">"Wi-Fi", "Ethernet".</param>
/// <param name="Description">The hardware's name.</param>
/// <param name="Current">The servers it uses now.</param>
/// <param name="IsAutomatic">Whether they come from the network (DHCP) rather than being set by hand.</param>
public sealed record DnsAdapter(int Index, string Name, string Description, IReadOnlyList<string> Current, bool IsAutomatic);

/// <summary>A DNS provider to switch to, or a configuration the user saved.</summary>
/// <param name="Name">"Cloudflare".</param>
/// <param name="Description">What it is for.</param>
/// <param name="Servers">Its addresses.</param>
/// <param name="IsCustom">Whether the user made it.</param>
public sealed record DnsPreset(string Name, string Description, DnsServers Servers, bool IsCustom = false)
{
    /// <summary>The well-known public resolvers.</summary>
    public static IReadOnlyList<DnsPreset> BuiltIn { get; } =
    [
        new("Automatic", "Whatever the network hands out, usually the router. Windows' default.", DnsServers.Dhcp),
        new("Cloudflare", "Fast, and does not keep logs that identify you.", new(false, ["1.1.1.1", "1.0.0.1"], ["2606:4700:4700::1111", "2606:4700:4700::1001"])),
        new("Cloudflare, blocks malware", "Cloudflare, refusing names known to spread malware.", new(false, ["1.1.1.2", "1.0.0.2"], ["2606:4700:4700::1112", "2606:4700:4700::1002"])),
        new("Cloudflare for families", "Blocks malware and adult content.", new(false, ["1.1.1.3", "1.0.0.3"], ["2606:4700:4700::1113", "2606:4700:4700::1003"])),
        new("Google", "Google Public DNS.", new(false, ["8.8.8.8", "8.8.4.4"], ["2001:4860:4860::8888", "2001:4860:4860::8844"])),
        new("Quad9", "Blocks names known to be malicious; run by a Swiss non-profit.", new(false, ["9.9.9.9", "149.112.112.112"], ["2620:fe::fe", "2620:fe::9"])),
        new("AdGuard", "Blocks ads and trackers for every app on the PC.", new(false, ["94.140.14.14", "94.140.15.15"], ["2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff"])),
        new("OpenDNS", "Cisco's resolver, with phishing protection.", new(false, ["208.67.222.222", "208.67.220.220"], ["2620:119:35::35", "2620:119:53::53"])),
    ];
}

/// <summary>Reads adapters' DNS settings, flushes the cache, and times resolvers.</summary>
public interface IDnsTools
{
    /// <summary>Every adapter that is up, with its DNS servers. Never throws.</summary>
    IReadOnlyList<DnsAdapter> Adapters();

    /// <summary>Empties Windows' DNS cache, so new settings and hosts entries apply at once.</summary>
    bool Flush();

    /// <summary>How long a resolver takes to answer one question, or null when it does not answer.</summary>
    Task<long?> TimeAsync(string server, string name, CancellationToken cancellationToken);
}

/// <summary>Saves the user's own DNS configurations.</summary>
public interface IDnsPresetStore
{
    /// <summary>The saved configurations.</summary>
    IReadOnlyList<DnsPreset> Load();

    /// <summary>Replaces them. A failure is swallowed.</summary>
    void Save(IReadOnlyList<DnsPreset> presets);
}

/// <summary>A saved Wi-Fi network.</summary>
/// <param name="Name">The profile's name, usually the network's.</param>
/// <param name="Security">"WPA2-Personal", "Open".</param>
/// <param name="ConnectsAutomatically">Whether Windows joins it on its own.</param>
/// <param name="IsConnected">Whether the PC is on it now.</param>
public sealed record WifiProfile(string Name, string Security, bool ConnectsAutomatically, bool IsConnected);

/// <summary>The network the PC is on now.</summary>
/// <param name="Ssid">Its name.</param>
/// <param name="SignalPercent">Signal quality, 0 to 100.</param>
/// <param name="Bssid">The access point's address.</param>
/// <param name="Security">How it is secured.</param>
public sealed record WifiConnection(string Ssid, int SignalPercent, string Bssid, string Security);

/// <summary>Saved Wi-Fi networks, through the WLAN API.</summary>
public interface IWifi
{
    /// <summary>The saved networks and the current one, or why they could not be read. Never throws.</summary>
    (IReadOnlyList<WifiProfile> Profiles, WifiConnection? Current, string? Problem) Read();

    /// <summary>Forgets a network; returns null when done, or why not (needing administrator rights among them).</summary>
    string? Forget(string profile);

    /// <summary>A network's password, in this process; needs administrator rights, so it runs in the helper. Null when it has none.</summary>
    string? Key(string profile);
}

/// <summary>One restore point.</summary>
/// <param name="Sequence">Its number.</param>
/// <param name="Description">What made it, or what the user called it.</param>
/// <param name="Created">When.</param>
/// <param name="Kind">"Installed an app", "Windows Update", "Made by hand".</param>
public sealed record RestorePoint(int Sequence, string Description, DateTimeOffset Created, string Kind)
{
    /// <summary>What a restore point's type number means.</summary>
    public static string KindName(int type) => type switch
    {
        0 => "App installed",
        1 => "App removed",
        10 => "Driver installed",
        12 => "Made by hand",
        13 => "Cancelled operation",
        _ => "Other",
    };
}

/// <summary>Lists and makes restore points; both need administrator rights, so they run in the helper.</summary>
public interface IRestorePoints
{
    /// <summary>Every restore point, newest first, or why not.</summary>
    (IReadOnlyList<RestorePoint> Points, string? Problem) List();

    /// <summary>Makes one; returns null when made, or why not.</summary>
    string? Create(string description);

    /// <summary>Whether System Protection is on for the system drive, when it can be told.</summary>
    bool? IsProtectionOn();
}
