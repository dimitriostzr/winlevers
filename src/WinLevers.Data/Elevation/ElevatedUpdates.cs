using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinLevers.Core.Updates;

namespace WinLevers.Data.Elevation;

/// <summary>The files the app and the administrator helper pass between them for updates.</summary>
/// <remarks>
/// The same arrangement as <see cref="ElevatedPlanFile"/>: the jobs go in a
/// file whose SHA-256 is on the helper's command line, and the helper answers
/// one JSON line at a time, flushed, so the app can show progress while it
/// works. A stop file, which the app creates and the helper only looks for,
/// asks it to skip whatever has not started.
/// </remarks>
public static class ElevatedUpdateFile
{
    /// <summary>The command-line switch that turns the app into the update helper.</summary>
    public const string Flag = "--elevated-update";

    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Where the helper's answers go.</summary>
    public static string OutcomesPath(string planPath) => planPath + ".outcomes.jsonl";

    /// <summary>The file whose existence asks the helper to stop after the job under way.</summary>
    public static string StopPath(string planPath) => planPath + ".stop";

    /// <summary>Writes the jobs and returns the file's path and hash.</summary>
    public static (string Path, string Sha256) Write(IReadOnlyList<UpdateJob> jobs, string directory)
    {
        Directory.CreateDirectory(directory);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(jobs, Options);
        var path = Path.Combine(directory, $"updates-{Guid.NewGuid():n}.json");

        File.WriteAllBytes(path, bytes);

        return (path, Hash(bytes));
    }

