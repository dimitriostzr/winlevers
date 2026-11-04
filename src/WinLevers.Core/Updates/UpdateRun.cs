using System.Text.RegularExpressions;

namespace WinLevers.Core.Updates;

/// <summary>Carries out jobs one after another, the same way in the app and in the administrator helper.</summary>
public static partial class UpdateRun
{
    /// <summary>Runs every job, reporting each as it starts and ends, and returns the final outcomes in job order.</summary>
    /// <param name="jobs">What to do.</param>
    /// <param name="executor">Who does it.</param>
    /// <param name="report">Told about each start and each end.</param>
    /// <param name="stopRequested">Asked before each job; once true, the rest are skipped.</param>
    public static IReadOnlyList<UpdateOutcome> Execute(
        IReadOnlyList<UpdateJob> jobs,
        IUpdateExecutor executor,
        Action<UpdateOutcome> report,
        Func<bool> stopRequested)
    {
        var outcomes = new List<UpdateOutcome>(jobs.Count);

        foreach (var job in jobs)
        {
            UpdateOutcome outcome;

            if (stopRequested())
            {
                outcome = new UpdateOutcome(job.Id, UpdateStatus.Skipped, "Not started: you stopped the updates.");
            }
            else
            {
                string? last = null;

                // Only a change of phase is passed on: the administrator
                // helper writes each one to disk for the app to read.
                void Phase(string text)
                {
                    if (text != last)
                    {
                        last = text;
                        report(new UpdateOutcome(job.Id, UpdateStatus.Running, text));
                    }
                }

                Phase("Starting…");

                try
                {
                    outcome = executor.Run(job, Phase);
                }
                catch (Exception exception)
                {
                    // An executor promises not to throw; one that does still
                    // must not cost the jobs after it.
                    outcome = new UpdateOutcome(job.Id, UpdateStatus.Failed, exception.Message);
                }
            }

            outcomes.Add(outcome);
            report(outcome);
        }

        return outcomes;
    }

    /// <summary>Puts the Windows Update jobs last and asks the Store between the apps and Windows.</summary>
    /// <remarks>Windows updates are the ones that want a restart, so everything else is done by then.</remarks>
    public static IReadOnlyList<UpdateJob> Order(IEnumerable<UpdateJob> jobs, bool askStore)
    {
        var all = jobs.Where(j => j.Kind != UpdateJobKind.StoreScan).ToList();
        var ordered = all.Where(j => j.Kind == UpdateJobKind.Winget).ToList();

        if (askStore)
        {
            ordered.Add(UpdateJob.StoreScan);
        }

        ordered.AddRange(all.Where(j => j.Kind == UpdateJobKind.WindowsUpdate));
        return ordered;
    }

    /// <summary>Why a job is not one the administrator helper will run, or null when it is.</summary>
    /// <remarks>
    /// The helper runs as an administrator and the plan comes from a folder
    /// the user can write to, so everything it would pass to winget is checked
    /// against what winget ids and sources and Windows Update ids look like.
    /// </remarks>
    public static string? Refusal(UpdateJob job) => job.Kind switch
    {
        UpdateJobKind.Winget when !PackageId().IsMatch(job.Id) => $"\"{job.Id}\" is not a winget package id.",
        UpdateJobKind.Winget when job.Source is not ("winget" or "msstore") => $"\"{job.Source}\" is not a winget source WinLevers updates from.",
        UpdateJobKind.WindowsUpdate when !Guid.TryParse(job.Id, out _) => $"\"{job.Id}\" is not a Windows Update id.",
        UpdateJobKind.StoreScan when job.Id != UpdateJob.AllStoreApps => "The Store job names a single app.",

        // Only machine-wide programs need the helper, and it reads their
        // uninstall command itself from HKLM, which only administrators and
        // installers can write; a per-user entry's command is the user's own
        // to write, and must never run as an administrator.
        UpdateJobKind.Uninstall when Programs.ProgramKey.ParseDesktop(job.Id) is not { Root: not Programs.ProgramKey.Root.User } =>
            $"\"{job.Id}\" is not a program installed for every user.",
        UpdateJobKind.Winget or UpdateJobKind.WindowsUpdate or UpdateJobKind.StoreScan or UpdateJobKind.Uninstall => null,
        UpdateJobKind.Cleanup or UpdateJobKind.Dns or UpdateJobKind.Hosts or UpdateJobKind.RestorePoint or UpdateJobKind.Wifi => Tools.AdminJob.Refusal(job),
        UpdateJobKind.Device => Devices.DeviceActions.JobRefusal(job),
        _ => "Unknown kind of update.",
    };

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{0,127}\z")]
    private static partial Regex PackageId();
}

/// <summary>Runs jobs in this process, for when the app was started as an administrator.</summary>
/// <param name="executor">Makes a fresh executor for each run, as the helper does.</param>
public sealed class LocalUpdateInstaller(Func<IUpdateExecutor> executor) : IUpdateInstaller
{
    /// <inheritdoc/>
    public Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop) =>
        Task.Run(() => UpdateRun.Execute(jobs, executor(), progress.Report, () => stop.IsCancellationRequested), CancellationToken.None);
}
