using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using Xunit;

namespace WinLevers.Core.Tests.Tweaks;

/// <summary>Tweaks' state and plans, and reading .reg files.</summary>
public class TweakTests
{
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    private readonly InMemoryRegistry _registry = new();

    private ISettingStore Store => new MachineSettings(_registry);

    private static Tweak Find(string id) => TweakCatalog.All.Single(t => t.Id == id);

    [Fact]
    public void TheCatalogueIsWellFormedAndEveryTweakTurnsOffAgain()
    {
        var ids = TweakCatalog.All.Select(t => t.Id).ToList();

        Assert.True(ids.Count >= 60);
        Assert.Equal(ids.Distinct(), ids);
        Assert.All(TweakCatalog.Packages.SelectMany(p => p.TweakIds), id => Assert.Contains(id, ids));

        foreach (var tweak in TweakCatalog.All)
        {
            Assert.NotEmpty(tweak.Values);
            Assert.EndsWith(".", tweak.Description);

            // No two tweaks fight over one value, and off is never the same
            // as on, so a tweak can always be told apart from its undo.
            foreach (var value in tweak.Values)
            {
                Assert.NotEqual(value.On, value.Off);
                Assert.False(value.Key.StartsWith('\\') || value.Key.EndsWith('\\'), tweak.Id);
            }
        }

        var addresses = TweakCatalog.All.SelectMany(t => t.Values.Select(v => (v.Hive, Key: v.Key.ToUpperInvariant(), Name: v.Name.ToUpperInvariant()))).ToList();
        Assert.Equal(addresses.Distinct(), addresses);
    }

    [Fact]
    public void APolicyInTheUsersOwnHiveGoesThroughTheAdministratorHelper()
    {
        var autorun = Find("security.autorun");
        var plan = TweakPlanner.Plan([autorun], on: true, Store);

        var op = Assert.Single(plan.Ops);
        Assert.Equal(LeverScope.Machine, op.Scope);
        Assert.True(op.Address.IsUserPolicy);
        Assert.True(plan.MachineFirst);
        Assert.Equal(LeverScope.User, autorun.Scope);
        Assert.True(autorun.NeedsAdmin);

        // An ordinary HKCU tweak stays in this process.
        var extensions = TweakPlanner.Plan([Find("explorer.extensions")], on: true, Store);
        Assert.Equal(LeverScope.User, Assert.Single(extensions.Ops).Scope);
        Assert.False(Find("explorer.extensions").NeedsAdmin);
    }

    [Fact]
    public void EveryTweakPlansOnThenOffBackToWhereItStarted()
    {
        var registry = new InMemoryRegistry();
        var services = new InMemoryServices();

        // Every service a tweak names, installed at Windows' own start type.
        foreach (var value in TweakCatalog.All.SelectMany(t => t.Values).Where(v => v.ServiceName is not null))
        {
            services.Add(value.ServiceName!, value.Off!.AsString()!);
        }

        var store = new MachineSettings(registry, services: services);

        foreach (var tweak in TweakCatalog.All)
        {
            var on = TweakPlanner.Plan([tweak], on: true, store);
            Assert.Equal(tweak.Values.Count, on.Ops.Count);

            foreach (var op in on.Ops)
            {
                store.Write(op.Address, op.NewValue);
            }

            Assert.Equal(TweakState.On, TweakPlanner.StateOf(tweak, store));

            var off = TweakPlanner.Plan([tweak], on: false, store);

            foreach (var op in off.Ops)
            {
                store.Write(op.Address, op.NewValue);
            }

            Assert.Equal(TweakState.Off, TweakPlanner.StateOf(tweak, store));
        }
    }

    [Fact]
    public void AServiceTweakGoesThroughTheServiceManagerAndIsLeftWhenTheServiceIsMissing()
    {
        var services = new InMemoryServices();
        services.Add("DiagTrack", ServiceStartTypes.Automatic);
        var store = new MachineSettings(new InMemoryRegistry(), services: services);

        var plan = TweakPlanner.Plan([Find("services.telemetry")], on: true, store);
        var op = Assert.Single(plan.Ops);

        Assert.Equal(SettingAddress.Service("DiagTrack"), op.Address);
        Assert.Equal((LeverScope.Machine, "Service DiagTrack"), (op.Scope, op.Target));
        Assert.Equal(RegistryValue.String(ServiceStartTypes.Disabled), op.NewValue);

        // Media sharing is not installed here: nothing to do, and it says so.
        var missing = TweakPlanner.Plan([Find("services.mediasharing")], on: true, store);
        Assert.Empty(missing.Ops);
        Assert.Equal(RejectionReason.NotApplicable, Assert.Single(missing.Rejections).Reason);
        Assert.False(TweakPlanner.IsAvailable(Find("services.mediasharing"), store));
        Assert.True(TweakPlanner.IsAvailable(Find("services.telemetry"), store));
    }

