namespace WinLevers.Core.Updates;

/// <summary>One process as a snapshot of the process list shows it.</summary>
/// <param name="Id">Its process id.</param>
/// <param name="ParentId">The id of the process that started it.</param>
/// <param name="Name">Its executable's file name, such as vlc.exe.</param>
/// <param name="StartedUtc">When it started, or null if Windows would not say.</param>
public sealed record ProcessSeen(int Id, int ParentId, string Name, DateTimeOffset? StartedUtc);

/// <summary>Works out which programs an update's installer started, so they can be closed again.</summary>
/// <remarks>
/// Many installers start the app when they finish, and in the administrator
/// helper that app runs with administrator rights. Every process started
/// after winget, by winget or by one of the processes it started, belongs to
/// the update; the ones still running when winget is done were opened by the
/// installer. An app that was already running before the update is left
/// alone, because an installer that closes and restarts it is putting back
/// what the user had open. Installers that hand the launch to Explorer are
/// not winget's descendants and are not seen.
/// </remarks>
public static class LaunchedProcesses
{
    /// <summary>Adds to the tree every process in the snapshot started by one already in it, since the given time.</summary>
    /// <param name="tree">The update's processes so far, by id; starts with winget itself.</param>
    /// <param name="snapshot">The process list now.</param>
    /// <param name="since">When winget started. Older processes are not its children, whatever their parent id says: ids are reused.</param>
    public static void Grow(Dictionary<int, ProcessSeen> tree, IReadOnlyList<ProcessSeen> snapshot, DateTimeOffset since)
    {
        bool added;

        do
        {
            added = false;

            foreach (var process in snapshot)
            {
                if (!tree.ContainsKey(process.Id)
                    && tree.ContainsKey(process.ParentId)
                    && process.ParentId != process.Id
                    && (process.StartedUtc is null || process.StartedUtc >= since))
                {
                    tree[process.Id] = process;
                    added = true;
                }
            }
        }
        while (added);
    }

    /// <summary>The processes of the update still running, other than winget, whose program was not running before it.</summary>
    /// <param name="tree">The update's processes.</param>
    /// <param name="rootId">winget's process id.</param>
    /// <param name="now">The process list after winget finished.</param>
    /// <param name="runningBefore">The executable names running before the update started.</param>
    public static IReadOnlyList<ProcessSeen> ToClose(
        IReadOnlyDictionary<int, ProcessSeen> tree,
        int rootId,
        IReadOnlyList<ProcessSeen> now,
        IReadOnlySet<string> runningBefore) =>
    [
        .. now.Where(p => p.Id != rootId
                          && tree.TryGetValue(p.Id, out var seen)
                          && seen.StartedUtc == p.StartedUtc
                          && !runningBefore.Contains(p.Name)
                          && !Plumbing.Contains(p.Name)),
    ];

    // Started by winget and installers for themselves, never an app to close.
    private static readonly HashSet<string> Plumbing = new(StringComparer.OrdinalIgnoreCase)
    {
        "conhost.exe", "winget.exe", "WindowsPackageManagerServer.exe", "msiexec.exe", "AppInstallerCLI.exe",
    };
}
