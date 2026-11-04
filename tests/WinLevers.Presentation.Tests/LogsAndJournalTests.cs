using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Logs;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Data.Journal;
using WinLevers.Presentation.Apply;
using WinLevers.Presentation.History;
using WinLevers.Presentation.Logs;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Logs page over a fake reader, the Journal over a real in-memory journal, and the app log's parser.</summary>
public sealed class LogsAndJournalTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteApplyJournal _journal = SqliteApplyJournal.InMemory();
    private readonly Reader _reader = new();

    public void Dispose() => _journal.Dispose();

    [Fact]
    public void TheDefaultQueryIsProblemsInSystemAndApplicationForADay()
    {
        var page = new LogsViewModel(_reader, new Clock(Noon));

        var query = page.BuildQuery();

        Assert.Equal(["System", "Application"], query.Logs);
        Assert.Equal([LogLevel.Critical, LogLevel.Error, LogLevel.Warning], query.Levels);
        Assert.Equal(Noon.AddDays(-1), query.FromUtc);
        Assert.Equal(5000, query.Max);
    }

    [Fact]
    public async Task ReadingFillsTheListTheCountsTheChartAndTheTops()
    {
        _reader.Result = new LogReadResult(
        [
            new("System", "Microsoft-Windows-HAL", 20, LogLevel.Error, Noon.AddMinutes(-5), "The hardware real-time clock was not queried."),
            new("System", "Microsoft-Windows-DistributedCOM", 10016, LogLevel.Warning, Noon.AddHours(-3), "Local Activation permission."),
            new("System", "Microsoft-Windows-DistributedCOM", 10016, LogLevel.Warning, Noon.AddHours(-4), "Local Activation permission."),
        ], ["Security needs administrator rights to read."], Truncated: false);
        var page = new LogsViewModel(_reader, new Clock(Noon));

        await page.ReadAsync();

        Assert.Equal(3, page.Rows.Count);
        Assert.Equal(("3", "1", "2"), (page.TotalText, page.ErrorText, page.WarningText));
        Assert.Equal(LogsViewModel.Buckets, page.Bars.Count);
        Assert.Equal(1.0, page.Bars.Max(b => b.Fraction));
        Assert.Equal("Microsoft-Windows-DistributedCOM", page.TopSources[0].Name);
        Assert.True(page.HasProblems);
        Assert.Equal("HAL", page.Rows[0].SourceText);
        Assert.Equal("Event ID 20 Microsoft-Windows-HAL", page.Rows[0].SearchQuery);
    }

    [Fact]
    public async Task SearchNarrowsWithoutReadingAgainAndTheStatsFollow()
    {
        _reader.Result = new LogReadResult(
        [
            new("System", "HAL", 20, LogLevel.Error, Noon, "clock"),
            new("System", "DCOM", 10016, LogLevel.Warning, Noon, "permission"),
        ], [], false);
        var page = new LogsViewModel(_reader, new Clock(Noon));
        await page.ReadAsync();

        page.Search = "permission";

        Assert.Equal("DCOM", Assert.Single(page.Rows).Entry.Source);
        Assert.Equal(("1", "0"), (page.TotalText, page.ErrorText));
        Assert.Equal(1, _reader.Reads);

        page.FilterTo("10016");
        Assert.Single(page.Rows);
    }

    [Fact]
    public async Task APresetSetsTheFiltersAndReads()
    {
        var page = new LogsViewModel(_reader, new Clock(Noon));
        var shutdowns = LogPreset.Highlights.Single(p => p.Name == "Unexpected shutdowns");

        await page.ApplyPresetAsync(shutdowns);

        var query = _reader.LastQuery!;
        Assert.Equal(["System"], query.Logs);
        Assert.Equal([41, 6008], query.EventIds);
        Assert.Equal(Noon.AddDays(-30), query.FromUtc);
        Assert.StartsWith("Unexpected shutdowns:", page.PresetNote);

        page.ResetFilters();
        Assert.Equal(string.Empty, page.EventIds);
        Assert.Equal(1, page.Period);
    }

    [Fact]
    public async Task NoLogOrNoLevelIsSaidNotRead()
    {
        var page = new LogsViewModel(_reader, new Clock(Noon)) { ReadSystem = false, ReadApplication = false };

        await page.ReadAsync();

        Assert.Equal("Choose at least one log.", page.Status);
        Assert.Equal(0, _reader.Reads);
    }

    [Fact]
    public async Task TheJournalListsEveryWriteAcrossBatchesNewestFirst()
    {
        var apply = new ApplyService(new InMemoryRegistry(), _journal, new NoSnapshots());
        var first = apply.Apply(Plan("Camera app", "permission.camera", "Deny"));
        apply.Apply(Plan("Mic app", "permission.microphone", "Deny"));
        apply.Revert(first.BatchId, apply.PlanRevert(first.BatchId));
        var page = new JournalViewModel(apply);

        await page.RefreshAsync();

        Assert.Equal(3, page.Rows.Count);
        Assert.Equal("Revert", page.Rows[0].Entry.BatchKind.ToString());
        Assert.Equal("Mic app", page.Rows[1].AppText);
        Assert.Contains("undone since", page.Rows[2].BatchText);
        Assert.StartsWith("3 writes in 3 batches", page.Status);

        page.Search = "microphone";
        Assert.Equal("Mic app", Assert.Single(page.Rows).AppText);

        page.Search = string.Empty;
        page.OnlyFailed = true;
        Assert.Empty(page.Rows);
    }

    [Fact]
    public void TheAppLogIsSplitIntoEntriesWithTheirStacks()
    {
        string[] lines =
        [
            "2026-09-08T13:06:23.3447949Z  UnhandledException  Microsoft.UI.Xaml.Markup.XamlParseException: XAML parsing failed.",
            "   at WinRT.ExceptionHelpers.ThrowExceptionForHR(Int32 hr)",
            "   at WinLevers.App.MainWindow..ctor()",
            "2026-11-03T12:00:00.0000000Z  Notifications  ",
            "not a line of its own",
        ];

        var entries = AppLog.Parse(lines, "winlevers-2026-11-03.log");

        Assert.Equal(2, entries.Count);
        Assert.Equal("UnhandledException", entries[0].Context);
        Assert.Equal("Microsoft.UI.Xaml.Markup.XamlParseException: XAML parsing failed.", entries[0].Headline);
        Assert.Contains("MainWindow..ctor", entries[0].Text);
        Assert.Equal(new DateTimeOffset(2026, 9, 8, 13, 6, 23, 344, TimeSpan.Zero).Date, entries[0].AtUtc.UtcDateTime.Date);
        Assert.Equal("Notifications", entries[1].Context);
        Assert.Contains("not a line of its own", entries[1].Text);
    }

    private static BatchPlan Plan(string app, string lever, string value)
    {
        var op = new WriteOp(lever, new AppKey($"app:{app}"), app, LeverScope.User, app,
            SettingAddress.Registry(RegistryHive.CurrentUser, $@"Software\Test\{app}", "Value"), null, RegistryValue.String(value));

        return new BatchPlan([op], [], new BatchPreview(1, 1, 0, 0, 0, 0));
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class NoSnapshots : ISnapshotStore
    {
        public string Save(Snapshot snapshot) => "memory://snapshot";
    }

    private sealed class Reader : ILogReader
    {
        public LogReadResult Result { get; set; } = new([], [], false);

        public LogQuery? LastQuery { get; private set; }

        public int Reads { get; private set; }

        public IReadOnlyList<LogInfo> Logs() => [new("System", true), new("Application", true)];

        public Task<LogReadResult> ReadAsync(LogQuery query, IProgress<int>? progress, CancellationToken cancel)
        {
            Reads++;
            LastQuery = query;
            return Task.FromResult(Result);
        }
    }
}
