using System.ComponentModel;
using System.Runtime.InteropServices;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Windows.Services;

/// <summary>Services' start types: read from the registry, changed through the Service Control Manager.</summary>
/// <remarks>
/// Read from the service's registry key, which any user can read and which the
/// Service Control Manager updates as it applies a change, so a read-back sees
/// the change at once. Written only through <c>ChangeServiceConfig</c>: writing
/// the registry value directly would leave the Service Control Manager acting
/// on its old copy until the next boot, while the read-back reported success.
/// </remarks>
public sealed partial class WindowsServices : IServiceStore
{
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services";

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryConfig = 0x0001;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint ServiceNoChange = 0xFFFFFFFF;
    private const uint ServiceConfigDelayedAutoStartInfo = 3;

    private readonly IRegistry _registry;

    /// <summary>Creates the store over the registry it reads start types from.</summary>
    public WindowsServices(IRegistry registry) => _registry = registry;

    /// <inheritdoc/>
    public string? GetStartType(string serviceName)
    {
        var key = KeyOf(serviceName);

        if (_registry.GetValue(RegistryHive.LocalMachine, key, "Start")?.AsInteger() is not { } start)
        {
            return null;
        }

        var delayed = _registry.GetValue(RegistryHive.LocalMachine, key, "DelayedAutostart")?.AsInteger() == 1;

        return start switch
        {
            0 => ServiceStartTypes.Boot,
            1 => ServiceStartTypes.System,
            2 => delayed ? ServiceStartTypes.AutomaticDelayed : ServiceStartTypes.Automatic,
            3 => ServiceStartTypes.Manual,
            4 => ServiceStartTypes.Disabled,
            _ => throw new SettingAccessException($"Service {serviceName} has a start type WinLevers does not recognise ({start})."),
        };
    }

    /// <inheritdoc/>
    public void SetStartType(string serviceName, string startType)
    {
        KeyOf(serviceName);

        uint code = startType switch
        {
            ServiceStartTypes.Boot => 0,
            ServiceStartTypes.System => 1,
            ServiceStartTypes.Automatic or ServiceStartTypes.AutomaticDelayed => 2,
            ServiceStartTypes.Manual => 3,
            ServiceStartTypes.Disabled => 4,
            _ => throw new SettingAccessException($"\"{startType}\" is not a service start type."),
        };

        var manager = OpenSCManagerW(null, null, ScManagerConnect);

        if (manager == IntPtr.Zero)
        {
            throw Failure(serviceName);
        }

        try
        {
            var service = OpenServiceW(manager, serviceName, ServiceQueryConfig | ServiceChangeConfig);

            if (service == IntPtr.Zero)
            {
                throw Failure(serviceName);
            }

            try
            {
                if (!ChangeServiceConfigW(service, ServiceNoChange, code, ServiceNoChange,
                        null, null, IntPtr.Zero, null, null, null, null))
                {
                    throw Failure(serviceName);
                }

                // The delayed flag only means something for automatic start,
                // and is left as it was otherwise, so that putting a service
                // back to "automatic, delayed" restores both halves.
                if (code == 2)
                {
                    var info = new DelayedAutoStartInfo
                    {
                        DelayedAutostart = startType == ServiceStartTypes.AutomaticDelayed ? 1 : 0,
                    };

                    if (!ChangeServiceConfig2W(service, ServiceConfigDelayedAutoStartInfo, ref info))
                    {
                        throw Failure(serviceName);
                    }
                }
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    // A name with a backslash would address some other key under Services,
    // or above it, rather than a service.
    private static string KeyOf(string serviceName) =>
        string.IsNullOrWhiteSpace(serviceName) || serviceName.Contains('\\')
            ? throw new SettingAccessException($"\"{serviceName}\" is not a service name.")
            : $@"{ServicesKey}\{serviceName}";

    private static SettingAccessException Failure(string serviceName)
    {
        var error = new Win32Exception(Marshal.GetLastPInvokeError());
        return new SettingAccessException($"Could not change service {serviceName}: {error.Message}", error);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DelayedAutoStartInfo
    {
        public int DelayedAutostart;
    }

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenServiceW(IntPtr manager, string serviceName, uint desiredAccess);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfigW(
        IntPtr service,
        uint serviceType,
        uint startType,
        uint errorControl,
        string? binaryPathName,
        string? loadOrderGroup,
        IntPtr tagId,
        string? dependencies,
        string? serviceStartName,
        string? password,
        string? displayName);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeServiceConfig2W(IntPtr service, uint infoLevel, ref DelayedAutoStartInfo info);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseServiceHandle(IntPtr handle);
}
