namespace WinLevers.Core.Updates;

/// <summary>Finds updates for desktop and Store apps.</summary>
public interface IAppUpdateFinder
{
    /// <summary>The apps with a newer version. Never throws: what went wrong is in <see cref="UpdateScan.Problem"/>.</summary>
    Task<UpdateScan> FindAsync(CancellationToken cancellationToken = default);
}

/// <summary>Finds what Windows Update has on offer.</summary>
public interface IWindowsUpdateFinder
{
    /// <summary>The updates not installed and not hidden. Never throws.</summary>
    Task<UpdateScan> FindAsync(CancellationToken cancellationToken = default);

    /// <summary>Which Windows this is and what Windows Update last did, or null when it cannot be read. Never throws.</summary>
    Task<WindowsUpdateStatus?> StatusAsync(CancellationToken cancellationToken = default) => Task.FromResult<WindowsUpdateStatus?>(null);
}

/// <summary>Windows itself, as the Updates page sums it up.</summary>
/// <param name="Edition">"Windows 11 Pro".</param>
/// <param name="Version">"24H2", or empty.</param>
/// <param name="Build">"26100.2314".</param>
/// <param name="LastInstalled">When Windows Update last installed something, if it says.</param>
/// <param name="RestartPending">Whether installed updates are waiting for a restart to finish.</param>
public sealed record WindowsUpdateStatus(string Edition, string Version, string Build, DateTimeOffset? LastInstalled, bool RestartPending);

/// <summary>Carries out one job at a time, in whichever process has the rights for it.</summary>
public interface IUpdateExecutor
{
    /// <summary>Carries out a job and says what happened. Never throws.</summary>
    /// <param name="job">What to do.</param>
    /// <param name="phase">Told what it is doing now, such as "Downloading…", as it goes.</param>
    UpdateOutcome Run(UpdateJob job, Action<string> phase);
}

/// <summary>Installs a list of jobs, reporting each as it starts and ends.</summary>
/// <remarks>
/// Updates are not journaled and cannot be undone: winget cannot reliably
/// go back a version and Windows Update uninstalls only some updates. The
/// page says so before anything starts.
/// </remarks>
public interface IUpdateInstaller
{
    /// <summary>Installs the jobs in order, one outcome per job. Never throws.</summary>
    /// <param name="jobs">What to do.</param>
    /// <param name="progress">Told when each job starts and ends.</param>
    /// <param name="stop">Cancelled to stop after the job under way; the rest are skipped.</param>
    Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop);
}

/// <summary>The updates the user asked never to be offered, by <see cref="PendingUpdate.Key"/>.</summary>
public interface IUpdateHoldStore
{
    /// <summary>The held keys.</summary>
    IReadOnlySet<string> Load();

    /// <summary>Replaces the held keys. A failure is swallowed: losing it loses only the holds.</summary>
    void Save(IReadOnlyCollection<string> keys);
}

/// <summary>An in-memory <see cref="IUpdateHoldStore"/> for tests.</summary>
public sealed class InMemoryUpdateHolds : IUpdateHoldStore
{
    private HashSet<string> _keys = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public IReadOnlySet<string> Load() => _keys;

    /// <inheritdoc/>
    public void Save(IReadOnlyCollection<string> keys) => _keys = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
}
