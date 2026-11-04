using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinLevers.Core.Firewall;

/// <summary>Which way traffic goes.</summary>
public enum FirewallDirection
{
    /// <summary>Into this PC.</summary>
    In = 1,

    /// <summary>Out of this PC.</summary>
    Out = 2,
}

/// <summary>What a rule does with the traffic it matches.</summary>
public enum FirewallAction
{
    /// <summary>Drops it.</summary>
    Block = 0,

    /// <summary>Lets it through.</summary>
    Allow = 1,
}

/// <summary>The network kinds a rule applies to, as Windows numbers them.</summary>
[Flags]
public enum FirewallProfiles
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>A network with a domain controller.</summary>
    Domain = 1,

    /// <summary>A network marked private, such as home.</summary>
    Private = 2,

    /// <summary>A network marked public, such as a café's Wi-Fi.</summary>
    Public = 4,

    /// <summary>Every kind.</summary>
    All = Domain | Private | Public,
}

/// <summary>One rule in Windows Firewall, as the Rules page lists it.</summary>
/// <param name="Key">What WinLevers knows it by; see <see cref="FirewallRules.Key"/>.</param>
/// <param name="Name">Its name, with resource strings resolved.</param>
/// <param name="Group">Its group, resolved, or empty.</param>
/// <param name="Direction">Inbound or outbound.</param>
/// <param name="Action">Allow or block.</param>
/// <param name="Enabled">Whether it is in force.</param>
/// <param name="Profiles">The network kinds it applies to.</param>
/// <param name="Program">The program it is for, or empty for any.</param>
/// <param name="Service">The service it is for, or empty.</param>
/// <param name="Protocol">IANA protocol number; 256 is any.</param>
/// <param name="LocalPorts">Local ports, or empty for any.</param>
/// <param name="RemotePorts">Remote ports, or empty for any.</param>
/// <param name="RemoteAddresses">Remote addresses, or "*".</param>
public sealed record FirewallRule(
    string Key,
    string Name,
    string Group,
    FirewallDirection Direction,
    FirewallAction Action,
    bool Enabled,
    FirewallProfiles Profiles,
    string Program,
    string Service,
    int Protocol,
    string LocalPorts,
    string RemotePorts,
    string RemoteAddresses)
{
    /// <summary>What it says about itself, resolved.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Whether it is a Store app's rule, which applies inside that app's sandbox only, not to desktop programs.</summary>
    /// <remarks>Known by a package id, or by a name or group that is the package's own resource string, @{…}.</remarks>
    public bool IsForAppPackage { get; init; }

    /// <summary>A limit Windows applies that the rule's fields do not show, in words, or empty.</summary>
    /// <remarks>
    /// The Wi-Fi Direct rules say "any port" but carry a keyword, stored only
    /// in the registry, that confines them to Wi-Fi Direct traffic.
    /// </remarks>
    public string HiddenLimit { get; init; } = string.Empty;

    /// <summary>Whether Windows or a Store app put it there: its name or group is a resource string.</summary>
    public bool IsBuiltIn { get; init; }

    /// <summary>Whether a WinLevers package added it.</summary>
    public bool IsWinLevers => Name.StartsWith(FirewallRules.NamePrefix, StringComparison.Ordinal);
}

/// <summary>What the firewall itself is doing: on or off per network kind, and which kind this network is.</summary>
/// <param name="On">The kinds the firewall is on for.</param>
/// <param name="Current">The kinds of the networks this PC is on now.</param>
public sealed record FirewallState(FirewallProfiles On, FirewallProfiles Current)
{
    /// <summary>The kinds of network where inbound traffic no rule allows is blocked: Windows' default.</summary>
    public FirewallProfiles InboundBlockedByDefault { get; init; } = FirewallProfiles.All;

    /// <summary>The kinds of network where outbound traffic no rule allows is blocked; Windows' default is none.</summary>
    public FirewallProfiles OutboundBlockedByDefault { get; init; }
}

/// <summary>Every rule, and the firewall's state.</summary>
public sealed record FirewallScan(IReadOnlyList<FirewallRule> Rules, FirewallState State, string? Problem = null);

