namespace WinLevers.Core.Settings;

/// <summary>An in-memory <see cref="IServiceStore"/> for tests.</summary>
/// <remarks>Case-insensitive on service names, because the Service Control Manager is.</remarks>
public sealed class InMemoryServices : IServiceStore
{
    private readonly Dictionary<string, string> _services = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _locked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registers a service with a start type.</summary>
    public void Add(string serviceName, string startType) => _services[serviceName] = startType;

    /// <summary>Makes a service refuse changes, as a protected service would.</summary>
    public void Lock(string serviceName) => _locked.Add(serviceName);

    /// <inheritdoc/>
    public string? GetStartType(string serviceName) =>
        _services.TryGetValue(serviceName, out var startType) ? startType : null;

    /// <inheritdoc/>
    public void SetStartType(string serviceName, string startType)
    {
        if (!_services.ContainsKey(serviceName))
        {
            throw new SettingAccessException($"There is no service {serviceName}.");
        }

        if (_locked.Contains(serviceName))
        {
            throw new SettingAccessException($"Access denied to service {serviceName}.");
        }

        _services[serviceName] = startType;
    }
}
