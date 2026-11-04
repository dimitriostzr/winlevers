using System.ComponentModel;
using System.Diagnostics;
using Windows.ApplicationModel;
using Windows.Management.Deployment;
using WinLevers.Core.Programs;
using WinLevers.Core.Registry;
using WinLevers.Core.Updates;

namespace WinLevers.Windows.Programs;

/// <summary>Lists desktop programs from the Uninstall registries and packages from the package manager.</summary>
public sealed class WindowsProgramInventory(IRegistry registry) : IProgramInventory
{
    /// <inheritdoc/>
    public Task<(IReadOnlyList<InstalledProgram> Programs, IReadOnlyList<string> Problems)> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            var programs = new List<InstalledProgram>();
            var problems = new List<string>();

            try
            {
                programs.AddRange(ProgramScan.Read(registry));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                problems.Add($"Desktop programs: {exception.Message}");
            }

            try
            {
                programs.AddRange(Packages());
            }
            catch (Exception exception)
            {
                problems.Add($"Store apps: {exception.Message}");
            }

            return ((IReadOnlyList<InstalledProgram>)programs, (IReadOnlyList<string>)problems);
        }, cancellationToken);

    // The signed-in user's packages, as Settings lists them: no frameworks,
    // resource packs or packages with no name of their own.
    private static IEnumerable<InstalledProgram> Packages()
    {
        foreach (var package in new PackageManager().FindPackagesForUser(string.Empty))
        {
            InstalledProgram? program = null;

            try
            {
                if (package.IsFramework || package.IsResourcePackage)
                {
                    continue;
                }

                var name = package.DisplayName;

                if (string.IsNullOrWhiteSpace(name) || name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var version = package.Id.Version;

                program = new InstalledProgram(ProgramKey.Store(package.Id.FullName), name.Trim(), ProgramSource.Store)
                {
                    Publisher = package.PublisherDisplayName,
                    Version = $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}",
                    InstalledOn = DateOnly.FromDateTime(package.InstalledDate.LocalDateTime),
                    Location = Location(package),
                    IsWindowsPart = package.SignatureKind == PackageSignatureKind.System,
                    PackageFullName = package.Id.FullName,
                };
            }
            catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or FileNotFoundException)
            {
                // A package being installed or removed right now can fail
                // half way through being read; it is left out.
            }

            if (program is not null)
            {
                yield return program;
            }
        }
    }

    private static string? Location(Package package)
    {
        try
        {
            return package.InstalledPath;
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException or FileNotFoundException)
        {
            return null;
        }
    }
}

/// <summary>Removes one installed app: its own uninstaller for a desktop program, the package manager for a package.</summary>
/// <remarks>
/// The entry is read afresh from the registry, never taken from the job, so
/// the administrator helper runs only what an installer registered for
/// every user. A program whose uninstaller has a window waits for the user
/// to finish with it.
/// </remarks>
public sealed class ProgramUninstaller(IRegistry registry)
{
    private static readonly TimeSpan SettleFor = TimeSpan.FromSeconds(20);

    /// <summary>Removes the app the job names. Never throws.</summary>
    public UpdateOutcome Run(UpdateJob job, Action<string> phase)
    {
        try
        {
            if (ProgramKey.ParseStore(job.Id) is { } fullName)
            {
                return RemovePackage(job, fullName, phase);
            }

            if (ProgramKey.ParseDesktop(job.Id) is { } desktop)
            {
                return RemoveProgram(job, desktop.Root, desktop.KeyName, phase);
            }

            return new UpdateOutcome(job.Id, UpdateStatus.Failed, "Not an app WinLevers knows how to remove.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, exception.Message.Trim());
        }
    }

    private static UpdateOutcome RemovePackage(UpdateJob job, string fullName, Action<string> phase)
    {
        phase("Removing…");

        var result = new PackageManager().RemovePackageAsync(fullName).AsTask().GetAwaiter().GetResult();

        return result.ExtendedErrorCode is null || result.ExtendedErrorCode.HResult == 0
            ? new UpdateOutcome(job.Id, UpdateStatus.Updated, "Removed.")
            : new UpdateOutcome(job.Id, UpdateStatus.Failed, string.IsNullOrWhiteSpace(result.ErrorText) ? result.ExtendedErrorCode.Message : result.ErrorText.Trim());
    }

    private UpdateOutcome RemoveProgram(UpdateJob job, ProgramKey.Root root, string keyName, Action<string> phase)
    {
        if (ProgramScan.ReadOne(registry, root, keyName) is not { } program)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Updated, "Already gone.");
        }

        if (!program.CanRemove || UninstallPlan.For(program) is not { } plan)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, "Its installer registered no way to remove it.");
        }

        phase(plan.Silent ? "Uninstalling…" : "Waiting for its uninstaller: finish the steps in its window");

        // msiexec from System32, never by name, and machine-wide variables
        // from Windows' known folders: this may run as an administrator.
        var uninstaller = Path.GetFileName(plan.FileName).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || plan.FileName.Equals("msiexec", StringComparison.OrdinalIgnoreCase)
            ? Tools.TrustedPaths.System("msiexec.exe")
            : Tools.TrustedPaths.Expand(plan.FileName);
        var start = new ProcessStartInfo(uninstaller, Tools.TrustedPaths.Expand(plan.Arguments))
        {
            UseShellExecute = false,
            CreateNoWindow = plan.Silent,
        };

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows did not start its uninstaller.");
        process.WaitForExit();

        var exit = process.ExitCode;

        if (program.MsiProductCode is not null || Path.GetFileName(plan.FileName).StartsWith("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            var (removed, restart, cancelled) = UninstallPlan.MsiResult(exit);

            return cancelled ? new UpdateOutcome(job.Id, UpdateStatus.Skipped, "Cancelled.")
                : restart ? new UpdateOutcome(job.Id, UpdateStatus.RestartNeeded, Leftover(program, "Removed; Windows needs a restart to finish."))
                : removed ? new UpdateOutcome(job.Id, UpdateStatus.Updated, Leftover(program, "Removed."))
                : new UpdateOutcome(job.Id, UpdateStatus.Failed, $"Windows Installer stopped with code {exit}.");
        }

        // Many uninstallers hand over to a copy of themselves and exit at
        // once, so whether the entry is gone is the real answer.
        var until = DateTime.UtcNow + SettleFor;

        while (ProgramScan.Exists(registry, root, keyName) && DateTime.UtcNow < until)
        {
            Thread.Sleep(500);
        }

        return !ProgramScan.Exists(registry, root, keyName)
            ? new UpdateOutcome(job.Id, UpdateStatus.Updated, Leftover(program, "Removed."))
            : plan.Silent
                ? new UpdateOutcome(job.Id, UpdateStatus.Failed, $"Its uninstaller finished with code {exit}, and it is still installed.")
                : new UpdateOutcome(job.Id, UpdateStatus.Started, "Its uninstaller's window may still be open, or it was cancelled. Check again when it is done.");
    }

    private static string Leftover(InstalledProgram program, string message) =>
        program.Location is { Length: > 3 } folder && Directory.Exists(folder)
            ? $"{message} Its folder was left behind: {folder}"
            : message;
}
