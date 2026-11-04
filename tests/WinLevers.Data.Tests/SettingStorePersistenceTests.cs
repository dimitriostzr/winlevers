using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Journal;
using WinLevers.Data.Snapshots;
using Xunit;

namespace WinLevers.Data.Tests;

public sealed class SettingStorePersistenceTests : IDisposable
{
    private static readonly DateTimeOffset When = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"winlevers-stores-{Guid.NewGuid():n}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void AJournaledServiceChangeReadsBackAsAServiceChange()
    {
        var batchId = Guid.NewGuid();
        var op = new WriteOp("startup.service", new AppKey("service:Svc"), "Svc", LeverScope.Machine, "Svc",
            SettingAddress.Service("Svc"), null, RegistryValue.String(ServiceStartTypes.Disabled));

        using var journal = SqliteApplyJournal.InMemory();
        journal.BeginBatch(batchId, BatchKind.Apply, When, null);
        journal.RecordChange(batchId, new ChangeResult(op, ChangeStatus.Applied,
            RegistryValue.String(ServiceStartTypes.AutomaticDelayed), null));

        var change = Assert.Single(journal.ChangesOf(batchId));

        Assert.Equal(SettingAddress.Service("Svc"), change.Op.Address);
        Assert.Equal(LeverScope.Machine, change.Op.Scope);
        Assert.Equal(RegistryValue.String(ServiceStartTypes.AutomaticDelayed), change.ReplacedValue);
    }

    [Fact]
    public void ASnapshotOfATaskReadsBackAsATask()
    {
        var store = new JsonSnapshotStore(_root);
        var saved = new Snapshot(Guid.NewGuid(), When,
            [new SnapshotEntry(SettingAddress.ScheduledTask(@"\Vendor\Updater"), RegistryValue.DWord(1))]);

        var entry = Assert.Single(store.Load(store.Save(saved)).Entries);

        Assert.Equal(SettingAddress.ScheduledTask(@"\Vendor\Updater"), entry.Address);
        Assert.Equal(RegistryValue.DWord(1), entry.Value);
    }

    [Fact]
    public void ASnapshotWrittenBy010StillReads()
    {
        // The shape 0.1.0 wrote, hive as a number, before addresses existed.
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "old.json");
        File.WriteAllText(path, """
            {
              "BatchId": "5d3c8a0e-6f0b-4a39-9c51-0d6c4f3a7e21",
              "TakenUtc": "2026-09-07T12:00:00+00:00",
              "Entries": [
                { "Hive": 0, "KeyPath": "Software\\Test", "ValueName": "a", "Value": { "Kind": 0, "Text": "Allow" } }
              ]
            }
            """);

        var entry = Assert.Single(new JsonSnapshotStore(_root).Load(path).Entries);

        Assert.Equal(SettingAddress.Registry(RegistryHive.CurrentUser, @"Software\Test", "a"), entry.Address);
        Assert.Equal(RegistryValue.String("Allow"), entry.Value);
    }
}
