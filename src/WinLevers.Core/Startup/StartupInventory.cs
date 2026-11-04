using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Startup;

/// <summary>Everything one read of the machine found, and what it could not read.</summary>
/// <param name="Items">Every item, in kind order and then by name.</param>
/// <param name="Problems">Places that could not be read, in plain words.</param>
public sealed record StartupScan(IReadOnlyList<StartupItem> Items, IReadOnlyList<string> Problems)
{
    /// <summary>A scan that found nothing.</summary>
    public static StartupScan Empty { get; } = new([], []);
}

/// <summary>Reads every place Windows starts things from, and how each one is switched off.</summary>
/// <remarks>
/// Only reads. Each item carries the one setting that disables it the way
/// Windows' own tools do, so a disable is reversible and runs through the
/// ordinary apply pipeline: Run entries and Startup folder files through
/// StartupApproved, as Task Manager does; tasks through their enabled flag;
/// services through their start type; shell extensions through Explorer's
/// Blocked list. Nothing is ever deleted.
/// </remarks>
public sealed class StartupInventory
{
    private const string CurrentVersion = @"Software\Microsoft\Windows\CurrentVersion";
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services";

    /// <summary>Explorer's list of shell extensions it must not load.</summary>
    public const string BlockedKey = CurrentVersion + @"\Shell Extensions\Blocked";

    // Where a context menu handler can be registered, and what to call each.
    private static readonly (string Class, string Label)[] ContextMenuClasses =
    [
        ("*", "files"),
        ("AllFilesystemObjects", "files and folders"),
        ("Directory", "folders"),
        (@"Directory\Background", "folder backgrounds"),
        ("Folder", "folders"),
        ("Drive", "drives"),
    ];

    private readonly IRegistry _registry;
    private readonly IStartupFolders _folders;
    private readonly ITaskInventory _tasks;
    private readonly IFileInspector _files;
    private readonly IReadOnlyDictionary<string, string> _variables;
    private readonly Func<string, string> _resolveText;
    private readonly TimeProvider _clock;

