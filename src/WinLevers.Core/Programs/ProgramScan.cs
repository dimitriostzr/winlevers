using System.Globalization;
using WinLevers.Core.Inventory;
using WinLevers.Core.Registry;

namespace WinLevers.Core.Programs;

/// <summary>Reads desktop programs from the three Uninstall registries, by the rules Settings' app list follows.</summary>
/// <remarks>
/// An entry is listed when it has a name and a way to remove it, and is not a
/// system component, an update to another entry, or a hotfix: the same
/// entries Programs and Features shows.
/// </remarks>
public static class ProgramScan
{
    private static readonly string[] UpdateTypes = ["Update", "Hotfix", "Security Update", "Update Rollup", "ServicePack"];

    /// <summary>Every listed desktop program.</summary>
    public static IReadOnlyList<InstalledProgram> Read(IRegistry registry)
    {
        var programs = new List<InstalledProgram>();

        foreach (var root in new[] { ProgramKey.Root.Machine64, ProgramKey.Root.Machine32, ProgramKey.Root.User })
        {
            var (hive, path) = Where(root);
            IReadOnlyList<string> names;

            try
            {
                names = registry.GetSubKeyNames(hive, path);
            }
            catch (RegistryAccessDeniedException)
            {
                continue;
            }

            foreach (var name in names)
            {
                if (ReadOne(registry, root, name) is { } program)
                {
                    programs.Add(program);
                }
            }
        }

        return programs;
    }

    /// <summary>One entry, read afresh, or null when it is gone or is not one Settings would list.</summary>
    public static InstalledProgram? ReadOne(IRegistry registry, ProgramKey.Root root, string keyName)
    {
        var (hive, path) = Where(root);
        var key = $@"{path}\{keyName}";

        try
        {
            if (!registry.KeyExists(hive, key))
            {
                return null;
            }

            string? Text(string value) => registry.GetValue(hive, key, value)?.AsString()?.Trim() is { Length: > 0 } text ? text : null;
            long? Number(string value) => registry.GetValue(hive, key, value)?.AsInteger();

            var name = Text("DisplayName");

            if (name is null
                || Number("SystemComponent") == 1
                || Text("ParentKeyName") is not null
                || (Text("ReleaseType") is { } release && UpdateTypes.Contains(release, StringComparer.OrdinalIgnoreCase)))
            {
                return null;
            }

            var msi = Number("WindowsInstaller") == 1 && Guid.TryParse(keyName, out _) && keyName.StartsWith('{') ? keyName : null;
            var uninstall = Text("UninstallString");
            var quiet = Text("QuietUninstallString");

            if (msi is null && uninstall is null && quiet is null)
            {
                return null;
            }

            return new InstalledProgram(ProgramKey.Desktop(root, keyName), name, ProgramSource.Desktop)
            {
                Publisher = Text("Publisher"),
                Version = Text("DisplayVersion"),
                InstalledOn = Date(Text("InstallDate")),
                SizeBytes = Number("EstimatedSize") is > 0 and var kb ? kb * 1024 : null,
                Location = Text("InstallLocation")?.Trim('"').TrimEnd('\\'),
                ForAllUsers = root != ProgramKey.Root.User,
                UninstallCommand = uninstall,
                QuietUninstallCommand = quiet,
                MsiProductCode = msi,
                NoRemove = Number("NoRemove") == 1,
            };
        }
        catch (RegistryAccessDeniedException)
        {
            return null;
        }
    }

    /// <summary>Whether the entry is still registered.</summary>
    public static bool Exists(IRegistry registry, ProgramKey.Root root, string keyName)
    {
        var (hive, path) = Where(root);

        try
        {
            return registry.KeyExists(hive, $@"{path}\{keyName}");
        }
        catch (RegistryAccessDeniedException)
        {
            return true;
        }
    }

    private static (RegistryHive Hive, string Path) Where(ProgramKey.Root root) => root switch
    {
        ProgramKey.Root.Machine64 => (RegistryHive.LocalMachine, UninstallScan.MachineRoot),
        ProgramKey.Root.Machine32 => (RegistryHive.LocalMachine, UninstallScan.MachineRoot32),
        _ => (RegistryHive.CurrentUser, UninstallScan.UserRoot),
    };

    // Installers write yyyyMMdd; a few write other things, which are ignored.
    private static DateOnly? Date(string? text) =>
        text is { Length: 8 } && DateOnly.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
