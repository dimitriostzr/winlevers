using WinLevers.Core.Apply;
using WinLevers.Core.EnvVars;
using WinLevers.Core.EnvVars.Analysis;
using WinLevers.Core.Registry;
using WinLevers.Presentation.Apply;

namespace WinLevers.Presentation.EnvVars;

/// <summary>What became of a save.</summary>
/// <param name="Batch">The batch that ran, or null if nothing was written.</param>
/// <param name="Problem">Why nothing was written, or null when the batch ran.</param>
public sealed record EnvironmentSaveResult(BatchResult? Batch, string? Problem)
{
    /// <summary>Programs that are already open keep the environment they started with.</summary>
    public const string OpenProgramsNote =
        "Programs started from now on see the change. Terminals and programs that are already open " +
        "keep their old values until you close and reopen them.";

    /// <summary>Whether every change landed.</summary>
    public bool Succeeded => Batch is { FailCount: 0 };

    /// <summary>Whether some changes landed and some did not.</summary>
    public bool PartlyApplied => Batch is { OkCount: > 0, FailCount: > 0 };
}

/// <summary>Reads, checks and saves environment variables for the Environment pages.</summary>
/// <remarks>
/// Saving goes through <see cref="ApplyService"/> like every other change, so a
/// save is snapshotted, journaled and undoable from History. What this adds is
/// the check EnvPath always made: every variable is re-read before anything is
/// written, and a save is refused whole if any of them changed since the user
/// started editing. Refusing up front matters most for machine variables,
/// which would otherwise reach the administrator prompt first.
/// </remarks>
public sealed class EnvironmentService
{
    private readonly EnvironmentReader _reader;
    private readonly ApplyService _apply;

    /// <summary>Creates the service.</summary>
    /// <param name="reader">Where the variables are read from.</param>
    /// <param name="fileSystem">For the PATH health check.</param>
    /// <param name="apply">The one route from a plan to the machine.</param>
    public EnvironmentService(EnvironmentReader reader, IFileSystem fileSystem, ApplyService apply)
    {
        _reader = reader;
        FileSystem = fileSystem;
        _apply = apply;
    }

    /// <summary>The file system the health check looks folders up in.</summary>
    public IFileSystem FileSystem { get; }

    /// <summary>Every variable as it is now.</summary>
    /// <exception cref="RegistryAccessDeniedException">The environment could not be read.</exception>
    public EnvironmentState Capture() => _reader.Capture();

    /// <summary>Reads every variable and checks PATH.</summary>
    /// <exception cref="RegistryAccessDeniedException">The environment could not be read.</exception>
    public PathAnalysis Load() => new PathAnalyzer(FileSystem).Analyze(_reader.Capture());

    /// <summary>Checks a plan against the machine as it is now, and saves it if nothing moved.</summary>
    public EnvironmentSaveResult Save(ChangePlan plan)
    {
        if (plan.IsEmpty)
        {
            return new EnvironmentSaveResult(null, "There was nothing to change.");
        }

        BatchPlan batch;

        try
        {
            var now = _reader.Capture();

            foreach (var change in plan.Changes)
            {
                ChangeVerifier.EnsureUnchanged(now.Get(change.Scope), change);
            }

            batch = EnvironmentPlanner.Plan(plan);
        }
        catch (EnvironmentConflictException exception)
        {
            return new EnvironmentSaveResult(null, exception.Message);
        }
        catch (ArgumentException exception)
        {
            return new EnvironmentSaveResult(null, exception.Message);
        }
        catch (RegistryAccessDeniedException exception)
        {
            return new EnvironmentSaveResult(null, $"The variables could not be read again before saving, so nothing was changed: {exception.Message}");
        }

        return new EnvironmentSaveResult(_apply.Apply(batch), null);
    }
}
