using WinLevers.Core.Firewall;

namespace WinLevers.Core.Settings;

/// <summary>Reads and changes Windows Firewall rules.</summary>
/// <remarks>
/// Two kinds of change, both undone exactly. Any rule can be switched on or
/// off; only rules WinLevers added can be created or removed, so a revert
/// never deletes a rule someone else made. Failures surface as
/// <see cref="SettingAccessException"/>.
/// </remarks>
public interface IFirewallStore
{
    /// <summary>Every rule and the firewall's state. Never throws: a failure is in <see cref="FirewallScan.Problem"/>.</summary>
    FirewallScan Scan();

    /// <summary>Whether the rule with this key is on, or null if there is none.</summary>
    bool? IsEnabled(string key);

    /// <summary>Switches every rule with this key on or off.</summary>
    void SetEnabled(string key, bool enabled);

    /// <summary>The definition a WinLevers rule was created from, null if there is no rule by that name, empty if there is one without a definition.</summary>
    string? GetOwnRule(string name);

    /// <summary>Removes every rule by that name, then creates one from the definition unless it is null.</summary>
    void SetOwnRule(string name, string? definition);
}

/// <summary>An in-memory <see cref="IFirewallStore"/> for tests.</summary>
public sealed class InMemoryFirewall : IFirewallStore
{
    private readonly List<FirewallRule> _rules = [];
    private readonly Dictionary<string, string> _own = new(StringComparer.Ordinal);

    /// <summary>The firewall's state.</summary>
    public FirewallState State { get; set; } = new(FirewallProfiles.All, FirewallProfiles.Private);

    /// <summary>Adds an existing rule.</summary>
    public void Add(FirewallRule rule) => _rules.Add(rule);

    /// <summary>Whether a WinLevers rule by that name exists.</summary>
    public bool HasOwn(string name) => _own.ContainsKey(name);

    /// <inheritdoc/>
    public FirewallScan Scan() =>
        new([.. _rules, .. _own.Select(o => ToRule(o.Key, o.Value))], State);

    /// <inheritdoc/>
    public bool? IsEnabled(string key) => _rules.FirstOrDefault(r => r.Key == key)?.Enabled;

    /// <inheritdoc/>
    public void SetEnabled(string key, bool enabled)
    {
        if (!_rules.Any(r => r.Key == key))
        {
            throw new SettingAccessException($"There is no firewall rule {key}.");
        }

        for (var i = 0; i < _rules.Count; i++)
        {
            if (_rules[i].Key == key)
            {
                _rules[i] = _rules[i] with { Enabled = enabled };
            }
        }
    }

    /// <inheritdoc/>
    public string? GetOwnRule(string name) => _own.TryGetValue(name, out var definition) ? definition : null;

    /// <inheritdoc/>
    public void SetOwnRule(string name, string? definition)
    {
        _own.Remove(name);

        if (definition is not null)
        {
            _ = FirewallRuleSpec.Parse(definition) ?? throw new SettingAccessException($"{name} is not a firewall rule definition.");
            _own[name] = definition;
        }
    }

    // As Windows would list it: the definition at the end of its description.
    private static FirewallRule ToRule(string name, string definition)
    {
        var spec = FirewallRuleSpec.Parse(definition);

        return new FirewallRule(
            FirewallRules.Key(name), name, FirewallRules.Group, spec?.Direction ?? FirewallDirection.Out,
            spec?.Action ?? FirewallAction.Block, true, spec?.Profiles ?? FirewallProfiles.All, spec?.Program ?? string.Empty,
            string.Empty, spec?.Protocol ?? FirewallRules.AnyProtocol, spec?.LocalPorts ?? string.Empty,
            spec?.RemotePorts ?? string.Empty, spec?.RemoteAddresses ?? "*")
        {
            Description = $"Added by WinLevers.{FirewallRules.Marker}{definition}]",
        };
    }
}
