using System.Text.RegularExpressions;
using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Firewall;

/// <summary>A named set of firewall rules, applied and removed together.</summary>
/// <param name="Id">What it is known by; never changes.</param>
/// <param name="Name">What the page calls it.</param>
/// <param name="Summary">One line on what it does.</param>
/// <param name="Why">What it protects against, and what it may stop working.</param>
/// <param name="Rules">The rules it adds.</param>
public sealed record FirewallPackage(string Id, string Name, string Summary, string Why, IReadOnlyList<FirewallRuleSpec> Rules)
{
    /// <summary>Whether WinLevers ships it, rather than the user making it.</summary>
    public bool IsBuiltIn { get; init; } = true;
}

/// <summary>How much of a package is in place.</summary>
public enum PackageState
{
    /// <summary>None of its rules.</summary>
    NotApplied,

    /// <summary>Some of its rules, or rules by its names that differ from it.</summary>
    Partly,

    /// <summary>Every rule, as defined.</summary>
    Applied,
}

/// <summary>The packages WinLevers ships, and the ones a user makes.</summary>
/// <remarks>
/// Every rule blocks; none allows. A block rule wins over any allow rule in
/// Windows Firewall, so applying a package can only close things, and
/// removing it puts back exactly what was there.
/// </remarks>
public static partial class FirewallPackages
{
    /// <summary>The lever id package rules are journaled under.</summary>
    public const string LeverId = "firewall.package";

    /// <summary>The lever id switching an existing rule is journaled under.</summary>
    public const string RuleLeverId = "firewall.rule";

    // Every IPv4 address outside the private, shared, loopback, link-local
    // and multicast ranges, and every global IPv6 address: the internet.
    private const string Internet =
        "1.0.0.0-9.255.255.255,11.0.0.0-100.63.255.255,100.128.0.0-126.255.255.255,128.0.0.0-169.253.255.255," +
        "169.255.0.0-172.15.255.255,172.32.0.0-192.167.255.255,192.169.0.0-223.255.255.255,2000::/3";

    /// <summary>The packages WinLevers ships.</summary>
    public static IReadOnlyList<FirewallPackage> BuiltIn { get; } =
    [
        Package(
            "smb-to-internet",
            "Keep file sharing on the local network",
            "Blocks file-sharing connections (SMB, ports 445 and 139) to addresses on the internet.",
            "A link to \\\\some-server\\share on the internet makes Windows connect and offer your sign-in hash, which can be cracked offline. File sharing with PCs and NAS boxes on your own network keeps working.",
            ("SMB to the internet", FirewallDirection.Out, FirewallRules.Tcp, s => s with { RemotePorts = "445,139", RemoteAddresses = Internet })),
        Package(
            "name-poisoning",
            "Stop name guessing on the network",
            "Blocks LLMNR (UDP 5355) and NetBIOS name lookups (UDP 137), in and out.",
            "When a name is not in DNS, Windows asks the whole network who has it; anyone on the same Wi-Fi can answer and capture your sign-in hash. Networks that rely on NetBIOS names without DNS, rare outside very old setups, stop resolving those names.",
            ("LLMNR out", FirewallDirection.Out, FirewallRules.Udp, s => s with { RemotePorts = "5355" }),
            ("LLMNR in", FirewallDirection.In, FirewallRules.Udp, s => s with { LocalPorts = "5355" }),
            ("NetBIOS names out", FirewallDirection.Out, FirewallRules.Udp, s => s with { RemotePorts = "137" }),
            ("NetBIOS names in", FirewallDirection.In, FirewallRules.Udp, s => s with { LocalPorts = "137" })),
        Package(
            "remote-desktop",
            "Block Remote Desktop into this PC",
            "Blocks incoming Remote Desktop connections (port 3389), on every network.",
            "Remote Desktop exposed to a network is one of the most attacked doors into Windows. Connecting from this PC to others keeps working; connecting to this PC with Remote Desktop stops.",
            ("Remote Desktop TCP", FirewallDirection.In, FirewallRules.Tcp, s => s with { LocalPorts = "3389" }),
            ("Remote Desktop UDP", FirewallDirection.In, FirewallRules.Udp, s => s with { LocalPorts = "3389" })),
        Package(
            "public-sharing",
            "No file sharing on public networks",
            "Blocks incoming file and printer sharing on networks marked public.",
            "On a café's or a hotel's Wi-Fi, nobody needs to reach your shared folders. Private and work networks are not affected.",
            ("File sharing TCP on public networks", FirewallDirection.In, FirewallRules.Tcp, s => s with { LocalPorts = "445,139", Profiles = FirewallProfiles.Public }),
            ("NetBIOS on public networks", FirewallDirection.In, FirewallRules.Udp, s => s with { LocalPorts = "137,138", Profiles = FirewallProfiles.Public })),
        Package(
            "script-hosts",
            "Keep script hosts offline",
            "Blocks wscript, cscript, mshta and certutil from reaching the network.",
            "Malicious attachments often use these built-in tools to download the rest of an attack. Ordinary use rarely needs them online; scripts that download things with them stop working.",
            [.. new[] { "wscript", "cscript", "mshta", "certutil" }.SelectMany(tool => new[]
            {
                ($"{tool} (64-bit)", FirewallDirection.Out, FirewallRules.AnyProtocol, (Func<FirewallRuleSpec, FirewallRuleSpec>)(s => s with { Program = $@"%SystemRoot%\System32\{tool}.exe" })),
                ($"{tool} (32-bit)", FirewallDirection.Out, FirewallRules.AnyProtocol, (Func<FirewallRuleSpec, FirewallRuleSpec>)(s => s with { Program = $@"%SystemRoot%\SysWOW64\{tool}.exe" })),
            })]),
    ];

