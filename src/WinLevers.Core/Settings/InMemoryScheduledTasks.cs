namespace WinLevers.Core.Settings;

/// <summary>An in-memory <see cref="IScheduledTaskStore"/> for tests.</summary>
/// <remarks>Case-insensitive on task paths, because Task Scheduler is.</remarks>
public sealed class InMemoryScheduledTasks : IScheduledTaskStore
{
    private readonly Dictionary<string, bool> _tasks = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _locked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registers a task in the given state.</summary>
    public void Add(string taskPath, bool enabled) => _tasks[taskPath] = enabled;

    /// <summary>Makes a task refuse changes, as one owned by another account would.</summary>
    public void Lock(string taskPath) => _locked.Add(taskPath);

    /// <inheritdoc/>
    public bool? IsEnabled(string taskPath) =>
        _tasks.TryGetValue(taskPath, out var enabled) ? enabled : null;

    /// <inheritdoc/>
    public void SetEnabled(string taskPath, bool enabled)
    {
        if (!_tasks.ContainsKey(taskPath))
        {
            throw new SettingAccessException($"There is no scheduled task {taskPath}.");
        }

        if (_locked.Contains(taskPath))
        {
            throw new SettingAccessException($"Access denied to scheduled task {taskPath}.");
        }

        _tasks[taskPath] = enabled;
    }
}