/// <summary>A rule WinLevers adds: everything Windows needs to create it.</summary>
/// <param name="Name">Its full name; <see cref="FirewallRules.NamePrefix"/> and the package come first.</param>
/// <param name="Direction">Inbound or outbound.</param>
/// <param name="Action">Allow or block.</param>
/// <param name="Protocol">IANA protocol number: 6 TCP, 17 UDP, 256 any.</param>
/// <remarks>
/// Written into the rule's description when the rule is created and read
/// from there, so what WinLevers reads back is exactly what it wrote. Windows
/// rewrites some fields as it stores them, 10.0.0.0/8 as
/// 10.0.0.0/255.0.0.0 for one, and a rule rebuilt from its fields would not
/// compare equal to the one asked for.
/// </remarks>
public sealed record FirewallRuleSpec(string Name, FirewallDirection Direction, FirewallAction Action, int Protocol)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The program, which may use %SystemRoot% and the like, or null for any.</summary>
    public string? Program { get; init; }

    /// <summary>Remote ports, such as "445,139", or null for any.</summary>
    public string? RemotePorts { get; init; }

    /// <summary>Local ports, or null for any.</summary>
    public string? LocalPorts { get; init; }

    /// <summary>Remote addresses, or null for any.</summary>
    public string? RemoteAddresses { get; init; }

    /// <summary>The network kinds it applies to.</summary>
    public FirewallProfiles Profiles { get; init; } = FirewallProfiles.All;

    /// <summary>A sentence on what it is for.</summary>
    /// <remarks>
    /// Not part of the definition: it already sits in front of it in the rule's
    /// description, and a rule put back from the journal is the same rule
    /// with a plainer sentence.
    /// </remarks>
    [JsonIgnore]
    public string? Description { get; init; }

    /// <summary>The definition as one line of JSON: what the journal records.</summary>
    public string Serialize() => JsonSerializer.Serialize(this, Options);

    /// <summary>A definition read back, or null if the text is not one.</summary>
    public static FirewallRuleSpec? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<FirewallRuleSpec>(text, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Naming and identifying rules.</summary>
public static class FirewallRules
{
    /// <summary>What every rule WinLevers adds is called first.</summary>
    public const string NamePrefix = "WinLevers · ";

    /// <summary>The group every rule WinLevers adds is in, so Windows' own tools show them together.</summary>
    public const string Group = "WinLevers";

    /// <summary>What comes before the definition in a WinLevers rule's description.</summary>
    public const string Marker = " [WinLevers definition: ";

    /// <summary>Protocol numbers.</summary>
    public const int Tcp = 6, Udp = 17, AnyProtocol = 256;

    /// <summary>A stable key for an existing rule, from everything that defines it except whether it is on.</summary>
    /// <remarks>
    /// Windows Firewall's API has no id for a rule, and names repeat: a PC
    /// has a "Microsoft Edge (mDNS-In)" for Edge and another for WebView2. The
    /// raw fields, resource strings unresolved, tell them apart; two rules
    /// alike in every one of them do the same thing, and are switched together.
    /// </remarks>
    public static string Key(params object?[] fields)
    {
        var text = string.Join('\u001f', fields.Select(f => f?.ToString() ?? string.Empty));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..20];
    }

    /// <summary>The description a WinLevers rule is created with: the sentence, then the definition.</summary>
    public static string DescriptionFor(FirewallRuleSpec spec) =>
        $"{spec.Description ?? "Added by WinLevers."}{Marker}{spec.Serialize()}]";

    /// <summary>The definition in a description, or null if it holds none.</summary>
    public static string? DefinitionIn(string? description)
    {
        if (description is null)
        {
            return null;
        }

        var at = description.LastIndexOf(Marker, StringComparison.Ordinal);

        return at < 0 || !description.EndsWith(']')
            ? null
            : description[(at + Marker.Length)..^1];
    }

    /// <summary>"TCP 445, 139", "UDP", "Any" and the like.</summary>
    public static string ProtocolText(int protocol, string? ports)
    {
        var name = protocol switch
        {
            Tcp => "TCP",
            Udp => "UDP",
            1 => "ICMPv4",
            58 => "ICMPv6",
            AnyProtocol => "Any",
            _ => $"Protocol {protocol}",
        };

        return string.IsNullOrEmpty(ports) || ports == "*" ? name : $"{name} {ports.Replace(",", ", ", StringComparison.Ordinal)}";
    }

    /// <summary>"All networks", "Public", "Private, Public" and the like.</summary>
    public static string ProfilesText(FirewallProfiles profiles)
    {
        if ((profiles & FirewallProfiles.All) == FirewallProfiles.All)
        {
            return "All networks";
        }

        var names = new List<string>();

        if (profiles.HasFlag(FirewallProfiles.Domain)) names.Add("Domain");
        if (profiles.HasFlag(FirewallProfiles.Private)) names.Add("Private");
        if (profiles.HasFlag(FirewallProfiles.Public)) names.Add("Public");

        return names.Count == 0 ? "No network" : string.Join(", ", names);
    }
}