    [Fact]
    public void ATweakIsOnOnlyWhenEveryValueIsSet()
    {
        var tweak = Find("start.suggestions");
        Assert.Equal(TweakState.Off, TweakPlanner.StateOf(tweak, Store));

        _registry.SetValue(RegistryHive.CurrentUser, tweak.Values[0].Key, tweak.Values[0].Name, RegistryValue.DWord(0));
        Assert.Equal(TweakState.Partly, TweakPlanner.StateOf(tweak, Store));

        _registry.SetValue(RegistryHive.CurrentUser, tweak.Values[1].Key, tweak.Values[1].Name, RegistryValue.DWord(0));
        Assert.Equal(TweakState.On, TweakPlanner.StateOf(tweak, Store));
    }

    [Fact]
    public void TurningOnWritesOnlyWhatDiffersAndOffPutsWindowsDefaultsBack()
    {
        _registry.SetValue(RegistryHive.CurrentUser, Advanced, "HideFileExt", RegistryValue.DWord(1));

        var on = TweakPlanner.Plan([Find("explorer.extensions"), Find("explorer.thispc")], on: true, Store);
        Assert.Equal(2, on.Ops.Count);
        Assert.All(on.Ops, o => Assert.Equal(LeverScope.User, o.Scope));

        _registry.SetValue(RegistryHive.CurrentUser, Advanced, "HideFileExt", RegistryValue.DWord(0));
        _registry.SetValue(RegistryHive.CurrentUser, Advanced, "LaunchTo", RegistryValue.DWord(1));

        var off = TweakPlanner.Plan([Find("explorer.extensions"), Find("explorer.thispc")], on: false, Store);
        Assert.Equal(RegistryValue.DWord(1), off.Ops.Single(o => o.Address.Name == "HideFileExt").NewValue);
        Assert.Null(off.Ops.Single(o => o.Address.Name == "LaunchTo").NewValue);
    }

    [Fact]
    public void MachineTweaksAskForAdministratorRights()
    {
        var plan = TweakPlanner.Plan([Find("system.longpaths")], on: true, Store);
        Assert.Equal(LeverScope.Machine, Assert.Single(plan.Ops).Scope);
        Assert.True(plan.MachineFirst);
    }

    [Fact]
    public void ARegFileIsReadWithEveryKindItCanApplyAndSaysWhatItSkips()
    {
        const string reg = """
            Windows Registry Editor Version 5.00

            ; a comment
            [HKEY_CURRENT_USER\Software\Test]
            "Text"="C:\\Tools \"quoted\""
            "Number"=dword:0000002a
            @="default"
            "Gone"=-
            "Path"=hex(2):25,00,54,00,45,00,4d,00,50,00,25,00,00,00
            "Big"=hex(b):01,00,00,00,00,00,00,00
            "Blob"=hex:01,02,\
              03,04
            "Many"=hex(7):41,00,00,00,00,00

            [-HKEY_CURRENT_USER\Software\Old]
            "Ignored"="x"

            [HKEY_CLASSES_ROOT\.foo]
            @="bar"

            [HKEY_LOCAL_MACHINE\SOFTWARE\Test]
            "Machine"=dword:00000001
            """;

        var file = RegFile.Parse(reg);
        var byName = file.Entries.ToDictionary(e => e.Name);

        Assert.Equal(RegistryValue.String("C:\\Tools \"quoted\""), byName["Text"].Value);
        Assert.Equal(RegistryValue.DWord(42), byName["Number"].Value);
        Assert.Equal(RegistryValue.String("default"), byName[string.Empty].Value);
        Assert.Null(byName["Gone"].Value);
        Assert.Equal(RegistryValue.ExpandString("%TEMP%"), byName["Path"].Value);
        Assert.Equal(RegistryValue.QWord(1), byName["Big"].Value);
        Assert.Equal(RegistryValue.Binary([1, 2, 3, 4]), byName["Blob"].Value);
        Assert.Equal(RegistryHive.LocalMachine, byName["Machine"].Hive);
        Assert.False(byName.ContainsKey("Ignored"));

        Assert.Equal(3, file.Skipped.Count);
        Assert.Contains(file.Skipped, s => s.Contains("multi-string"));
        Assert.Contains(file.Skipped, s => s.Contains("deleting a whole key"));
        Assert.Contains(file.Skipped, s => s.Contains("HKEY_CLASSES_ROOT"));
    }

    [Fact]
    public void AHexValueWithNoDataIsSkippedNotACrash()
    {
        var file = RegFile.Parse("[HKEY_CURRENT_USER\\Software\\Test]\n\"Broken\"=hex\n\"Fine\"=dword:00000002\n");

        Assert.Equal("Fine", Assert.Single(file.Entries).Name);
        Assert.Contains(file.Skipped, s => s.Contains("no data", StringComparison.Ordinal));
    }

    [Fact]
    public void AnImportSkipsValuesAlreadySet()
    {
        _registry.SetValue(RegistryHive.CurrentUser, @"Software\Test", "Same", RegistryValue.DWord(1));
        var file = RegFile.Parse("[HKEY_CURRENT_USER\\Software\\Test]\n\"Same\"=dword:00000001\n\"New\"=dword:00000002\n");

        var plan = TweakPlanner.PlanImport("test.reg", file.Entries, Store);

        Assert.Equal("New", Assert.Single(plan.Ops).Address.Name);
        Assert.Equal(1, plan.Preview.AlreadyAtTargetCount);
    }
}
