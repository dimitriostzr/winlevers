namespace WinLevers.Core.Startup;

/// <summary>One file in a Startup folder.</summary>
/// <param name="AllUsers">Whether it is in the folder for everyone rather than the user's own.</param>
/// <param name="FileName">The file's name, which is also its StartupApproved value name.</param>
/// <param name="Path">The file itself.</param>
/// <param name="Command">What it runs: a shortcut's target and arguments, or the file.</param>
/// <param name="CreatedUtc">When the file was put there.</param>
public sealed record StartupFile(bool AllUsers, string FileName, string Path, string Command, DateTimeOffset? CreatedUtc);

/// <summary>The files in the user's and everyone's Startup folders.</summary>
public interface IStartupFolders
{
    /// <summary>Every file in both folders. Unreadable folders contribute nothing.</summary>
    IReadOnlyList<StartupFile> List();
}

/// <summary>One scheduled task, as Task Scheduler describes it.</summary>
/// <param name="Path">Its full path, such as <c>\Microsoft\Windows\Defrag\ScheduledDefrag</c>.</param>
/// <param name="Enabled">Whether it is enabled.</param>
/// <param name="Author">Who registered it, as the task says.</param>
/// <param name="Description">What it says it does.</param>
/// <param name="RegisteredUtc">When it was registered, as the task says.</param>
/// <param name="Commands">What its actions run: programs with arguments, or COM handlers.</param>
/// <param name="Trigger">When it runs, in a few words.</param>
/// <param name="RunAs">The account it runs as.</param>
public sealed record TaskInfo(
    string Path,
    bool Enabled,
    string? Author,
    string? Description,
    DateTimeOffset? RegisteredUtc,
    IReadOnlyList<string> Commands,
    string? Trigger,
    string? RunAs);

/// <summary>Every scheduled task this user can see.</summary>
public interface ITaskInventory
{
    /// <summary>The tasks, and how many folders could not be read.</summary>
    (IReadOnlyList<TaskInfo> Tasks, int UnreadableFolders) List();
}

/// <summary>Reads a file's signature, version information and creation time.</summary>
public interface IFileInspector
{
    /// <summary>What can be learned about one file. Never throws.</summary>
    FileFacts Inspect(string path);
}
