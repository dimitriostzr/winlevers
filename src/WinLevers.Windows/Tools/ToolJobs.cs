using System.Globalization;
using WinLevers.Core.SystemInfo;
using WinLevers.Core.Tools;
using WinLevers.Core.Updates;

namespace WinLevers.Windows.Tools;

/// <summary>Carries out the small tools' jobs, in whichever process has the rights for them. Never throws.</summary>
/// <remarks>
/// Each job names what to do, never how: a cleanup key resolved against the
/// fixed catalogue, an adapter number and addresses, a hosts file's text that
/// has passed <see cref="AdminJob.Refusal"/>. Answers that are data, such as
/// the list of restore points, come back in the outcome's message.
/// </remarks>
public static class ToolJobs
{
    /// <summary>Runs one tool job.</summary>
    public static UpdateOutcome Run(UpdateJob job, Action<string> phase)
    {
        try
        {
            return job.Kind switch
            {
                UpdateJobKind.Cleanup => Cleanup(job, phase),
                UpdateJobKind.Dns => Dns(job, phase),
                UpdateJobKind.Hosts => Hosts(job, phase),
                UpdateJobKind.RestorePoint => RestorePoint(job, phase),
                UpdateJobKind.Wifi => Wifi(job),
                UpdateJobKind.Device => Device(job, phase),
                _ => new UpdateOutcome(job.Id, UpdateStatus.Failed, "Not a tool job."),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, exception.Message.Trim());
        }
    }

    private static UpdateOutcome Cleanup(UpdateJob job, Action<string> phase)
    {
        if (CleanupCatalog.Find(job.Id) is not { } category)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, "Unknown cleanup.");
        }

        phase("Cleaning…");
        var result = WindowsCleaner.Clean(category);
        return new UpdateOutcome(job.Id, UpdateStatus.Updated,
            $"Freed {InfoFormat.Bytes(result.FreedBytes)} from {result.Deleted.ToString(CultureInfo.InvariantCulture)} files" +
            (result.Skipped > 0 ? $"; {result.Skipped.ToString(CultureInfo.InvariantCulture)} in use or too new were left." : "."));
    }

    private static UpdateOutcome Dns(UpdateJob job, Action<string> phase)
    {
        phase("Setting DNS…");
        var servers = DnsServers.Decode(job.Payload)!;
        var problem = WindowsDnsTools.Apply(int.Parse(job.Id, CultureInfo.InvariantCulture), servers);
        return problem is null
            ? new UpdateOutcome(job.Id, UpdateStatus.Updated, $"Now {servers}.")
            : new UpdateOutcome(job.Id, UpdateStatus.Failed, problem);
    }

    private static UpdateOutcome Hosts(UpdateJob job, Action<string> phase)
    {
        phase("Saving the hosts file…");
        var problem = WindowsHostsStore.Write(job.Payload!);
        return problem is null
            ? new UpdateOutcome(job.Id, UpdateStatus.Updated, "Saved, and the DNS cache flushed.")
            : new UpdateOutcome(job.Id, UpdateStatus.Failed, problem);
    }

    private static UpdateOutcome RestorePoint(UpdateJob job, Action<string> phase)
    {
        var points = new WindowsRestorePoints();

        if (job.Id == "list")
        {
            var (list, problem) = points.List();
            return problem is null
                ? new UpdateOutcome(job.Id, UpdateStatus.Updated, WindowsRestorePoints.ToJson(list))
                : new UpdateOutcome(job.Id, UpdateStatus.Failed, problem);
        }

        phase("Making a restore point: this can take a minute…");
        var failed = points.Create(job.Payload!);
        return failed is null
            ? new UpdateOutcome(job.Id, UpdateStatus.Updated, "Restore point made.")
            : new UpdateOutcome(job.Id, UpdateStatus.Failed, failed);
    }

    // pnputil is Windows' own tool for what Device Manager does. Its
    // arguments are a fixed verb and an instance id that passed the job
    // check, handed over as separate arguments, never through a shell.
    private static UpdateOutcome Device(UpdateJob job, Action<string> phase)
    {
        if (WinLevers.Core.Devices.DeviceActions.JobRefusal(job) is { } refusal)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, refusal);
        }

        phase(job.Payload switch
        {
            "enable" => "Enabling…",
            "disable" => "Disabling…",
            "restart" => "Restarting the device…",
            "remove" => "Removing…",
            _ => "Scanning for hardware changes…",
        });

        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in WinLevers.Core.Devices.DeviceActions.Arguments(job))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("pnputil did not start.");

        // Both streams read at once, so a full one cannot stall the other,
        // and the wait has a limit that holds.
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(120_000))
        {
            process.Kill();
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, "pnputil did not finish within two minutes.");
        }

        var output = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult();

        // pnputil's last meaningful line says what happened, in Windows'
        // language; the exit code says whether it worked.
        var said = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(l => !l.StartsWith("Microsoft PnP Utility", StringComparison.OrdinalIgnoreCase)) ?? string.Empty;

        return process.ExitCode switch
        {
            0 => new UpdateOutcome(job.Id, UpdateStatus.Updated, Done(job.Payload)),
            3010 => new UpdateOutcome(job.Id, UpdateStatus.RestartNeeded, $"{Done(job.Payload)} Windows needs a restart to finish."),
            var code => new UpdateOutcome(job.Id, UpdateStatus.Failed, said.Length > 0 ? said : $"pnputil failed with code {code.ToString(CultureInfo.InvariantCulture)}."),
        };
    }

    private static string Done(string? verb) => verb switch
    {
        "enable" => "Enabled.",
        "disable" => "Disabled.",
        "restart" => "Restarted.",
        "remove" => "Removed.",
        _ => "Scanned for hardware changes.",
    };

    private static UpdateOutcome Wifi(UpdateJob job)
    {
        var wifi = new WindowsWifi();

        if (job.Id == "key")
        {
            var key = wifi.Key(job.Payload!);
            return new UpdateOutcome(job.Id, UpdateStatus.Updated, key ?? string.Empty);
        }

        var problem = wifi.Forget(job.Payload!);
        return problem is null
            ? new UpdateOutcome(job.Id, UpdateStatus.Updated, "Forgotten.")
            : new UpdateOutcome(job.Id, UpdateStatus.Failed, problem);
    }
}
