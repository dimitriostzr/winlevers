using System.Collections;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using WinLevers.Core.Firewall;
using WinLevers.Core.Settings;
using WinLevers.Windows.Startup;

namespace WinLevers.Windows.Firewall;

/// <summary>Windows Firewall rules through its own COM API, the one wf.msc and netsh use.</summary>
/// <remarks>
/// Reading needs no administrator rights; changing a rule does, so changes
/// run in the administrator helper like any machine-wide setting. Late-bound
/// through <c>HNetCfg.FwPolicy2</c>, as the scheduled task store is. Only the
/// enabled switch of other programs' rules is ever written; rules are only
/// created or removed when their name says WinLevers made them.
/// </remarks>
public sealed class WindowsFirewall : IFirewallStore
{
    // The firewall rejects a rule it does not hold with "file not found".
    private const int NotFound = unchecked((int)0x80070002);

    /// <inheritdoc/>
    public FirewallScan Scan()
    {
        try
        {
            dynamic policy = Policy();
            var rules = new List<FirewallRule>();

            foreach (var rule in All((object)policy))
            {
                rules.Add(ToRule(rule));
            }

            var on = FirewallProfiles.None;
            var inboundBlocked = FirewallProfiles.None;
            var outboundBlocked = FirewallProfiles.None;

            // NET_FW_ACTION: 0 block, 1 allow.
            foreach (var profile in new[] { FirewallProfiles.Domain, FirewallProfiles.Private, FirewallProfiles.Public })
            {
                if ((bool)policy.FirewallEnabled[(int)profile]) on |= profile;
                if ((int)policy.DefaultInboundAction[(int)profile] == 0) inboundBlocked |= profile;
                if ((int)policy.DefaultOutboundAction[(int)profile] == 0) outboundBlocked |= profile;
            }

            return new FirewallScan(rules, new FirewallState(on, (FirewallProfiles)(int)policy.CurrentProfileTypes)
            {
                InboundBlockedByDefault = inboundBlocked,
                OutboundBlockedByDefault = outboundBlocked,
            });
        }
        catch (Exception exception) when (IsAccessFailure(exception))
        {
            return new FirewallScan([], new FirewallState(FirewallProfiles.None, FirewallProfiles.None),
                $"Windows Firewall could not be read: {exception.Message.Trim()}");
        }
    }

    /// <inheritdoc/>
    public bool? IsEnabled(string key)
    {
        try
        {
            return Matching(Policy(), key).Select(r => (bool?)(bool)r.Enabled).FirstOrDefault();
        }
        catch (Exception exception) when (IsAccessFailure(exception))
        {
            throw new SettingAccessException($"Could not read firewall rule {key}: {exception.Message.Trim()}", exception);
        }
    }

    /// <inheritdoc/>
    public void SetEnabled(string key, bool enabled)
    {
        try
        {
            var rules = Matching(Policy(), key).ToList();

            if (rules.Count == 0)
            {
                throw new SettingAccessException("That firewall rule is no longer there.");
            }

            foreach (var rule in rules)
            {
                rule.Enabled = enabled;
            }
        }
        catch (Exception exception) when (IsAccessFailure(exception))
        {
            throw new SettingAccessException($"Could not switch the firewall rule: {Reason(exception)}", exception);
        }
    }

    /// <inheritdoc/>
    public string? GetOwnRule(string name)
    {
        try
        {
            dynamic? rule = Named(Policy(), name);
            return rule is null ? null : FirewallRules.DefinitionIn((string?)rule.Description) ?? string.Empty;
        }
        catch (Exception exception) when (IsAccessFailure(exception))
        {
            throw new SettingAccessException($"Could not read firewall rule \"{name}\": {exception.Message.Trim()}", exception);
        }
    }

    /// <inheritdoc/>
    public void SetOwnRule(string name, string? definition)
    {
        FirewallRuleSpec? spec = null;

        if (definition is not null && (spec = FirewallRuleSpec.Parse(definition)) is null)
        {
            throw new SettingAccessException($"\"{name}\" has no definition WinLevers can read, so it was not created.");
        }

        if (spec is not null && spec.Name != name)
        {
            throw new SettingAccessException($"The definition for \"{name}\" is for another rule.");
        }

        try
        {
            dynamic policy = Policy();

            // Remove takes one rule a call, and an earlier attempt or a copy
            // made by hand may have left more than one by this name.
            for (var i = 0; i < 64 && Named((object)policy, name) is not null; i++)
            {
                policy.Rules.Remove(name);
            }

            if (spec is null)
            {
                return;
            }

            policy.Rules.Add(Build(spec));
        }
        catch (Exception exception) when (IsAccessFailure(exception))
        {
            throw new SettingAccessException($"Could not change firewall rule \"{name}\": {Reason(exception)}", exception);
        }
    }

