using System.ComponentModel;
using System.Diagnostics;
using WinLevers.Core.Apply;
using WinLevers.Core.Levers;

namespace WinLevers.Data.Elevation;

/// <summary>Runs machine-scope ops in an administrator copy of the app, behind one UAC prompt.</summary>
/// <param name="executablePath">The app's own exe, which becomes the helper when given <see cref="ElevatedPlanFile.Flag"/>.</param>
/// <param name="workDirectory">Where plan and outcome files are exchanged.</param>
/// <param name="folderProblem">Why the app's folder cannot run as an administrator, asked before prompting; null to skip.</param>
public sealed class ElevatedProcessRunner(string executablePath, string workDirectory, Func<string?>? folderProblem = null) : IElevatedRunner
{
    // ERROR_CANCELLED: the user answered No to the UAC prompt.
    private const int ErrorCancelled = 1223;

    /// <summary>Where the plan files go unless told otherwise.</summary>
    public static string DefaultWorkDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "pending");

    /// <inheritdoc/>
    public IReadOnlyList<OpOutcome> Run(IReadOnlyList<WriteOp> ops)
    {
        if (ops.Count == 0)
        {
            return [];
        }

        // Said now rather than after a UAC prompt the helper would refuse.
        if (folderProblem?.Invoke() is { } unsafeFolder)
        {
            return FailAll(ops.Count, [], unsafeFolder);
        }

        string planPath;
        string hash;

        try
        {
            (planPath, hash) = ElevatedPlanFile.Write(ops, workDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FailAll(ops.Count, [], $"Could not prepare the changes for the administrator helper: {exception.Message}");
        }

        try
        {
            var start = new ProcessStartInfo(executablePath)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Environment.SystemDirectory,
                ArgumentList = { ElevatedPlanFile.Flag, planPath, hash },
            };

            using var process = Process.Start(start)
                ?? throw new InvalidOperationException("Windows did not start the administrator helper.");

            process.WaitForExit();

            var outcomes = ElevatedPlanFile.ReadOutcomes(planPath);

            return FailAll(ops.Count, outcomes, process.ExitCode == ElevatedHelper.Ok
                ? "The administrator helper stopped before reaching this change."
                : ReadError(planPath) ?? $"The administrator helper failed (exit code {process.ExitCode}).");
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            return FailAll(ops.Count, [], "You declined the administrator prompt, so this was not changed.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return FailAll(ops.Count, [], $"Could not start the administrator helper: {exception.Message}");
        }
        finally
        {
            TryDelete(planPath);
            TryDelete(ElevatedPlanFile.OutcomesPath(planPath));
            TryDelete(ElevatedPlanFile.ErrorPath(planPath));
        }
    }

    // Every op the helper answered for keeps its answer; the rest failed for
    // the given reason. A helper that stopped part way made the changes it
    // reported and, as far as anyone can tell, none of the others.
    private static List<OpOutcome> FailAll(int count, IReadOnlyList<OpOutcome> reported, string reason)
    {
        var outcomes = new List<OpOutcome>(count);
        outcomes.AddRange(reported.Take(count));

        while (outcomes.Count < count)
        {
            outcomes.Add(new OpOutcome(ChangeStatus.Failed, null, reason));
        }

        return outcomes;
    }

    private static string? ReadError(string planPath)
    {
        try
        {
            var path = ElevatedPlanFile.ErrorPath(planPath);

            if (!File.Exists(path))
            {
                return null;
            }

            var text = File.ReadAllText(path).Trim();
            return text.Length > 0 ? text : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A leftover plan is harmless: applying it needs another UAC approval.
        }
    }
}
