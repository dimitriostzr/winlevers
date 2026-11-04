namespace WinLevers.Core.Settings;

/// <summary>Reads and changes whether scheduled tasks are enabled.</summary>
/// <remarks>
/// Only the enabled state. Disabling is the change Task Scheduler itself
/// offers and undoes cleanly; deleting a task or editing its actions is not,
/// and WinLevers does neither. Failures surface as <see cref="SettingAccessException"/>.
/// </remarks>
public interface IScheduledTaskStore
{
    /// <summary>Whether a task is enabled, null if there is no such task.</summary>
    /// <param name="taskPath">The task's full path, starting with a backslash.</param>
    bool? IsEnabled(string taskPath);

    /// <summary>Enables or disables a task.</summary>
    void SetEnabled(string taskPath, bool enabled);
}