    /// <summary>A package that keeps one program off the network.</summary>
    /// <param name="programPath">The program's full path.</param>
    /// <param name="inbound">Whether to block connections to it as well as from it.</param>
    /// <exception cref="ArgumentException">The path is not a full path to an .exe.</exception>
    public static FirewallPackage BlockProgram(string programPath, bool inbound)
    {
        var path = programPath.Trim();

        if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Choose a program: a full path to an .exe file.", nameof(programPath));
        }

        var file = Path.GetFileNameWithoutExtension(path);
        var id = "block-" + Slug().Replace(file.ToLowerInvariant(), "-").Trim('-') + "-" + FirewallRules.Key(path.ToUpperInvariant())[..6].ToLowerInvariant();
        var name = $"Block {file}";

        var rules = new List<(string, FirewallDirection, int, Func<FirewallRuleSpec, FirewallRuleSpec>)>
        {
            ($"{file} out", FirewallDirection.Out, FirewallRules.AnyProtocol, s => s with { Program = path }),
        };

        if (inbound)
        {
            rules.Add(($"{file} in", FirewallDirection.In, FirewallRules.AnyProtocol, s => s with { Program = path }));
        }

        return Package(id, name, $"Keeps {path} off the network.", "Made by you. Removing the package lets it back online.", [.. rules]) with { IsBuiltIn = false };
    }

    /// <summary>How much of a package is in place, from the definitions now in the firewall.</summary>
    public static PackageState StateOf(FirewallPackage package, Func<string, string?> current)
    {
        var present = package.Rules.Count(r => current(r.Name) is not null);
        var exact = package.Rules.Count(r => current(r.Name) == r.Serialize());

        return exact == package.Rules.Count ? PackageState.Applied
            : present == 0 ? PackageState.NotApplied
            : PackageState.Partly;
    }

    /// <summary>The batch that adds whatever of the package is missing or different.</summary>
    public static BatchPlan PlanApply(FirewallPackage package, Func<string, string?> current)
    {
        var ops = new List<WriteOp>();
        var rejections = new List<PlanRejection>();

        foreach (var rule in package.Rules)
        {
            var now = current(rule.Name);
            var wanted = rule.Serialize();

            if (now == wanted)
            {
                rejections.Add(new PlanRejection(LeverId, KeyFor(package), package.Name, RejectionReason.AlreadyAtTarget, $"{rule.Name} is already there."));
                continue;
            }

            ops.Add(Op(package, rule.Name, now, wanted));
        }

        return Plan(ops, rejections);
    }

    /// <summary>The batch that removes every rule of the package that is there.</summary>
    public static BatchPlan PlanRemove(FirewallPackage package, Func<string, string?> current)
    {
        var ops = new List<WriteOp>();
        var rejections = new List<PlanRejection>();

        foreach (var rule in package.Rules)
        {
            if (current(rule.Name) is not { } now)
            {
                rejections.Add(new PlanRejection(LeverId, KeyFor(package), package.Name, RejectionReason.AlreadyAtTarget, $"{rule.Name} is not there."));
                continue;
            }

            ops.Add(Op(package, rule.Name, now, null));
        }

        return Plan(ops, rejections);
    }

    /// <summary>The batch that switches existing rules on or off.</summary>
    public static BatchPlan PlanSwitch(IEnumerable<FirewallRule> rules, bool on)
    {
        var ops = new List<WriteOp>();
        var rejections = new List<PlanRejection>();

        foreach (var rule in rules.DistinctBy(r => r.Key))
        {
            var key = new AppKey($"firewall-rule:{rule.Key}");

            if (rule.Enabled == on)
            {
                rejections.Add(new PlanRejection(RuleLeverId, key, rule.Name, RejectionReason.AlreadyAtTarget, on ? "Already on." : "Already off."));
                continue;
            }

            ops.Add(new WriteOp(
                RuleLeverId,
                key,
                rule.Name,
                LeverScope.Machine,
                $"{(rule.Direction == FirewallDirection.In ? "Inbound" : "Outbound")} · {rule.Action}",
                SettingAddress.FirewallRuleEnabled(rule.Key),
                RegistryValue.DWord(rule.Enabled ? 1 : 0),
                RegistryValue.DWord(on ? 1 : 0)));
        }

        return Plan(ops, rejections);
    }

    private static WriteOp Op(FirewallPackage package, string ruleName, string? now, string? wanted) => new(
        LeverId,
        KeyFor(package),
        package.Name,
        LeverScope.Machine,
        ruleName,
        SettingAddress.FirewallOwnRule(ruleName),
        now is null ? null : RegistryValue.String(now),
        wanted is null ? null : RegistryValue.String(wanted));

    private static AppKey KeyFor(FirewallPackage package) => new($"firewall-package:{package.Id}");

    private static BatchPlan Plan(List<WriteOp> ops, List<PlanRejection> rejections) =>
        new(ops, rejections, new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Select(o => o.AppKey).Distinct().Count(),
            NotApplicableAppCount: 0,
            AlreadyAtTargetCount: rejections.Count,
            UnrecognisedCount: 0,
            SystemComponentAppCount: 0));

    private static FirewallPackage Package(string id, string name, string summary, string why,
        params (string Title, FirewallDirection Direction, int Protocol, Func<FirewallRuleSpec, FirewallRuleSpec> Shape)[] rules) =>
        new(id, name, summary, why,
        [
            .. rules.Select(r => r.Shape(new FirewallRuleSpec($"{FirewallRules.NamePrefix}{name} · {r.Title}", r.Direction, FirewallAction.Block, r.Protocol)
            {
                Description = $"{summary} Part of the WinLevers package \"{name}\".",
            })),
        ]);

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex Slug();
}