    /// <summary>Reads the jobs, refusing a file whose bytes do not match the approved hash.</summary>
    /// <exception cref="InvalidDataException">The file was changed, or is not a list of jobs.</exception>
    public static IReadOnlyList<UpdateJob> Read(string path, string expectedSha256)
    {
        var bytes = File.ReadAllBytes(path);

        if (!string.Equals(Hash(bytes), expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The updates were changed after they were approved. Nothing was installed.");
        }

        try
        {
            return JsonSerializer.Deserialize<List<UpdateJob>>(bytes, Options)
                   ?? throw new InvalidDataException("The list of updates is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The list of updates could not be read.", exception);
        }
    }

    /// <summary>Opens the outcomes file for the helper, refusing one that already exists.</summary>
    public static StreamWriter CreateOutcomes(string planPath) =>
        new(new FileStream(OutcomesPath(planPath), FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));

    /// <summary>Appends one outcome and flushes it to disk.</summary>
    public static void Append(StreamWriter writer, UpdateOutcome outcome)
    {
        writer.WriteLine(JsonSerializer.Serialize(outcome, Options));
        writer.Flush();
        ((FileStream)writer.BaseStream).Flush(flushToDisk: true);
    }

    /// <summary>The complete lines the helper has written so far, while it may still be writing.</summary>
    /// <remarks>A line without its newline yet is left for the next read, never guessed at.</remarks>
    public static IReadOnlyList<UpdateOutcome> ReadOutcomes(string planPath)
    {
        string text;

        try
        {
            using var stream = new FileStream(OutcomesPath(planPath), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            text = reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var outcomes = new List<UpdateOutcome>();
        var end = text.LastIndexOf('\n');

        foreach (var line in end < 0 ? [] : text[..end].Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                if (JsonSerializer.Deserialize<UpdateOutcome>(line, Options) is { } outcome)
                {
                    outcomes.Add(outcome);
                }
            }
            catch (JsonException)
            {
                break;
            }
        }

        return outcomes;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}

/// <summary>The administrator side: <c>WinLevers.App.exe --elevated-update &lt;jobs&gt; &lt;sha256&gt;</c>.</summary>
/// <remarks>
/// Installs the approved updates one at a time and exits. The list is refused
/// whole, before anything runs, if any job is not something WinLevers itself
/// would have asked for: an id that is not a winget id or a Windows Update id,
/// or a source other than winget's own two.
/// </remarks>
public static class ElevatedUpdateHelper
{
    /// <summary>Whether the command line asks for the update helper.</summary>
    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Count > 0 && args[0] == ElevatedUpdateFile.Flag;

    /// <summary>Runs the helper and returns its exit code, one of <see cref="ElevatedHelper"/>'s.</summary>
    public static int Run(IReadOnlyList<string> args, IUpdateExecutor executor, bool isElevated, HelperChecks? checks = null)
    {
        if (args.Count != 3)
        {
            return ElevatedHelper.Refused;
        }

        var planPath = Path.GetFullPath(args[1]);

        if (!HelperChecks.IsLocal(planPath))
        {
            return ElevatedHelper.Refused;
        }

        if (!isElevated)
        {
            return ElevatedHelper.Refuse(planPath, ElevatedHelper.NotElevated, "The administrator helper is not running as an administrator.");
        }

        if (checks?.FolderProblem?.Invoke() is { } unsafeFolder)
        {
            return ElevatedHelper.Refuse(planPath, ElevatedHelper.Refused, unsafeFolder);
        }

        if (ElevatedHelper.IsLink(Path.GetDirectoryName(planPath)))
        {
            return ElevatedHelper.Refuse(planPath, ElevatedHelper.Refused, "The folder holding the updates is a link to somewhere else.");
        }

        IReadOnlyList<UpdateJob> jobs;

        try
        {
            jobs = ElevatedUpdateFile.Read(planPath, args[2]);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return ElevatedHelper.Refuse(planPath, ElevatedHelper.Refused, exception.Message);
        }

        if (jobs.Select(UpdateRun.Refusal).FirstOrDefault(r => r is not null) is { } refusal)
        {
            return ElevatedHelper.Refuse(planPath, ElevatedHelper.Refused, refusal);
        }

        // Listing restore points changes nothing and shows nothing secret;
        // everything else is shown to the administrator first.
        if (checks?.Confirm is { } confirm
            && !jobs.All(j => j.Kind == UpdateJobKind.RestorePoint && j.Id == "list")
            && !confirm("WinLevers is about to do this with administrator rights:", HelperChecks.Trim([.. jobs.Select(Describe)])))
        {
            return ElevatedHelper.Refuse(planPath, ElevatedHelper.Declined, "You did not approve this in WinLevers' administrator window, so nothing was done.");
        }

        try
        {
            using var outcomes = ElevatedUpdateFile.CreateOutcomes(planPath);
            var stop = ElevatedUpdateFile.StopPath(planPath);

            UpdateRun.Execute(jobs, executor, o => ElevatedUpdateFile.Append(outcomes, o), () => File.Exists(stop));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ElevatedHelper.Refuse(planPath, ElevatedHelper.Refused, $"Could not record the outcome of the updates: {exception.Message}");
        }

        return ElevatedHelper.Ok;
    }

    /// <summary>One job in words, for the administrator's window.</summary>
    public static string Describe(UpdateJob job) => job.Kind switch
    {
        UpdateJobKind.Winget => $"Update {job.Name} with winget ({job.Id})",
        UpdateJobKind.WindowsUpdate => $"Install the Windows update {job.Name}",
        UpdateJobKind.StoreScan => "Ask the Microsoft Store to update its apps",
        UpdateJobKind.Uninstall => $"Uninstall {job.Name}",
        UpdateJobKind.Cleanup => $"Empty {job.Name}",
        UpdateJobKind.Dns => $"Set the DNS servers of {job.Name}",
        UpdateJobKind.Hosts => "Replace the hosts file",
        UpdateJobKind.RestorePoint when job.Id == "create" => $"Make a restore point: {job.Payload}",
        UpdateJobKind.RestorePoint => "List the restore points",
        UpdateJobKind.Wifi when job.Id == "key" => $"Show the saved password of the Wi-Fi network {job.Payload}",
        UpdateJobKind.Wifi => $"Forget the Wi-Fi network {job.Payload}",
        UpdateJobKind.Device when job.Payload == "scan" => "Scan for hardware changes",
        UpdateJobKind.Device when job.Payload is { Length: > 0 } verb => $"{char.ToUpperInvariant(verb[0])}{verb[1..]} the device {job.Name} ({job.Id})",
        _ => job.Name,
    };
}

/// <summary>Installs updates in an administrator copy of the app, behind one UAC prompt for the whole list.</summary>
/// <param name="executablePath">The app's own exe.</param>
/// <param name="workDirectory">Where the job and outcome files are exchanged.</param>
/// <param name="folderProblem">Why the app's folder cannot run as an administrator, asked before prompting; null to skip.</param>
public sealed class ElevatedUpdateRunner(string executablePath, string workDirectory, Func<string?>? folderProblem = null) : IUpdateInstaller
{
    private const int ErrorCancelled = 1223;
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(500);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop)
    {
        if (jobs.Count == 0)
        {
            return [];
        }

        // Said now rather than after a UAC prompt the helper would refuse.
        if (folderProblem?.Invoke() is { } unsafeFolder)
        {
            return Fill(jobs, [], UpdateStatus.Failed, unsafeFolder);
        }

        string planPath;
        string hash;

        try
        {
            (planPath, hash) = ElevatedUpdateFile.Write(jobs, workDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Fill(jobs, [], UpdateStatus.Failed, $"Could not prepare the updates for the administrator helper: {exception.Message}");
        }

        var seen = 0;
        var reported = new List<UpdateOutcome>();

        void Catch()
        {
            var all = ElevatedUpdateFile.ReadOutcomes(planPath);

            foreach (var outcome in all.Skip(seen))
            {
                reported.Add(outcome);
                progress.Report(outcome);
            }

            seen = Math.Max(seen, all.Count);
        }

        try
        {
            var start = new ProcessStartInfo(executablePath)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Environment.SystemDirectory,
                ArgumentList = { ElevatedUpdateFile.Flag, planPath, hash },
            };

            using var process = Process.Start(start)
                ?? throw new InvalidOperationException("Windows did not start the administrator helper.");

            var stopAsked = false;

            while (!process.HasExited)
            {
                if (stop.IsCancellationRequested && !stopAsked)
                {
                    stopAsked = TryTouch(ElevatedUpdateFile.StopPath(planPath));
                }

                await Task.Delay(PollEvery, CancellationToken.None);
                Catch();
            }

            Catch();

            return Fill(jobs, reported, UpdateStatus.Failed, process.ExitCode == ElevatedHelper.Ok
                ? "The administrator helper stopped before reaching this one."
                : ReadError(planPath) ?? $"The administrator helper failed (exit code {process.ExitCode}).");
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
        {
            return Fill(jobs, [], UpdateStatus.Skipped, "You declined the administrator prompt, so nothing was installed.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return Fill(jobs, [], UpdateStatus.Failed, $"Could not start the administrator helper: {exception.Message}");
        }
        finally
        {
            foreach (var path in new[] { planPath, ElevatedUpdateFile.OutcomesPath(planPath), ElevatedUpdateFile.StopPath(planPath), ElevatedPlanFile.ErrorPath(planPath) })
            {
                TryDelete(path);
            }
        }
    }

    // Each job's last word from the helper, or the given reason when it
    // never got that far.
    private static List<UpdateOutcome> Fill(IReadOnlyList<UpdateJob> jobs, IReadOnlyList<UpdateOutcome> reported, UpdateStatus status, string reason) =>
    [
        .. jobs.Select(job => reported.LastOrDefault(o => o.Id == job.Id && o.Status != UpdateStatus.Running)
                              ?? new UpdateOutcome(job.Id, status, reason)),
    ];

    private static string? ReadError(string planPath)
    {
        try
        {
            var path = ElevatedPlanFile.ErrorPath(planPath);
            var text = File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
            return text.Length > 0 ? text : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool TryTouch(string path)
    {
        try
        {
            File.WriteAllBytes(path, []);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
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
            // A leftover file is harmless: running it needs another UAC approval.
        }
    }
}
