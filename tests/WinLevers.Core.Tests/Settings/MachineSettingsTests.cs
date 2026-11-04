using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using Xunit;

namespace WinLevers.Core.Tests.Settings;

public class MachineSettingsTests
{
    private const string Key = @"Software\Test";
    private const string Task = @"\Vendor\Updater";

    private readonly InMemoryRegistry _registry = new();
    private readonly InMemoryScheduledTasks _tasks = new();
    private readonly InMemoryServices _services = new();

    private MachineSettings Store => new(_registry, _tasks, _services);

    [Fact]
    public void ARegistryAddressReadsAndWritesTheRegistry()
    {
        var address = SettingAddress.Registry(RegistryHive.LocalMachine, Key, "a");

        Store.Write(address, RegistryValue.DWord(1));

        Assert.Equal(RegistryValue.DWord(1), _registry.GetValue(RegistryHive.LocalMachine, Key, "a"));
        Assert.Equal(RegistryValue.DWord(1), Store.Read(address));
    }

    [Fact]
    public void WritingNullToARegistryAddressDeletesTheValue()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Key, "a", RegistryValue.String("x"));

        Store.Write(SettingAddress.Registry(RegistryHive.CurrentUser, Key, "a"), null);

        Assert.Null(_registry.GetValue(RegistryHive.CurrentUser, Key, "a"));
    }

    [Fact]
    public void ATaskReadsAsOneWhenEnabledAndZeroWhenDisabled()
    {
        _tasks.Add(Task, enabled: true);
        _tasks.Add(@"\Vendor\Other", enabled: false);

        Assert.Equal(RegistryValue.DWord(1), Store.Read(SettingAddress.ScheduledTask(Task)));
        Assert.Equal(RegistryValue.DWord(0), Store.Read(SettingAddress.ScheduledTask(@"\Vendor\Other")));
    }

    [Fact]
    public void AMissingTaskReadsAsAbsent()
    {
        // Like a deleted registry value: an uninstaller removed it since the scan.
        Assert.Null(Store.Read(SettingAddress.ScheduledTask(@"\Gone")));
    }

    [Fact]
    public void WritingZeroDisablesATask()
    {
        _tasks.Add(Task, enabled: true);

        Store.Write(SettingAddress.ScheduledTask(Task), RegistryValue.DWord(0));

        Assert.False(_tasks.IsEnabled(Task));
    }

    [Fact]
    public void ATaskIsNeverDeleted()
    {
        // Null would mean "make it not exist". Nothing WinLevers does is undone
        // by deleting a task, and a deleted task cannot be put back.
        _tasks.Add(Task, enabled: true);

        Assert.Throws<SettingAccessException>(() => Store.Write(SettingAddress.ScheduledTask(Task), null));
        Assert.True(_tasks.IsEnabled(Task));
    }

    [Fact]
    public void ATaskOnlyTakesZeroOrOne()
    {
        _tasks.Add(Task, enabled: true);

        Assert.Throws<SettingAccessException>(() =>
            Store.Write(SettingAddress.ScheduledTask(Task), RegistryValue.DWord(2)));
        Assert.True(_tasks.IsEnabled(Task));
    }

    [Fact]
    public void AServiceReadsAndWritesItsStartType()
    {
        _services.Add("Spooler", ServiceStartTypes.Automatic);
        var address = SettingAddress.Service("Spooler");

        Store.Write(address, RegistryValue.String(ServiceStartTypes.Disabled));

        Assert.Equal(RegistryValue.String(ServiceStartTypes.Disabled), Store.Read(address));
    }

    [Fact]
    public void AnUnknownStartTypeIsRefusedAndTheServiceLeftAlone()
    {
        _services.Add("Spooler", ServiceStartTypes.Manual);

        Assert.Throws<SettingAccessException>(() =>
            Store.Write(SettingAddress.Service("Spooler"), RegistryValue.String("Sometimes")));
        Assert.Equal(ServiceStartTypes.Manual, _services.GetStartType("Spooler"));
    }

    [Fact]
    public void AStoreThatWasNotSuppliedFailsLikeARefusedSetting()
    {
        // A registry-only store, as the levers' tests build it, must not crash
        // a batch that happens to hold a task: the task fails, the rest runs.
        var registryOnly = new MachineSettings(_registry);

        Assert.Throws<SettingAccessException>(() => registryOnly.Read(SettingAddress.ScheduledTask(Task)));
        Assert.Throws<SettingAccessException>(() => registryOnly.Read(SettingAddress.Service("Spooler")));
    }

    [Fact]
    public void ARefusedRegistryKeyIsASettingAccessFailure()
    {
        // The pipeline catches only SettingAccessException; a registry denial
        // that escaped it would end the batch instead of failing one change.
        _registry.DenyAccessTo(RegistryHive.LocalMachine, Key);

        Assert.ThrowsAny<SettingAccessException>(() =>
            Store.Read(SettingAddress.Registry(RegistryHive.LocalMachine, Key, "a")));
    }

    [Fact]
    public void TheFirstTwoStoresKeepTheNumbersTheHivesHad()
    {
        // 0.1.0 snapshots stored the hive as its number. They must still read
        // back as the same hive.
        Assert.Equal((int)RegistryHive.CurrentUser, (int)SettingStore.CurrentUser);
        Assert.Equal((int)RegistryHive.LocalMachine, (int)SettingStore.LocalMachine);
        Assert.Equal(nameof(RegistryHive.CurrentUser), nameof(SettingStore.CurrentUser));
        Assert.Equal(nameof(RegistryHive.LocalMachine), nameof(SettingStore.LocalMachine));
    }
}
