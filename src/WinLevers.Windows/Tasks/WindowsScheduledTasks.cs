using System.Runtime.InteropServices;
using WinLevers.Core.Settings;

namespace WinLevers.Windows.Tasks;

/// <summary>Scheduled tasks' enabled state, through the Task Scheduler 2.0 COM API.</summary>
/// <remarks>
/// Late-bound through <c>Schedule.Service</c> rather than through an interop
/// assembly: four members are used, and the type library would bring hundreds.
/// Only <c>IRegisteredTask.Enabled</c> is ever written, the same switch Task
/// Scheduler's own Disable and Enable commands flip.
/// </remarks>
public sealed class WindowsScheduledTasks : IScheduledTaskStore
{
    /// <inheritdoc/>
    public bool? IsEnabled(string taskPath)
    {
        try
        {
            var task = Find(taskPath);
            return task is null ? null : (bool)task.Enabled;
        }
        catch (Exception exception) when (IsAccessFailure(exception))
        {
            throw new SettingAccessException($"Could not read scheduled task {taskPath}: {exception.Message}", exception);
        }
    }

    /// <inheritdoc/>
    public void SetEnabled(string taskPath, bool enabled)
    {
        try
        {
            var task = Find(taskPath)
                       ?? throw new SettingAccessException($"There is no scheduled task {taskPath}.");

            task.Enabled = enabled;
        }
        catch (Exception exception) when (IsAccessFailure(exception))
        {
            throw new SettingAccessException($"Could not change scheduled task {taskPath}: {exception.Message}", exception);
        }
    }

    // The task, or null if it does not exist. A missing folder is a missing
    // task, not a failure: a task removed by an uninstaller since the scan
    // reads as absent, like a deleted registry value.
    private static dynamic? Find(string taskPath)
    {
        var type = Type.GetTypeFromProgID("Schedule.Service")
                   ?? throw new SettingAccessException("Task Scheduler is not available on this machine.");

        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();

        var split = taskPath.LastIndexOf('\\');
        var folderPath = split <= 0 ? @"\" : taskPath[..split];
        var name = taskPath[(split + 1)..];

        try
        {
            dynamic folder = service.GetFolder(folderPath);
            return folder.GetTask(name);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static bool IsAccessFailure(Exception exception) =>
        exception is COMException or UnauthorizedAccessException or InvalidCastException;
}