    /// <summary>The rule object for a definition, not yet added: where the API checks every field.</summary>
    /// <exception cref="ArgumentException">Windows refuses a field.</exception>
    public static object Build(FirewallRuleSpec spec)
    {
        dynamic rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: true)!)!;

        // Protocol before ports: the API refuses ports on a rule whose
        // protocol is still "any".
        rule.Name = spec.Name;
        rule.Description = FirewallRules.DescriptionFor(spec);
        rule.Grouping = FirewallRules.Group;
        rule.Direction = (int)spec.Direction;
        rule.Action = (int)spec.Action;
        rule.Protocol = spec.Protocol;

        if (spec.Program is { Length: > 0 } program) rule.ApplicationName = program;
        if (spec.LocalPorts is { Length: > 0 } local) rule.LocalPorts = local;
        if (spec.RemotePorts is { Length: > 0 } remote) rule.RemotePorts = remote;
        if (spec.RemoteAddresses is { Length: > 0 } addresses) rule.RemoteAddresses = addresses;

        rule.Profiles = (int)spec.Profiles;
        rule.Enabled = true;

        return rule;
    }

    // Object, not dynamic, so that calls taking it bind statically and can
    // be used with LINQ.
    private static object Policy() =>
        Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;

    private static IEnumerable<dynamic> All(object policy)
    {
        foreach (var rule in (IEnumerable)((dynamic)policy).Rules)
        {
            yield return rule!;
        }
    }

    private static IEnumerable<dynamic> Matching(object policy, string key)
    {
        foreach (var rule in All(policy))
        {
            if (KeyOf(rule) == key)
            {
                yield return rule;
            }
        }
    }

    private static dynamic? Named(object policy, string name)
    {
        try
        {
            return ((dynamic)policy).Rules.Item(name);
        }
        // Surfaces as FileNotFoundException through the binder, as COMException otherwise.
        catch (Exception exception) when (exception.HResult == NotFound)
        {
            return null;
        }
    }

    // Raw fields, before any resource string is resolved, so the key does not
    // change with the display language.
    private static string KeyOf(dynamic rule) => FirewallRules.Key(
        (string?)rule.Name, (int)rule.Direction, (int)rule.Action, (string?)rule.ApplicationName, (string?)rule.serviceName,
        (int)rule.Protocol, (string?)rule.LocalPorts, (string?)rule.RemotePorts, (string?)rule.LocalAddresses,
        (string?)rule.RemoteAddresses, (int)rule.Profiles, (string?)rule.Grouping, PackageOf(rule), (string?)rule.InterfaceTypes);

    private static FirewallRule ToRule(dynamic rule)
    {
        var name = (string?)rule.Name ?? string.Empty;
        var group = (string?)rule.Grouping ?? string.Empty;

        return new FirewallRule(
            KeyOf(rule),
            Readable(name),
            Readable(group),
            (FirewallDirection)(int)rule.Direction,
            (FirewallAction)(int)rule.Action,
            (bool)rule.Enabled,
            (FirewallProfiles)(int)rule.Profiles,
            (string?)rule.ApplicationName ?? string.Empty,
            (string?)rule.serviceName ?? string.Empty,
            (int)rule.Protocol,
            (string?)rule.LocalPorts ?? string.Empty,
            (string?)rule.RemotePorts ?? string.Empty,
            (string?)rule.RemoteAddresses ?? "*")
        {
            Description = Readable((string?)rule.Description ?? string.Empty),
            HiddenLimit = group.StartsWith("@wlansvc.dll", StringComparison.OrdinalIgnoreCase) ? "Wi-Fi Direct connections only" : string.Empty,
            IsForAppPackage = !string.IsNullOrEmpty(PackageOf(rule)) || !string.IsNullOrEmpty(OwnerOf(rule))
                              || name.StartsWith("@{", StringComparison.Ordinal) || group.StartsWith("@{", StringComparison.Ordinal),
            IsBuiltIn = name.StartsWith('@') || group.StartsWith('@'),
        };
    }

    // A resource string resolved; a Store app's that will not resolve, such as
    // @{Microsoft.SecHealthUI_1000.0_arm64__8wekyb3d8bbwe?ms-resource://...},
    // becomes the package's name, which is still better than the raw text.
    private static string Readable(string text)
    {
        var resolved = IndirectStrings.Resolve(text);

        if (!resolved.StartsWith("@{", StringComparison.Ordinal))
        {
            return resolved;
        }

        var end = resolved.IndexOfAny(['_', '?', '}'], 2);
        return end > 2 ? resolved[2..end] : resolved;
    }

    // INetFwRule3's owning user: set on the rules Store apps' sandboxes get,
    // such as "Microsoft Store", which have no package id of their own.
    private static string? OwnerOf(dynamic rule)
    {
        try
        {
            return (string?)rule.LocalUserOwner;
        }
        catch (Exception exception) when (exception is RuntimeBinderException or COMException)
        {
            return null;
        }
    }

    // INetFwRule3's package id; rules from older interfaces do not have it.
    private static string? PackageOf(dynamic rule)
    {
        try
        {
            return (string?)rule.LocalAppPackageId;
        }
        catch (Exception exception) when (exception is RuntimeBinderException or COMException)
        {
            return null;
        }
    }

    private static string Reason(Exception exception) => exception.HResult == unchecked((int)0x80070005)
        ? "it needs administrator rights."
        : exception.Message.Trim();

    private static bool IsAccessFailure(Exception exception) =>
        exception is COMException or UnauthorizedAccessException or InvalidCastException or RuntimeBinderException or ArgumentException;
}
