using System.Text.RegularExpressions;
using WinLevers.Core.Apply;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Levers;
using WinLevers.Core.Programs;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Startup;

namespace WinLevers.Core.Updates;

/// <summary>What an installed update was.</summary>
public enum InstalledUpdateKind
{
    /// <summary>Windows itself: cumulative, feature and servicing stack updates, .NET and the like.</summary>
    Windows,

    /// <summary>A driver.</summary>
    Driver,

    /// <summary>Microsoft Defender's security intelligence or platform.</summary>
    Defender,

    /// <summary>Anything else: Office, the removal tool, Store apps.</summary>
    Other,
}

/// <summary>One update from Windows Update's own history.</summary>
/// <param name="When">When it was installed or attempted.</param>
/// <param name="Title">Its title.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Succeeded">Whether it installed.</param>
/// <param name="Uninstall">Whether this was an update being removed rather than installed.</param>
public sealed record InstalledUpdate(DateTimeOffset When, string Title, InstalledUpdateKind Kind, bool Succeeded, bool Uninstall = false)
{
    /// <summary>"KB5044284", or empty when the title has none.</summary>
    public string Kb => UpdateClassifier.KbOf(Title);
}

/// <summary>Reads what Windows Update has installed.</summary>
public interface IUpdateHistory
{
    /// <summary>The newest entries first, at most <paramref name="limit"/>. Never throws: an unreadable history is empty.</summary>
    Task<IReadOnlyList<InstalledUpdate>> ReadAsync(int limit, CancellationToken cancellationToken = default);
}

