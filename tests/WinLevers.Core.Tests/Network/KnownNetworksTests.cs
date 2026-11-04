using WinLevers.Core.Apply;
using WinLevers.Core.Levers;
using WinLevers.Core.Network;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using Xunit;

namespace WinLevers.Core.Tests.Network;

/// <summary>Known networks' categories: planning a change and the store that makes it.</summary>
public class KnownNetworksTests
{
    private static readonly KnownNetwork Home = new(Guid.Parse("1ff44a0a-9c97-4da8-9aa1-4347cd0bca10"), "Home", "Home", NetworkCategory.Public, true, null, null);
    private static readonly KnownNetwork Office = new(Guid.Parse("0922b3e1-5352-4f8a-8ccf-0d23134c3e56"), "Office", "Office", NetworkCategory.Domain, false, null, null);

    [Fact]
    public void AChangeIsAMachineWideOpAndADomainNetworkIsLeftToTheDomain()
    {
        var plan = NetworkCategories.Plan([(Home, NetworkCategory.Private), (Office, NetworkCategory.Public)]);

        var op = Assert.Single(plan.Ops);
        Assert.Equal((LeverScope.Machine, SettingAddress.NetworkCategory(Home.Id)), (op.Scope, op.Address));
        Assert.Equal((RegistryValue.DWord(0), RegistryValue.DWord(1)), (op.OldValue, op.NewValue));
        Assert.Equal(RejectionReason.NotApplicable, Assert.Single(plan.Rejections).Reason);
    }

    [Fact]
    public void TheStoreChangesPublicAndPrivateOnly()
    {
        var networks = new InMemoryNetworks();
        networks.Add(Home);
        var store = new MachineSettings(new InMemoryRegistry(), networks: networks);
        var address = SettingAddress.NetworkCategory(Home.Id);

        store.Write(address, RegistryValue.DWord(1));

        Assert.Equal(RegistryValue.DWord(1), store.Read(address));
        Assert.Throws<SettingAccessException>(() => store.Write(address, RegistryValue.DWord(2)));
        Assert.Throws<SettingAccessException>(() => store.Write(address, null));
        Assert.Null(store.Read(SettingAddress.NetworkCategory(Guid.NewGuid())));
    }
}
