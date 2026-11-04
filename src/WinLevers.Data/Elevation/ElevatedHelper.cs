using System.Text;
using WinLevers.Core.Apply;
using WinLevers.Core.Levers;
using WinLevers.Core.Settings;

namespace WinLevers.Data.Elevation;

/// <summary>The administrator side: <c>WinLevers.App.exe --elevated-apply &lt;plan&gt; &lt;sha256&gt;</c>.</summary>
/// <remarks>
/// Makes the changes in an approved plan, writes what became of each, and
/// exits. No window, no journal, no snapshot: those belong to the app that
/// asked, which runs as the signed-in user and stays that way.
///
/// The plan is refused whole, before anything is written, if it holds any op
/// that is not machine-scope or that addresses HKEY_CURRENT_USER. In this
/// process HKCU is whichever account answered the UAC prompt, which need not
/// be the user who asked. The one exception is a user policy (HKCU under
/// Software\Policies or ...\CurrentVersion\Policies), which only an
/// administrator may write: that is written when, and only when, this
/// process runs as the account that wrote the plan, so HKCU is theirs.
/// </remarks>
public static class ElevatedHelper
{
    /// <summary>The helper ran; each op's outcome is in the outcomes file.</summary>
    public const int Ok = 0;

    /// <summary>The plan was refused whole. Nothing was written.</summary>
    public const int Refused = 3;

    /// <summary>The helper is not running as an administrator. Nothing was written.</summary>
    public const int NotElevated = 4;

    /// <summary>The administrator did not approve the list of changes in the helper's own window. Nothing was written.</summary>
    public const int Declined = 5;

    /// <summary>Whether the command line asks for the helper.</summary>
    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Count > 0 && args[0] == ElevatedPlanFile.Flag;

    /// <summary>Runs the helper and returns its exit code.</summary>
    /// <param name="args">The switch, the plan's path and its SHA-256.</param>
    /// <param name="store">The machine's settings.</param>
    /// <param name="isElevated">Whether this process holds administrator rights.</param>
    /// <param name="checks">The operating system's checks: a safe install folder, the plan's owner, and the administrator's own approval of the list.</param>
    public static int Run(IReadOnlyList<string> args, ISettingStore store, bool isElevated, HelperChecks? checks = null)
    {
        if (args.Count != 3)
        {
            return Refused;
        }

        var planPath = Path.GetFullPath(args[1]);

        if (!HelperChecks.IsLocal(planPath))
        {
            return Refused;
        }

        if (!isElevated)
        {
            return Refuse(planPath, NotElevated, "The administrator helper is not running as an administrator.");
        }

        if (checks?.FolderProblem?.Invoke() is { } unsafeFolder)
        {
            return Refuse(planPath, Refused, unsafeFolder);
        }

        if (IsLink(Path.GetDirectoryName(planPath)))
        {
            return Refuse(planPath, Refused, "The folder holding the planned changes is a link to somewhere else.");
        }

        // Held open, sharing reads only, until every check is done: the
        // owner is asked of this handle, so it is the owner of these bytes.
        FileStream plan;

        try
        {
            plan = new FileStream(planPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Refuse(planPath, Refused, exception.Message);
        }

        IReadOnlyList<WriteOp> ops;

        using (plan)
        {
            try
            {
                ops = ElevatedPlanFile.Read(plan, args[2]);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                return Refuse(planPath, Refused, exception.Message);
            }

            if (ops.FirstOrDefault(op => op.Scope != LeverScope.Machine || (op.Address.Store == SettingStore.CurrentUser && !op.Address.IsUserPolicy)) is { } stray)
            {
                return Refuse(planPath, Refused, $"{stray.Address} is not a machine-wide setting, so it is not changed with administrator rights.");
            }

            if (ops.FirstOrDefault(op => op.Address.IsUserPolicy) is { } policy && checks?.FromThisAccount?.Invoke(plan) != true)
            {
                return Refuse(planPath, Refused, $"{policy.Address} is a policy for your own account, and administrator approval came from a different account, whose settings it would change instead. Sign in as an administrator to change it.");
            }
        }

        if (checks?.Confirm is { } confirm && !confirm("WinLevers is about to make these changes with administrator rights:", HelperChecks.Trim(Describe(ops))))
        {
            return Refuse(planPath, Declined, "You did not approve the changes in WinLevers' administrator window, so nothing was written.");
        }

        try
        {
            using var outcomes = ElevatedPlanFile.CreateOutcomes(planPath);

            foreach (var op in ops)
            {
                ElevatedPlanFile.Append(outcomes, OpRunner.Run(store, op));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Refuse(planPath, Refused, $"Could not record the outcome of the changes: {exception.Message}");
        }

        return Ok;
    }

    /// <summary>One line per change, for the administrator's window.</summary>
    public static IReadOnlyList<string> Describe(IReadOnlyList<WriteOp> ops) =>
        [.. ops.Select(op => $"{op.AppDisplayName}: {op.Address} → {(op.NewValue is null ? "removed" : op.NewValue.ToString())}")];

    internal static bool IsLink(string? directory)
    {
        if (string.IsNullOrEmpty(directory))
        {
            return false;
        }

        try
        {
            return new DirectoryInfo(directory).Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    internal static int Refuse(string planPath, int code, string message)
    {
        try
        {
            using var stream = new FileStream(ElevatedPlanFile.ErrorPath(planPath), FileMode.CreateNew, FileAccess.Write);
            stream.Write(Encoding.UTF8.GetBytes(message));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The exit code still says the plan was refused; only the reason is lost.
        }

        return code;
    }
}
