using System.Globalization;
using System.Runtime.InteropServices;
using WinLevers.Core.Startup;

namespace WinLevers.Windows.Startup;

/// <summary>Every scheduled task this user can see, through the Task Scheduler 2.0 COM API.</summary>
/// <remarks>
/// Late-bound like <see cref="Tasks.WindowsScheduledTasks"/>. Hidden tasks are
/// included: hiding a task from the Task Scheduler window is not a reason to
/// hide it from an audit. Folders this user may not open are counted rather
/// than failing the walk.
/// </remarks>
public sealed class WindowsTaskInventory : ITaskInventory
{
    private const int TaskEnumHidden = 1;
    private const int ExecAction = 0;
    private const int ComHandlerAction = 5;

    /// <inheritdoc/>
    public (IReadOnlyList<TaskInfo> Tasks, int UnreadableFolders) List()
    {
        var tasks = new List<TaskInfo>();
        var unreadable = 0;

        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");

            if (type is null)
            {
                return ([], 0);
            }

            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            Walk(service.GetFolder(@"\"), tasks, ref unreadable);
        }
        catch (Exception exception) when (IsComFailure(exception))
        {
            unreadable++;
        }

        return (tasks, unreadable);
    }

    private static void Walk(dynamic folder, List<TaskInfo> tasks, ref int unreadable)
    {
        try
        {
            foreach (var task in folder.GetTasks(TaskEnumHidden))
            {
                if (Describe(task) is TaskInfo info)
                {
                    tasks.Add(info);
                }
            }
        }
        catch (Exception exception) when (IsComFailure(exception))
        {
            unreadable++;
        }

        List<dynamic> children = [];

        try
        {
            foreach (var child in folder.GetFolders(0))
            {
                children.Add(child);
            }
        }
        catch (Exception exception) when (IsComFailure(exception))
        {
            unreadable++;
        }

        foreach (var child in children)
        {
            Walk(child, tasks, ref unreadable);
        }
    }

    private static TaskInfo? Describe(dynamic task)
    {
        string path;
        bool enabled;

        try
        {
            path = task.Path;
            enabled = task.Enabled;
        }
        catch (Exception exception) when (IsComFailure(exception))
        {
            return null;
        }

        string? author = null, description = null, trigger = null, runAs = null;
        DateTimeOffset? registered = null;
        var commands = new List<string>();

        // The definition can be refused for a task another account owns; the
        // task is still listed, with what could be read.
        try
        {
            var definition = task.Definition;
            var info = definition.RegistrationInfo;

            author = Text((string?)info.Author);
            description = Text((string?)info.Description);
            registered = Date((string?)info.Date);

            foreach (var action in definition.Actions)
            {
                switch ((int)action.Type)
                {
                    case ExecAction:
                        string program = action.Path ?? string.Empty;
                        string arguments = action.Arguments ?? string.Empty;
                        var quoted = program.Contains(' ') && !program.StartsWith('"') ? $"\"{program}\"" : program;
                        commands.Add(arguments.Length == 0 ? quoted : $"{quoted} {arguments}");
                        break;
                    case ComHandlerAction:
                        commands.Add($"COM handler {action.ClassId}");
                        break;
                    default:
                        commands.Add("(an action Windows no longer runs)");
                        break;
                }
            }

            var triggers = new List<string>();

            foreach (var t in definition.Triggers)
            {
                var word = TriggerName((int)t.Type);

                if (!triggers.Contains(word))
                {
                    triggers.Add(word);
                }
            }

            trigger = triggers.Count == 0 ? "Only when started by hand" : string.Join(", ", triggers);

            var principal = definition.Principal;
            runAs = Text((string?)principal.UserId) ?? Text((string?)principal.GroupId);
        }
        catch (Exception exception) when (IsComFailure(exception))
        {
            // Listed with its path and state only.
        }

        return new TaskInfo(path, enabled, author, description, registered, commands, trigger, runAs);
    }

    private static string TriggerName(int type) => type switch
    {
        0 => "On an event",
        1 => "At a set time",
        2 => "Daily",
        3 => "Weekly",
        4 => "Monthly",
        5 => "Monthly",
        6 => "When idle",
        7 => "When registered",
        8 => "At boot",
        9 => "At sign-in",
        11 => "On lock, unlock or connect",
        12 => "Custom",
        _ => "Other",
    };

    private static string? Text(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : IndirectStrings.Resolve(value);

    private static DateTimeOffset? Date(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var date) ? date.ToUniversalTime() : null;

    private static bool IsComFailure(Exception exception) =>
        exception is COMException or UnauthorizedAccessException or InvalidCastException or FileNotFoundException
            or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;
}