    /// <summary>Creates the inventory over the machine's parts.</summary>
    /// <param name="registry">Run keys, services, shell extensions and their switches.</param>
    /// <param name="folders">The Startup folders.</param>
    /// <param name="tasks">Task Scheduler.</param>
    /// <param name="files">Signatures and version information.</param>
    /// <param name="variables">What %VARIABLES% in commands expand to.</param>
    /// <param name="resolveText">Turns an indirect string such as <c>@%SystemRoot%\x.dll,-101</c> into text.</param>
    /// <param name="clock">The time a disable is stamped with, for tests.</param>
    public StartupInventory(
        IRegistry registry,
        IStartupFolders folders,
        ITaskInventory tasks,
        IFileInspector files,
        IReadOnlyDictionary<string, string> variables,
        Func<string, string>? resolveText = null,
        TimeProvider? clock = null)
    {
        _registry = registry;
        _folders = folders;
        _tasks = tasks;
        _files = files;
        _variables = variables;
        _resolveText = resolveText ?? (text => text);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Reads everything. Slow: it checks the signature of every file found.</summary>
    public StartupScan Read()
    {
        var items = new List<StartupItem>();
        var problems = new List<string>();

        Collect(items, problems, "Run keys", RunEntries);
        Collect(items, problems, "Startup folders", FolderEntries);
        Collect(items, problems, "Scheduled tasks", () => TaskEntries(problems));
        Collect(items, problems, "Services", () => ServiceEntries(problems));
        Collect(items, problems, "Shell extensions", ShellExtensionEntries);

        // One look per file: a few hundred services share a handful of hosts.
        var facts = new Dictionary<string, FileFacts>(StringComparer.OrdinalIgnoreCase);

        var enriched = items
            .Select(item => item.ImagePath is { } path
                ? item with { File = facts.TryGetValue(path, out var known) ? known : facts[path] = _files.Inspect(path) }
                : item)
            .OrderBy(item => item.Kind)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new StartupScan(enriched, problems);
    }

    private static void Collect(List<StartupItem> items, List<string> problems, string what, Func<IEnumerable<StartupItem>> read)
    {
        try
        {
            items.AddRange(read());
        }
        catch (RegistryAccessDeniedException exception)
        {
            problems.Add($"{what}: {exception.Message}");
        }
    }

    private IEnumerable<StartupItem> RunEntries()
    {
        (RegistryHive Hive, string Key, string? Approval, string Label)[] places =
        [
            (RegistryHive.CurrentUser, CurrentVersion + @"\Run", StartupApproved.Run, "Run key, your account"),
            (RegistryHive.CurrentUser, CurrentVersion + @"\RunOnce", null, "RunOnce key, your account"),
            (RegistryHive.LocalMachine, CurrentVersion + @"\Run", StartupApproved.Run, "Run key, every account"),
            (RegistryHive.LocalMachine, CurrentVersion + @"\RunOnce", null, "RunOnce key, every account"),
            (RegistryHive.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", StartupApproved.Run32, "Run key (32-bit), every account"),
            (RegistryHive.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce", null, "RunOnce key (32-bit), every account"),
        ];

        foreach (var (hive, key, approval, label) in places)
        {
            foreach (var name in _registry.GetValueNames(hive, key))
            {
                if (name.Length == 0 || _registry.GetValue(hive, key, name)?.AsString() is not { } command)
                {
                    continue;
                }

                var id = $"run:{(hive == RegistryHive.CurrentUser ? "hkcu" : "hklm")}:{key}:{name}".ToLowerInvariant();
                var image = StartupCommand.ImageOf(command, _variables);

                if (approval is null)
                {
                    yield return new StartupItem(id, StartupKind.RunKey, name, label, command, image, StartupState.Enabled, null)
                    {
                        Trigger = "Once, at the next sign-in",
                        NoSwitchReason = "Runs once and then removes itself; Windows has no switch for it.",
                    };

                    continue;
                }

                yield return Approved(id, StartupKind.RunKey, name, label, command, image, hive, approval, name, "At sign-in");
            }
        }
    }

    private IEnumerable<StartupItem> FolderEntries()
    {
        foreach (var file in _folders.List())
        {
            var hive = file.AllUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            var label = file.AllUsers ? "Startup folder, every account" : "Startup folder, your account";
            var id = $"folder:{(file.AllUsers ? "all" : "user")}:{file.FileName}".ToLowerInvariant();
            var name = Path.GetFileNameWithoutExtension(file.FileName);

            yield return Approved(id, StartupKind.StartupFolder, name, label, file.Command,
                    StartupCommand.ImageOf(file.Command, _variables), hive, StartupApproved.StartupFolder, file.FileName, "At sign-in")
                with
                {
                    RegisteredUtc = file.CreatedUtc,
                };
        }
    }

    private StartupItem Approved(
        string id, StartupKind kind, string name, string label, string command, string? image,
        RegistryHive hive, string approvalKey, string valueName, string trigger)
    {
        var current = _registry.GetValue(hive, approvalKey, valueName);
        var address = SettingAddress.Registry(hive, approvalKey, valueName);
        var scope = hive == RegistryHive.CurrentUser ? LeverScope.User : LeverScope.Machine;

        return new StartupItem(
            id, kind, name, label, command, image,
            StartupApproved.IsDisabled(current) ? StartupState.Disabled : StartupState.Enabled,
            new StartupSwitch(address, scope, StartupApproved.Disabled(_clock.GetUtcNow()), StartupApproved.Enabled, current))
        {
            Trigger = trigger,
        };
    }

    private IEnumerable<StartupItem> TaskEntries(List<string> problems)
    {
        var (tasks, unreadable) = _tasks.List();

        if (unreadable > 0)
        {
            problems.Add($"Scheduled tasks: {unreadable} task folder{(unreadable == 1 ? "" : "s")} could not be read without administrator rights.");
        }

        foreach (var task in tasks)
        {
            var split = task.Path.LastIndexOf('\\');
            var name = task.Path[(split + 1)..];
            var folder = split <= 0 ? @"\" : task.Path[..split];
            var command = task.Commands.Count > 0 ? string.Join("  ·  ", task.Commands) : "(no action)";
            var image = task.Commands.Count == 0 ? null
                : ComHandler(task.Commands[0]) is { } handler ? ServerOf(handler)
                : StartupCommand.ImageOf(task.Commands[0], _variables);
            var current = RegistryValue.DWord(task.Enabled ? 1 : 0);

            yield return new StartupItem(
                $"task:{task.Path}".ToLowerInvariant(), StartupKind.ScheduledTask, name, $"Task folder {folder}", command, image,
                task.Enabled ? StartupState.Enabled : StartupState.Disabled,
                new StartupSwitch(SettingAddress.ScheduledTask(task.Path), LeverScope.Machine, RegistryValue.DWord(0), RegistryValue.DWord(1), current))
            {
                Author = task.Author ?? task.RunAs,
                Description = task.Description,
                RegisteredUtc = task.RegisteredUtc,
                Trigger = task.Trigger,
            };
        }
    }

    private IEnumerable<StartupItem> ServiceEntries(List<string> problems)
    {
        var unreadable = 0;

        foreach (var key in _registry.GetSubKeyNames(RegistryHive.LocalMachine, ServicesKey))
        {
            StartupItem? item;

            // One service's locked key must not hide the rest.
            try
            {
                item = Service(key);
            }
            catch (RegistryAccessDeniedException)
            {
                unreadable++;
                continue;
            }

            if (item is not null)
            {
                yield return item;
            }
        }

        if (unreadable > 0)
        {
            problems.Add($"Services: {unreadable} service{(unreadable == 1 ? "" : "s")} could not be read.");
        }
    }

    private StartupItem? Service(string key)
    {
        var path = $@"{ServicesKey}\{key}";
        var type = _registry.GetValue(RegistryHive.LocalMachine, path, "Type")?.AsInteger() ?? 0;

        // Programs only: own-process or shared-process services. Drivers,
        // and the per-user templates Windows copies at each sign-in, are not.
        if ((type & 0x30) == 0 || (type & 0xC0) != 0)
        {
            return null;
        }

        if (_registry.GetValue(RegistryHive.LocalMachine, path, "Start")?.AsInteger() is not { } start
            || _registry.GetValue(RegistryHive.LocalMachine, path, "ImagePath")?.AsString() is not { } command)
        {
            return null;
        }

        var delayed = _registry.GetValue(RegistryHive.LocalMachine, path, "DelayedAutostart")?.AsInteger() == 1;
        var startType = start switch
        {
            2 => delayed ? ServiceStartTypes.AutomaticDelayed : ServiceStartTypes.Automatic,
            3 => ServiceStartTypes.Manual,
            4 => ServiceStartTypes.Disabled,
            _ => null,
        };

        if (startType is null)
        {
            return null;
        }

        // A service hosted in svchost is really its DLL. Its Parameters key
        // can be locked even where the service key is not.
        string? dll;

        try
        {
            dll = _registry.GetValue(RegistryHive.LocalMachine, $@"{path}\Parameters", "ServiceDll")?.AsString();
        }
        catch (RegistryAccessDeniedException)
        {
            dll = null;
        }

        dll ??= _registry.GetValue(RegistryHive.LocalMachine, path, "ServiceDll")?.AsString();
        var image = dll is not null ? StartupCommand.Absolute(dll, _variables) : StartupCommand.ImageOf(command, _variables);

        // A name Windows could not look up stays in its "@file,-id" form; the key name reads better.
        var name = Text(path, "DisplayName") is { } display && !display.StartsWith('@') ? display : key;
        var description = Text(path, "Description") is { } text && !text.StartsWith('@') ? text : null;

        return new StartupItem(
                $"service:{key}".ToLowerInvariant(), StartupKind.Service, name, $"Service {key}", command, image,
                startType == ServiceStartTypes.Disabled ? StartupState.Disabled : StartupState.Enabled,
                new StartupSwitch(SettingAddress.Service(key), LeverScope.Machine,
                    RegistryValue.String(ServiceStartTypes.Disabled), RegistryValue.String(ServiceStartTypes.Manual), RegistryValue.String(startType)))
            {
                Author = _registry.GetValue(RegistryHive.LocalMachine, path, "ObjectName")?.AsString(),
                Description = description,
                Trigger = startType switch
                {
                    ServiceStartTypes.Automatic => "Automatic, at boot",
                    ServiceStartTypes.AutomaticDelayed => "Automatic, shortly after boot",
                    ServiceStartTypes.Manual => "Manual, when something asks for it",
                    _ => "Disabled",
                },
            };
    }

    private IEnumerable<StartupItem> ShellExtensionEntries()
    {
        // One item per extension, however many places register it.
        var found = new Dictionary<string, (string Name, List<string> Places)>(StringComparer.OrdinalIgnoreCase);

        void Add(string? clsid, string fallbackName, string place)
        {
            if (clsid is null || !clsid.StartsWith('{'))
            {
                return;
            }

            if (!found.TryGetValue(clsid, out var entry))
            {
                entry = (fallbackName, []);
                found[clsid] = entry;
            }

            if (!entry.Places.Contains(place))
            {
                entry.Places.Add(place);
            }
        }

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var (cls, label) in ContextMenuClasses)
            {
                var key = $@"Software\Classes\{cls}\shellex\ContextMenuHandlers";

                foreach (var handler in _registry.GetSubKeyNames(hive, key))
                {
                    var clsid = handler.StartsWith('{') ? handler : _registry.GetValue(hive, $@"{key}\{handler}", string.Empty)?.AsString();
                    Add(clsid, handler, $"context menu on {label}");
                }
            }
        }

        var overlays = CurrentVersion + @"\Explorer\ShellIconOverlayIdentifiers";

        foreach (var overlay in _registry.GetSubKeyNames(RegistryHive.LocalMachine, overlays))
        {
            Add(_registry.GetValue(RegistryHive.LocalMachine, $@"{overlays}\{overlay}", string.Empty)?.AsString(), overlay.Trim(), "icon overlay");
        }

        var delayLoad = CurrentVersion + @"\ShellServiceObjectDelayLoad";

        foreach (var name in _registry.GetValueNames(RegistryHive.LocalMachine, delayLoad))
        {
            Add(_registry.GetValue(RegistryHive.LocalMachine, delayLoad, name)?.AsString(), name, "loaded with Explorer");
        }

        foreach (var (clsid, (fallback, places)) in found)
        {
            var server = ServerOf(clsid);
            var friendly = Clsid(clsid, string.Empty, string.Empty);
            var current = _registry.GetValue(RegistryHive.LocalMachine, BlockedKey, clsid);

            yield return new StartupItem(
                $"shellext:{clsid}".ToLowerInvariant(), StartupKind.ShellExtension,
                string.IsNullOrWhiteSpace(friendly) ? fallback : friendly,
                "Explorer: " + string.Join(", ", places), server ?? $"Nothing registered for {clsid}",
                server,
                current is null ? StartupState.Enabled : StartupState.Disabled,
                new StartupSwitch(SettingAddress.Registry(RegistryHive.LocalMachine, BlockedKey, clsid), LeverScope.Machine,
                    RegistryValue.String(string.Empty), null, current))
            {
                Trigger = "Whenever Explorer needs it",
                Description = server is null
                    ? "Listed, but no program is registered for it, so Explorer loads nothing. Probably left behind by an uninstall."
                    : null,
            };
        }
    }

    // "COM handler {clsid}", as task actions that run a COM class are listed.
    private static string? ComHandler(string command) =>
        command.StartsWith("COM handler {", StringComparison.Ordinal) ? command["COM handler ".Length..].Trim() : null;

    // The file a COM class runs from: its DLL, or else its program.
    private string? ServerOf(string clsid) =>
        (Clsid(clsid, "InprocServer32", string.Empty) ?? Clsid(clsid, "LocalServer32", string.Empty)) is { Length: > 0 } server
            ? StartupCommand.ImageOf(server, _variables)
            : null;

    // A CLSID's value, from the user's classes first as Windows merges them.
    private string? Clsid(string clsid, string subKey, string valueName)
    {
        var key = subKey.Length == 0 ? $@"Software\Classes\CLSID\{clsid}" : $@"Software\Classes\CLSID\{clsid}\{subKey}";

        return _registry.GetValue(RegistryHive.CurrentUser, key, valueName)?.AsString()
               ?? _registry.GetValue(RegistryHive.LocalMachine, key, valueName)?.AsString();
    }

    private string? Text(string key, string valueName) =>
        _registry.GetValue(RegistryHive.LocalMachine, key, valueName)?.AsString() is { Length: > 0 } text
            ? _resolveText(text)
            : null;
}
