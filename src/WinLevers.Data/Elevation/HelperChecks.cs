namespace WinLevers.Data.Elevation;

/// <summary>What an administrator helper checks with the operating system before it does anything.</summary>
/// <remarks>
/// Windows-specific checks that this project, which builds for any platform,
/// cannot make itself; the app supplies them. A helper given none (as in
/// tests) skips them, which only the tests should ever do.
/// </remarks>
public sealed class HelperChecks
{
    /// <summary>At most this many lines in the confirmation; the rest are counted.</summary>
    public const int MaxLines = 24;

    /// <summary>Why the app's own folder cannot be trusted to run as an administrator, or null when it can.</summary>
    /// <remarks>
    /// The helper is the app's own exe and DLLs. If someone other than the
    /// approving account (and Windows itself) can replace them, approving the
    /// prompt would run their code with administrator rights.
    /// </remarks>
    public Func<string?>? FolderProblem { get; init; }

    /// <summary>Whether the open plan file is owned by the account this process runs as.</summary>
    /// <remarks>Asked of the handle the plan was read from, so the answer is about those bytes and no other file.</remarks>
    public Func<FileStream, bool>? FromThisAccount { get; init; }

    /// <summary>Shows what is about to be done in a window of the administrator's own, and says whether it was approved there.</summary>
    /// <remarks>
    /// The UAC prompt names the program, not what it will do. This window
    /// lists the changes, and runs elevated, so a program running as an
    /// ordinary user cannot click it on the user's behalf.
    /// </remarks>
    public Func<string, IReadOnlyList<string>, bool>? Confirm { get; init; }

    /// <summary>Whether a path is on a local drive: not a network share, not a device path.</summary>
    /// <remarks>
    /// A plan on a share would make the administrator's process connect to
    /// that server, and hand it the administrator's credentials to try.
    /// </remarks>
    public static bool IsLocal(string fullPath) =>
        Path.IsPathFullyQualified(fullPath)
        && !fullPath.StartsWith(@"\\", StringComparison.Ordinal)
        && !fullPath.StartsWith("//", StringComparison.Ordinal);

    /// <summary>The lines for the confirmation, trimmed to <see cref="MaxLines"/>.</summary>
    public static IReadOnlyList<string> Trim(IReadOnlyList<string> lines) =>
        lines.Count <= MaxLines ? lines : [.. lines.Take(MaxLines - 1), $"… and {lines.Count - (MaxLines - 1)} more"];
}
