using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;

namespace WinLevers.Core.Startup;

/// <summary>Turns "switch these off" or "switch these on" into an ordinary batch.</summary>
/// <remarks>
/// One write per item, to the item's own switch, so the batch is previewed,
/// snapshotted, journaled and undone like any lever. Items already in the
/// state asked for, and items with no switch, are reported rather than
/// planned, so the preview says what will not happen as well as what will.
/// </remarks>
public static class StartupPlanner
{
    /// <summary>The lever id a startup item's change is journaled under.</summary>
    public static string LeverIdFor(StartupKind kind) => kind switch
    {
        StartupKind.RunKey => "startup.run",
        StartupKind.StartupFolder => "startup.folder",
        StartupKind.ScheduledTask => "startup.task",
        StartupKind.Service => "startup.service",
        _ => "startup.shellext",
    };

    /// <summary>Whether a lever id is one of the startup auditor's.</summary>
    public static bool IsStartupLever(string leverId) => leverId.StartsWith("startup.", StringComparison.Ordinal);

    /// <summary>The journal's subject for an item.</summary>
    public static AppKey KeyFor(StartupItem item) => new($"startup:{item.Id}");

    /// <summary>The batch that moves the given items to a state.</summary>
    public static BatchPlan Plan(IEnumerable<StartupItem> items, StartupState target)
    {
        var ops = new List<WriteOp>();
        var rejections = new List<PlanRejection>();

        foreach (var item in items.DistinctBy(i => i.Id))
        {
            var leverId = LeverIdFor(item.Kind);

            if (item.Switch is not { } toggle)
            {
                rejections.Add(new PlanRejection(leverId, KeyFor(item), item.Name, RejectionReason.NotApplicable,
                    item.NoSwitchReason ?? "WinLevers cannot switch this."));
                continue;
            }

            if (item.State == target)
            {
                rejections.Add(new PlanRejection(leverId, KeyFor(item), item.Name, RejectionReason.AlreadyAtTarget,
                    target == StartupState.Disabled ? "Already off." : "Already on."));
                continue;
            }

            ops.Add(new WriteOp(
                leverId,
                KeyFor(item),
                item.Name,
                toggle.Scope,
                item.Location,
                toggle.Address,
                toggle.Current,
                target == StartupState.Disabled ? toggle.Disabled : toggle.Enabled));
        }

        return new BatchPlan(ops, rejections, new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Count,
            NotApplicableAppCount: rejections.Count(r => r.Reason == RejectionReason.NotApplicable),
            AlreadyAtTargetCount: rejections.Count(r => r.Reason == RejectionReason.AlreadyAtTarget),
            UnrecognisedCount: 0,
            SystemComponentAppCount: 0));
    }
}
