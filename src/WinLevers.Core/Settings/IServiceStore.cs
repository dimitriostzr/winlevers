namespace WinLevers.Core.Settings;

/// <summary>Reads and changes services' start types.</summary>
/// <remarks>
/// Only the start type, never whether the service is running now. Changing
/// the start type is what decides the next boot, and it is the part that can
/// be put back exactly; stopping a running service is not undone by starting
/// it again. Failures surface as <see cref="SettingAccessException"/>.
/// </remarks>
public interface IServiceStore
{
    /// <summary>A service's start type, one of <see cref="ServiceStartTypes"/>, null if not installed.</summary>
    /// <param name="serviceName">The service's key name, not its display name.</param>
    string? GetStartType(string serviceName);

    /// <summary>Sets a service's start type.</summary>
    /// <param name="serviceName">The service's key name.</param>
    /// <param name="startType">One of <see cref="ServiceStartTypes"/>.</param>
    void SetStartType(string serviceName, string startType);
}
