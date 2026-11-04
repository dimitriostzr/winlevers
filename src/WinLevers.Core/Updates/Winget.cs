using System.Text.RegularExpressions;

namespace WinLevers.Core.Updates;

/// <summary>Reads what <c>winget upgrade</c> prints, and what its exit codes mean.</summary>
/// <remarks>
/// winget has no machine-readable output for upgrades, so its table is read
/// the way it is drawn: a header, a rule of dashes, then rows padded into
/// columns. Column starts come from the header's words and are kept only
/// where the rows have a space just before them, which also copes with
/// headers of more than one word in other languages. A row that does not
/// line up, such as a name in a script drawn two columns wide, is read from
/// the right instead: id, versions and source never contain spaces.
/// </remarks>
public static partial class Winget
{
    /// <summary>No package matched.</summary>
    public const int NoApplicationsFound = unchecked((int)0x8A150014);

    /// <summary>No applicable update found.</summary>
    public const int UpdateNotApplicable = unchecked((int)0x8A15002B);

    private const int PackageAgreementsNotAccepted = unchecked((int)0x8A150041);
    private const int NoApplicableInstaller = unchecked((int)0x8A150010);
    private const int BlockedByPolicy = unchecked((int)0x8A15003A);
    private const int UpgradeVersionNotNewer = unchecked((int)0x8A15004F);
    private const int UpgradeVersionUnknown = unchecked((int)0x8A150050);
    private const int PackageAlreadyInstalled = unchecked((int)0x8A150061);
    private const int PackageIsPinned = unchecked((int)0x8A150068);
    private const int PackageInUse = unchecked((int)0x8A150101);
    private const int InstallInProgress = unchecked((int)0x8A150102);
    private const int DiskFull = unchecked((int)0x8A150105);
    private const int InsufficientMemory = unchecked((int)0x8A150106);
    private const int NoNetwork = unchecked((int)0x8A150107);
    private const int ContactSupport = unchecked((int)0x8A150108);
    private const int RebootRequiredToFinish = unchecked((int)0x8A150109);
    private const int RebootRequiredForInstall = unchecked((int)0x8A15010A);
    private const int CancelledByUser = unchecked((int)0x8A15010C);
    private const int InstallAlreadyInstalled = unchecked((int)0x8A15010D);
    private const int InstallBlockedByPolicy = unchecked((int)0x8A15010F);

    /// <summary>The arguments that list upgrades without ever waiting for an answer.</summary>
    public static IReadOnlyList<string> ListArguments { get; } = ["upgrade", "--accept-source-agreements", "--disable-interactivity"];

    /// <summary>The arguments that upgrade one package, silently and only that one.</summary>
    public static IReadOnlyList<string> UpgradeArguments(UpdateJob job) =>
    [
        "upgrade", "--id", job.Id, "--exact", "--source", job.Source ?? "winget",
        "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
    ];

    /// <summary>The upgrades in winget's output, and a note about any it could not version.</summary>
    public static UpdateScan ParseUpgrades(string output)
    {
        // Progress spinners redraw a line with carriage returns; what is left
        // after the last one is what a person would see.
        var lines = output.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(l => l[(l.LastIndexOf('\r') + 1)..].TrimEnd())
            .ToList();

        var updates = new List<PendingUpdate>();
        string? note = null;

        for (var i = 1; i < lines.Count; i++)
        {
            if (!Rule().IsMatch(lines[i]))
            {
                continue;
            }

            var header = lines[i - 1];
            var starts = WordStarts(header);

            if (starts.Count < 4)
            {
                continue;
            }

            // Rows reach the last column; the line that says how many there
            // were does not.
            var rows = lines.Skip(i + 1).TakeWhile(l => l.Length > starts[^1] && !Rule().IsMatch(l)).ToList();

            starts = [.. starts.Where(s => s == 0 || rows.Count == 0 || rows.Count(r => r[s - 1] == ' ') * 10 >= rows.Count * 9)];

            foreach (var row in rows)
            {
                if (Read(row, starts) is { } update)
                {
                    updates.Add(update);
                }
            }

            i += rows.Count;
        }

        if (lines.Select(l => Unknown().Match(l)).FirstOrDefault(m => m.Success) is { } unknown)
        {
            note = $"{unknown.Groups[1].Value} more installed apps have versions winget cannot tell, so they are not listed.";
        }

        return new UpdateScan(updates, null, note);
    }

    /// <summary>What a line of <c>winget upgrade</c>'s output says it is doing, or null if it says nothing new.</summary>
    /// <remarks>
    /// With its output captured, winget prints no progress bar, only a line
    /// as each step starts. The English wording is matched; in other
    /// languages the row stays at "Starting…" until the result.
    /// </remarks>
    public static string? PhaseOf(string line)
    {
        var text = line.Trim();

        return text.StartsWith("Downloading ", StringComparison.Ordinal) ? "Downloading…"
            : text.StartsWith("Successfully verified installer hash", StringComparison.Ordinal) ? "Download checked"
            : text.StartsWith("Starting package install", StringComparison.Ordinal) ? "Installing…"
            : text.StartsWith("Starting package uninstall", StringComparison.Ordinal) ? "Removing the old version…"
            : text.StartsWith("Successfully installed", StringComparison.Ordinal) ? "Installed, finishing…"
            : null;
    }