/// <summary>Sorts updates by what they are, from their title and category.</summary>
public static partial class UpdateClassifier
{
    /// <summary>What an update is.</summary>
    /// <param name="title">Its title.</param>
    /// <param name="categories">Windows Update's category names for it, when known.</param>
    public static InstalledUpdateKind KindOf(string title, IReadOnlyCollection<string>? categories = null)
    {
        bool Category(string name) => categories?.Any(c => c.Contains(name, StringComparison.OrdinalIgnoreCase)) == true;

        if (title.Contains("Security Intelligence", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("Windows Security platform", StringComparison.OrdinalIgnoreCase) ||
            Category("Definition"))
        {
            return InstalledUpdateKind.Defender;
        }

        // Store apps updated through Windows Update: "9NRZT3Q9R3DL-Microsoft.WindowsAppRuntime.2".
        if (StoreTitle().IsMatch(title))
        {
            return InstalledUpdateKind.Other;
        }

        // Monthly updates no longer always say Windows: "2026-10 Security Update (KB5044284) (26100.6899)".
        if (MonthlyTitle().IsMatch(title))
        {
            return InstalledUpdateKind.Windows;
        }

        // Driver titles name no KB and read "Vendor - Class - Version".
        if (Category("Driver") || title.Contains("driver", StringComparison.OrdinalIgnoreCase) || DriverTitle().IsMatch(title))
        {
            return InstalledUpdateKind.Driver;
        }

        if (title.Contains("Windows", StringComparison.OrdinalIgnoreCase) ||
            title.Contains(".NET", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("Servicing Stack", StringComparison.OrdinalIgnoreCase))
        {
            return InstalledUpdateKind.Windows;
        }

        return InstalledUpdateKind.Other;
    }

    /// <summary>The KB number in a title, or empty.</summary>
    public static string KbOf(string title) => Kb().Match(title) is { Success: true } match ? match.Value.ToUpperInvariant() : string.Empty;

    [GeneratedRegex(@"\bKB\d{6,8}\b", RegexOptions.IgnoreCase)]
    private static partial Regex Kb();

    [GeneratedRegex(@"^[^-]+ - [^-]+ - [\w.]+$")]
    private static partial Regex DriverTitle();

    [GeneratedRegex(@"^9[A-Z0-9]{11}-")]
    private static partial Regex StoreTitle();

    [GeneratedRegex(@"^\d{4}-\d{2} .*\bKB\d{6,8}\b", RegexOptions.IgnoreCase)]
    private static partial Regex MonthlyTitle();
}

/// <summary>One write in the journal, with what became of its batch.</summary>
/// <param name="AppliedUtc">When it was written.</param>
/// <param name="Kind">The batch's kind.</param>
/// <param name="Reverted">Whether the batch has since been undone.</param>
/// <param name="Change">The write.</param>
public sealed record JournaledWrite(DateTimeOffset AppliedUtc, BatchKind Kind, bool Reverted, ChangeResult Change);

/// <summary>A setting WinLevers set that no longer holds what it wrote.</summary>
/// <param name="SetUtc">When WinLevers wrote it.</param>
/// <param name="Op">The write, whose new value is what the user asked for.</param>
/// <param name="Now">What it holds now; null when it is gone.</param>
public sealed record SettingDrift(DateTimeOffset SetUtc, WriteOp Op, RegistryValue? Now);

/// <summary>An app WinLevers uninstalled that is installed again.</summary>
/// <param name="RemovedUtc">When WinLevers removed it.</param>
/// <param name="Program">It, as installed now.</param>
public sealed record ReturnedApp(DateTimeOffset RemovedUtc, InstalledProgram Program);

/// <summary>What changed on the PC, read against what WinLevers knows, since a point in time such as the last update.</summary>
public static class UpdateDecoder
{
    /// <summary>Settings WinLevers set that hold something else now, oldest write first.</summary>
    /// <param name="writes">The journal.</param>
    /// <param name="store">Where the settings are read.</param>
    /// <remarks>
    /// Only a setting's last write counts, and only when it came from a batch
    /// the user applied and has not undone: a value put back by History is
    /// meant to be whatever it was. Environment variables are left to their
    /// own page, which tells an installer's PATH entry from a lost one.
    /// </remarks>
    public static IReadOnlyList<SettingDrift> Drift(IEnumerable<JournaledWrite> writes, ISettingStore store)
    {
        var drifts = new List<SettingDrift>();

        var latest = writes
            .Where(w => w.Change.Status == ChangeStatus.Applied)
            .GroupBy(w => w.Change.Op.Address)
            .Select(g => g.MaxBy(w => w.AppliedUtc)!)
            .Where(w => w.Kind == BatchKind.Apply && !w.Reverted && w.Change.Op.LeverId != EnvironmentPlanner.LeverId)
            .OrderBy(w => w.AppliedUtc);

        foreach (var write in latest)
        {
            RegistryValue? now;

            try
            {
                now = store.Read(write.Change.Op.Address);
            }
            catch (Exception exception) when (exception is RegistryAccessDeniedException or SettingAccessException or InvalidOperationException)
            {
                // A setting that cannot be read cannot be said to have moved.
                continue;
            }

            if (!Equals(now, write.Change.Op.NewValue))
            {
                drifts.Add(new SettingDrift(write.AppliedUtc, write.Change.Op, now));
            }
        }

        return drifts;
    }

    /// <summary>The batch that writes each drifted setting back to what WinLevers set.</summary>
    public static BatchPlan PutBack(IEnumerable<SettingDrift> drifts)
    {
        var ops = drifts
            .Select(d => d.Op with { OldValue = d.Now })
            .ToList();

        return new BatchPlan(ops, [], new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Select(o => o.AppKey).Distinct().Count(),
            NotApplicableAppCount: 0,
            AlreadyAtTargetCount: 0,
            UnrecognisedCount: 0,
            SystemComponentAppCount: 0));
    }

    /// <summary>Apps WinLevers uninstalled that are installed again, by name.</summary>
    /// <param name="uninstalls">The uninstall log.</param>
    /// <param name="installed">What is installed now.</param>
    public static IReadOnlyList<ReturnedApp> Returned(IEnumerable<UpdateLogEntry> uninstalls, IEnumerable<InstalledProgram> installed)
    {
        var byName = installed
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        return
        [
            .. uninstalls
                .Where(e => e.Status is UpdateStatus.Updated or UpdateStatus.RestartNeeded)
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.MaxBy(e => e.FinishedUtc)!)
                .Where(e => byName.ContainsKey(e.Name))
                .Select(e => new ReturnedApp(e.FinishedUtc, byName[e.Name]))
                .OrderByDescending(r => r.RemovedUtc),
        ];
    }

    /// <summary>Startup items that appeared at or after a time: first seen then, or never seen before.</summary>
    /// <param name="items">What starts with Windows now.</param>
    /// <param name="history">What the Startup page has seen; not changed here.</param>
    /// <param name="since">From when.</param>
    public static IReadOnlyList<StartupItem> NewStartup(IEnumerable<StartupItem> items, StartupHistory history, DateTimeOffset since) =>
        history.LastCheckUtc is null
            ? []
            : [.. items.Where(i => history.FirstSeen(i.Id) is not { } first || first >= since).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)];
}
