using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using WinLevers.Core.Updates;

namespace WinLevers.Windows.Updates;

/// <summary>Finds and installs app updates by running winget.exe.</summary>
/// <remarks>
/// winget comes with App Installer and lives behind an app execution alias
/// in the user's WindowsApps folder, which is on PATH for the signed-in user
/// and for an administrator prompt answered by that same user.
/// </remarks>
public sealed class WingetCli : IAppUpdateFinder
{
    private const string NotInstalled =
        "winget is not installed. It comes with App Installer from the Microsoft Store; without it WinLevers cannot update desktop apps.";

    // In the administrator helper, winget is looked for on the PATH of
    // whoever answered the prompt.
    private const string NotStarted =
        "winget could not be started with administrator rights. If the prompt was answered with a different account, that account needs App Installer too.";

    /// <inheritdoc/>
    public async Task<UpdateScan> FindAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var (exitCode, output) = await RunAsync(Winget.ListArguments, cancellationToken);
            var scan = Winget.ParseUpgrades(output);

            if (scan.Updates.Count > 0 || exitCode is 0 or Winget.NoApplicationsFound or Winget.UpdateNotApplicable)
            {
                return scan;
            }

            return UpdateScan.Failed($"winget could not list updates (0x{exitCode:X8}). {LastLine(output)}".Trim());
        }
        catch (Win32Exception)
        {
            return UpdateScan.Failed(NotInstalled);
        }
        catch (OperationCanceledException)
        {
            return UpdateScan.Failed("The check was cancelled.");
        }
    }

    /// <summary>Upgrades one package, saying what it is doing as winget moves from step to step. Never throws.</summary>
    public static UpdateOutcome Upgrade(UpdateJob job, Action<string> phase)
    {
        var before = job.CloseLaunchedApps ? ProcessWatch.RunningNow() : null;
        ProcessWatch? watch = null;

        try
        {
            var (exitCode, output) = RunAsync(
                Winget.UpgradeArguments(job),
                CancellationToken.None,
                line =>
                {
                    if (Winget.PhaseOf(line) is { } now)
                    {
                        phase(now);
                    }
                },
                started: process => watch = before is null ? null : ProcessWatch.Follow(process, before)).GetAwaiter().GetResult();

            var outcome = Winget.Describe(job.Id, exitCode, LastLine(output));

            if (watch is null)
            {
                return outcome;
            }

            phase("Closing what the installer opened…");
            var closed = watch.CloseLaunched();

            return closed.Count == 0
                ? outcome
                : outcome with { Message = $"{outcome.Message} Closed {string.Join(", ", closed)}, which the installer opened." };
        }
        catch (Win32Exception)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, NotStarted);
        }
        finally
        {
            watch?.Dispose();
        }
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        Action<string>? onLine = null,
        Action<Process>? started = null)
    {
        var start = new ProcessStartInfo("winget.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        var output = new StringBuilder();

        // Line by line as winget writes, so each step can be shown while it
        // runs. Both streams at once: a full stderr pipe would otherwise stall
        // winget while this waits on stdout.
        void Take(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is not { } line)
            {
                return;
            }

            lock (output)
            {
                output.AppendLine(line);
            }

            onLine?.Invoke(line);
        }

        process.OutputDataReceived += Take;
        process.ErrorDataReceived += Take;

        if (!process.Start())
        {
            throw new Win32Exception("winget did not start.");
        }

        started?.Invoke(process);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        lock (output)
        {
            return (process.ExitCode, output.ToString());
        }
    }

    // The last thing winget said that is not a progress bar.
    private static string LastLine(string output) =>
        output.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(l => l[(l.LastIndexOf('\r') + 1)..].Trim())
            .LastOrDefault(l => l.Length > 0 && !l.Contains('█') && !l.Contains('▒') && l is not ("-" or "\\" or "|" or "/"))
        ?? string.Empty;

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // Already gone.
        }
    }
}