    /// <summary>What a <c>winget upgrade</c> exit code means for the page.</summary>
    public static UpdateOutcome Describe(string id, int exitCode, string? lastLine = null) => exitCode switch
    {
        0 => new(id, UpdateStatus.Updated, "Updated."),
        RebootRequiredToFinish => new(id, UpdateStatus.RestartNeeded, "Updated. Restart the PC to finish."),
        UpdateNotApplicable or UpgradeVersionNotNewer or PackageAlreadyInstalled or InstallAlreadyInstalled =>
            new(id, UpdateStatus.Skipped, "Already up to date, or no newer version fits this PC."),
        PackageIsPinned => new(id, UpdateStatus.Skipped, "Pinned in winget, so it was left alone."),
        NoApplicationsFound => new(id, UpdateStatus.Skipped, "winget no longer finds it installed."),
        PackageInUse => new(id, UpdateStatus.Failed, "The app is running. Close it and try again."),
        InstallInProgress => new(id, UpdateStatus.Failed, "Another installation is under way. Try again when it finishes."),
        RebootRequiredForInstall => new(id, UpdateStatus.Failed, "Restart the PC, then try again."),
        DiskFull => new(id, UpdateStatus.Failed, "There is not enough disk space."),
        InsufficientMemory => new(id, UpdateStatus.Failed, "There is not enough memory. Close other apps and try again."),
        NoNetwork => new(id, UpdateStatus.Failed, "It needs an internet connection."),
        CancelledByUser => new(id, UpdateStatus.Failed, "The installer was cancelled."),
        BlockedByPolicy or InstallBlockedByPolicy => new(id, UpdateStatus.Failed, "Blocked by your organisation's policy."),
        NoApplicableInstaller => new(id, UpdateStatus.Failed, "None of its installers fits this PC."),
        UpgradeVersionUnknown => new(id, UpdateStatus.Failed, "winget cannot tell which version is installed, so it will not upgrade it."),
        PackageAgreementsNotAccepted => new(id, UpdateStatus.Failed, "Its licence agreement was not accepted."),
        ContactSupport => new(id, UpdateStatus.Failed, "The installer failed and asks you to contact its maker."),
        _ => new(id, UpdateStatus.Failed, lastLine is { Length: > 0 }
            ? $"winget failed (0x{exitCode:X8}): {lastLine}"
            : $"winget failed (0x{exitCode:X8})."),
    };

    private static List<int> WordStarts(string header)
    {
        var starts = new List<int>();

        for (var i = 0; i < header.Length; i++)
        {
            if (header[i] != ' ' && (i == 0 || header[i - 1] == ' '))
            {
                starts.Add(i);
            }
        }

        return starts;
    }

    private static PendingUpdate? Read(string row, IReadOnlyList<int> starts)
    {
        string[] fields;

        if (starts.Count is 4 or 5 && starts.Skip(1).All(s => s < row.Length && row[s - 1] == ' '))
        {
            fields = [.. starts.Select((s, k) => (k + 1 < starts.Count ? row[s..starts[k + 1]] : row[s..]).Trim())];
        }
        else
        {
            fields = FromTheRight(row);
        }

        if (fields.Length < 4 || fields[1].Contains(' ', StringComparison.Ordinal))
        {
            return null;
        }

        var source = fields.Length > 4 && fields[4].Length > 0 ? fields[4] : "winget";

        return new PendingUpdate(
            string.Equals(source, "msstore", StringComparison.OrdinalIgnoreCase) ? UpdateKind.Store : UpdateKind.App,
            fields[1],
            fields[0],
            fields[2],
            fields[3],
            source);
    }

    // Name may hold spaces; the rest do not, except a version shown as a
    // range, such as "< 120.0".
    private static string[] FromTheRight(string row)
    {
        var tokens = row.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

        if (tokens.Count < 5)
        {
            return [];
        }

        var source = tokens[^1];
        var available = tokens[^2];
        var at = tokens.Count - 3;
        var installed = tokens[at];

        if (at > 1 && tokens[at - 1] is "<" or ">")
        {
            installed = tokens[at - 1] + " " + installed;
            at--;
        }

        var id = tokens[at - 1];
        var name = string.Join(' ', tokens.Take(at - 1));

        return name.Length == 0 ? [] : [name, id, installed, available, source];
    }

    [GeneratedRegex(@"^-{10,}$")]
    private static partial Regex Rule();

    [GeneratedRegex(@"^(\d+) package\(s\) have version numbers that cannot be determined")]
    private static partial Regex Unknown();
}
