using WinLevers.Core.Levers;
using WinLevers.Core.Power;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using Xunit;

namespace WinLevers.Core.Tests.Power;

/// <summary>Power settings: where they live, what they take, and planning a change.</summary>
public class PowerTests
{
    private readonly InMemoryPower _power = new();

    private ISettingStore Store => new MachineSettings(new InMemoryRegistry(), power: _power);

    private static PowerSetting Find(string id) => PowerCatalog.Find(id)!;

    [Fact]
    public void AnAddressNamesTheSettingAndTheSideAndReadsBack()
    {
        var screen = Find("screen.off");
        var address = PowerPlanner.AddressOf(screen, pluggedIn: false);

        Assert.Equal(SettingStore.PowerSetting, address.Store);
        Assert.Equal((screen.Subgroup, screen.Setting, false), address.AsPower());
        Assert.Null(SettingAddress.Registry(RegistryHive.CurrentUser, "x", "y").AsPower());
        Assert.Equal($"Power setting {screen.Subgroup:D}/{screen.Setting:D} (on battery)", address.ToString());
    }

    [Fact]
    public void TheCatalogueIsWellFormed()
    {
        Assert.Equal(PowerCatalog.All.Count, PowerCatalog.All.Select(s => s.Id).Distinct().Count());
        Assert.Equal(PowerCatalog.All.Count, PowerCatalog.All.Select(s => (s.Subgroup, s.Setting)).Distinct().Count());
        Assert.All(PowerCatalog.All, s => Assert.NotEmpty(s.Options));
    }

    [Fact]
    public void TimesTakeAnyValueUpToADayAndChoicesOnlyTheirOwn()
    {
        var sleep = Find("sleep.after");
        var lid = Find("lid.action");

        Assert.True(sleep.Accepts(420));
        Assert.False(sleep.Accepts(PowerSetting.MaxSeconds + 1));
        Assert.Equal("7 minutes", sleep.LabelFor(420));
        Assert.Equal("1 hour 30 minutes", sleep.LabelFor(5400));
        Assert.Equal("Never", sleep.LabelFor(0x7fffffff));
        Assert.Equal("Not on this PC", sleep.LabelFor(null));

        Assert.True(lid.Accepts(1));
        Assert.False(lid.Accepts(9));
        Assert.Equal("Sleep", lid.LabelFor(1));
    }

    [Fact]
    public void APlanChangesOnlyWhatDiffersAndSaysWhyTheRestIsLeft()
    {
        var screen = Find("screen.off");
        var sleep = Find("sleep.after");
        _power.Set(screen.Subgroup, screen.Setting, true, 600);
        _power.Set(sleep.Subgroup, sleep.Setting, true, 1800);

        var plan = PowerPlanner.Plan(
        [
            new PowerChange(screen, true, 300),
            new PowerChange(sleep, true, 1800),
            new PowerChange(screen, false, 120),
            new PowerChange(Find("lid.action"), true, 9),
        ], Store);

        var op = Assert.Single(plan.Ops);
        Assert.Equal(("power.screen.off", LeverScope.User), (op.LeverId, op.Scope));
        Assert.Equal(RegistryValue.DWord(600), op.OldValue);
        Assert.Equal(RegistryValue.DWord(300), op.NewValue);
        Assert.Equal(3, plan.Rejections.Count);
        Assert.Equal(1, plan.Preview.AlreadyAtTargetCount);
    }

    [Fact]
    public void TheStoreWritesThePlanAndRefusesNoValue()
    {
        var screen = Find("screen.off");
        _power.Set(screen.Subgroup, screen.Setting, true, 600);
        var store = Store;
        var address = PowerPlanner.AddressOf(screen, true);

        store.Write(address, RegistryValue.DWord(900));

        Assert.Equal(900u, _power.Read(screen.Subgroup, screen.Setting, true));
        Assert.Throws<SettingAccessException>(() => store.Write(address, null));
        Assert.Equal(RegistryValue.DWord(900), store.Read(address));
    }

    [Fact]
    public void AValuePastTwoBillionReadsBackAndIsPutBack()
    {
        // Windows keeps some "never" times as 0xFFFFFFFF; journaled as a
        // DWORD it reads back negative, and undoing must still write it.
        var hibernate = Find("hibernate.after");
        _power.Set(hibernate.Subgroup, hibernate.Setting, false, uint.MaxValue);
        var store = Store;
        var address = PowerPlanner.AddressOf(hibernate, false);

        var old = store.Read(address);
        store.Write(address, RegistryValue.DWord(600));
        store.Write(address, old);

        Assert.Equal(uint.MaxValue, _power.Read(hibernate.Subgroup, hibernate.Setting, false));
    }
}
