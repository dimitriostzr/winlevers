using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Network;

/// <summary>A network's category, which decides how far Windows trusts it.</summary>
public enum NetworkCategory
{
    /// <summary>Public: other devices cannot find this PC, and the firewall's public rules apply.</summary>
    Public = 0,

    /// <summary>Private: a home or work network the PC can be found on.</summary>
    Private = 1,

    /// <summary>A work domain's network, set by the domain, not by the user.</summary>
    Domain = 2,
}

/// <summary>A network this PC has joined: Wi-Fi, a cable, a phone's hotspot.</summary>
/// <param name="Id">Windows' id for it.</param>
/// <param name="Name">"Home Wi-Fi", "Network 2".</param>
/// <param name="Description">Windows' description, often the same as the name.</param>
/// <param name="Category">How far it is trusted.</param>
/// <param name="IsConnected">Whether the PC is on it now.</param>
/// <param name="CreatedUtc">When the PC first joined it.</param>
/// <param name="LastConnectedUtc">When the PC was last on it.</param>
public sealed record KnownNetwork(Guid Id, string Name, string Description, NetworkCategory Category, bool IsConnected, DateTimeOffset? CreatedUtc, DateTimeOffset? LastConnectedUtc);

/// <summary>The networks this PC knows, and their categories, through Windows' Network List Manager.</summary>
/// <remarks>Listing needs no rights; changing a category needs an administrator. Failures surface as <see cref="SettingAccessException"/>.</remarks>
public interface INetworkCategories
{
    /// <summary>Every network this PC has joined, connected or not. Never throws.</summary>
    IReadOnlyList<KnownNetwork> List();

    /// <summary>A network's category, or null when this PC does not know it.</summary>
    NetworkCategory? GetCategory(Guid network);

    /// <summary>Makes a network public or private.</summary>
    void SetCategory(Guid network, NetworkCategory category);
}

/// <summary>An in-memory <see cref="INetworkCategories"/> for tests.</summary>
public sealed class InMemoryNetworks : INetworkCategories
{
    private readonly List<KnownNetwork> _networks = [];

    /// <summary>Adds a network.</summary>
    public void Add(KnownNetwork network) => _networks.Add(network);

    /// <inheritdoc/>
    public IReadOnlyList<KnownNetwork> List() => [.. _networks];

    /// <inheritdoc/>
    public NetworkCategory? GetCategory(Guid network) => _networks.FirstOrDefault(n => n.Id == network)?.Category;

    /// <inheritdoc/>
    public void SetCategory(Guid network, NetworkCategory category)
    {
        var index = _networks.FindIndex(n => n.Id == network);

        if (index < 0)
        {
            throw new SettingAccessException("This PC does not know that network.");
        }

        _networks[index] = _networks[index] with { Category = category };
    }
}

/// <summary>Planning a change of network category as one batch.</summary>
public static class NetworkCategories
{
    /// <summary>The lever id these writes are journaled under.</summary>
    public const string LeverId = "network.category";

    /// <summary>"Public", "Private", "Work domain".</summary>
    public static string Words(NetworkCategory category) => category switch
    {
        NetworkCategory.Private => "Private",
        NetworkCategory.Domain => "Work domain",
        _ => "Public",
    };

    /// <summary>One batch that gives networks their categories; a domain network, or a change to domain, is refused.</summary>
    /// <remarks>
    /// Machine scope: Windows lets only administrators change it, so it goes
    /// through the one-prompt helper, and History puts it back the same way.
    /// </remarks>
    public static BatchPlan Plan(IEnumerable<(KnownNetwork Network, NetworkCategory Category)> changes)
    {
        var ops = new List<WriteOp>();
        var rejections = new List<PlanRejection>();

        foreach (var (network, category) in changes.DistinctBy(c => c.Network.Id))
        {
            var key = new AppKey($"network:{network.Id:D}");

            if (network.Category == NetworkCategory.Domain || category == NetworkCategory.Domain)
            {
                rejections.Add(new PlanRejection(LeverId, key, network.Name, RejectionReason.NotApplicable, "A work domain decides that, not this PC."));
                continue;
            }

            if (network.Category == category)
            {
                rejections.Add(new PlanRejection(LeverId, key, network.Name, RejectionReason.AlreadyAtTarget, $"Already {Words(category).ToLowerInvariant()}."));
                continue;
            }

            ops.Add(new WriteOp(LeverId, key, network.Name, LeverScope.Machine, $"Network “{network.Name}”",
                SettingAddress.NetworkCategory(network.Id), RegistryValue.DWord((int)network.Category), RegistryValue.DWord((int)category)));
        }

        return new BatchPlan(ops, rejections, new BatchPreview(ops.Count, ops.Count,
            rejections.Count(r => r.Reason == RejectionReason.NotApplicable), rejections.Count(r => r.Reason == RejectionReason.AlreadyAtTarget), 0, 0));
    }
}
