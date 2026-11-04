using WinLevers.Core.Startup;
using WinLevers.Data.Startup;
using Xunit;

namespace WinLevers.Data.Tests;

public sealed class StartupHistoryStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"winlevers-startup-{Guid.NewGuid():n}.json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void AHistorySurvivesTheRoundTrip()
    {
        var at = new DateTimeOffset(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);
        var item = new StartupItem("run:x", StartupKind.RunKey, "X", "Run key", @"C:\x.exe", null, StartupState.Enabled, null);
        var history = StartupHistory.Empty.Check([item], at).History;

        new JsonStartupHistoryStore(_path).Save(history);
        var loaded = new JsonStartupHistoryStore(_path).Load();

        Assert.Equal(at, loaded.LastCheckUtc);
        Assert.Equal(new SeenItem("X", StartupKind.RunKey, at), loaded.Items["run:x"]);
    }

    [Fact]
    public void AMissingOrDamagedFileReadsAsNoHistory()
    {
        Assert.Null(new JsonStartupHistoryStore(_path).Load().LastCheckUtc);

        File.WriteAllText(_path, "{ not json");

        Assert.Empty(new JsonStartupHistoryStore(_path).Load().Items);
    }
}
