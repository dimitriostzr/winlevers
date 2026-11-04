using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Tools;
using WinLevers.Core.Updates;

namespace WinLevers.Presentation.Tools;

/// <summary>An adapter as a row, ticked to receive the chosen DNS.</summary>
public sealed partial class DnsAdapterRow(DnsAdapter adapter) : ObservableObject
{
    /// <summary>The adapter.</summary>
    public DnsAdapter Adapter { get; } = adapter;

    /// <summary>Whether a switch applies to it.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; } = true;

    /// <summary>"1.1.1.1, 1.0.0.1 · set by hand" or "… · automatic".</summary>
    public string CurrentText => (Adapter.Current.Count == 0 ? "None" : string.Join(", ", Adapter.Current)) + (Adapter.IsAutomatic ? " · automatic" : " · set by hand");
}

/// <summary>A DNS provider as a row, with how fast it answered.</summary>
public sealed partial class DnsPresetRow(DnsPreset preset) : ObservableObject
{
    /// <summary>The provider.</summary>
    public DnsPreset Preset { get; } = preset;

    /// <summary>"14 ms", "No answer", or empty before a test.</summary>
    [ObservableProperty]
    public partial string Speed { get; set; } = string.Empty;

    /// <summary>The addresses.</summary>
    public string Addresses => Preset.Servers.Automatic ? "From the network" : string.Join(", ", Preset.Servers.V4.Concat(Preset.Servers.V6));
}

/// <summary>The DNS page: which resolver each adapter uses, switching in one go, and the user's own saved configurations.</summary>
/// <remarks>
/// Switching needs administrator rights and runs netsh in the helper, one
/// prompt for every ticked adapter. What each adapter had before is kept, so
/// the last switch can be put back.
/// </remarks>
public sealed partial class DnsViewModel(IDnsTools dns, IDnsPresetStore store, IUpdateInstaller admin) : ObservableObject
{
    private Dictionary<int, DnsServers> _previous = [];

    /// <summary>The adapters that are up.</summary>
    public ObservableCollection<DnsAdapterRow> Adapters { get; } = [];

    /// <summary>The providers: built in, then the user's own.</summary>
    public ObservableCollection<DnsPresetRow> Presets { get; } = [];

    /// <summary>The provider to switch to.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply), nameof(CanDelete))]
    public partial DnsPresetRow? Selected { get; set; }

    /// <summary>Whether anything is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    public partial bool IsBusy { get; set; }

    /// <summary>What happened last.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Whether a switch can be put back.</summary>
    [ObservableProperty]
    public partial bool CanUndo { get; set; }

    /// <summary>A new configuration's name.</summary>
    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    /// <summary>A new configuration's servers, IPv4 and IPv6 mixed, separated by commas or spaces.</summary>
    [ObservableProperty]
    public partial string NewServers { get; set; } = string.Empty;

    /// <summary>Whether Switch can be pressed.</summary>
    public bool CanApply => Selected is not null && !IsBusy;

    /// <summary>Whether the selected configuration is the user's own.</summary>
    public bool CanDelete => Selected?.Preset.IsCustom == true;

    /// <summary>Reads the adapters and the providers.</summary>
    public void Refresh()
    {
        Adapters.Clear();

        foreach (var adapter in dns.Adapters())
        {
            Adapters.Add(new DnsAdapterRow(adapter));
        }

        var selected = Selected?.Preset.Name;
        Presets.Clear();

        foreach (var preset in DnsPreset.BuiltIn.Concat(store.Load()))
        {
            Presets.Add(new DnsPresetRow(preset));
        }

        Selected = Presets.FirstOrDefault(p => p.Preset.Name == selected);

        if (Adapters.Count == 0)
        {
            Status = "No network adapter is up.";
        }
    }

    /// <summary>Times every provider's first server with one lookup.</summary>
    public async Task TestAsync()
    {
        IsBusy = true;

        try
        {
            await Task.WhenAll(Presets.Where(p => !p.Preset.Servers.Automatic).Select(async row =>
            {
                row.Speed = "Testing…";
                var ms = await dns.TimeAsync(row.Preset.Servers.V4.FirstOrDefault() ?? row.Preset.Servers.V6[0], "example.com", CancellationToken.None);
                row.Speed = ms is { } t ? $"{t} ms" : "No answer";
            }));

            Status = "Each provider was asked for example.com once from here; the fastest is usually the best choice.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Switches the ticked adapters to the selected provider.</summary>
    public async Task ApplyAsync()
    {
        if (Selected is not { } preset || IsBusy)
        {
            return;
        }

        var targets = Adapters.Where(a => a.IsTicked).ToList();

        if (targets.Count == 0)
        {
            Status = "Tick at least one adapter.";
            return;
        }

        var before = targets.ToDictionary(t => t.Adapter.Index, t => Current(t.Adapter));
        var jobs = targets.Select(t => AdminJob.Dns(t.Adapter.Index, t.Adapter.Name, preset.Preset.Servers)).ToList();

        if (await RunAsync(jobs, $"Switching to {preset.Preset.Name}…"))
        {
            _previous = before;
            CanUndo = true;
        }
    }

    /// <summary>Puts back what the adapters had before the last switch.</summary>
    public async Task UndoAsync()
    {
        if (_previous.Count == 0 || IsBusy)
        {
            return;
        }

        var jobs = _previous.Select(p => AdminJob.Dns(p.Key, Adapters.FirstOrDefault(a => a.Adapter.Index == p.Key)?.Adapter.Name ?? $"Adapter {p.Key}", p.Value)).ToList();

        if (await RunAsync(jobs, "Putting back the previous DNS…"))
        {
            _previous = [];
            CanUndo = false;
        }
    }

    /// <summary>What Put back sets, adapter by adapter, for its confirmation.</summary>
    public string UndoDescription => string.Join(" ", _previous.Select(p =>
        $"{Adapters.FirstOrDefault(a => a.Adapter.Index == p.Key)?.Adapter.Name ?? $"Adapter {p.Key}"} goes back to {(p.Value.Automatic ? "automatic DNS" : string.Join(", ", [.. p.Value.V4, .. p.Value.V6]))}."));

    /// <summary>The saved configurations an import of this file would replace, by name.</summary>
    public IReadOnlyList<string> NamesReplacedBy(string json)
    {
        try
        {
            var saved = store.Load().Select(p => p.Name).ToHashSet();
            return [.. ParseImport(json).Select(p => p.Name).Where(saved.Contains).Distinct()];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Empties Windows' DNS cache.</summary>
    public void Flush() => Status = dns.Flush() ? "The DNS cache was emptied." : "Windows did not empty the DNS cache.";

    /// <summary>Saves a configuration from the name and servers typed, or says what is wrong.</summary>
    public void AddCustom()
    {
        var items = NewServers.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        var v4 = items.Where(i => System.Net.IPAddress.TryParse(i, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToList();
        var v6 = items.Where(i => System.Net.IPAddress.TryParse(i, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6).ToList();

        if (NewName.Trim().Length == 0 || v4.Count + v6.Count != items.Length || items.Length is 0 or > 8)
        {
            Status = "Give a name and up to four IPv4 and four IPv6 addresses.";
            return;
        }

        var servers = DnsServers.Decode(new DnsServers(false, v4, v6).Encode());

        if (servers is null)
        {
            Status = "At most four of each.";
            return;
        }

        Save([.. store.Load().Where(p => p.Name != NewName.Trim()), new DnsPreset(NewName.Trim(), "Your own configuration.", servers, IsCustom: true)]);
        Status = $"Saved \"{NewName.Trim()}\".";
        NewName = NewServers = string.Empty;
    }

    /// <summary>Deletes the selected configuration, when it is the user's own.</summary>
    public void DeleteSelected()
    {
        if (Selected?.Preset is { IsCustom: true } preset)
        {
            Save([.. store.Load().Where(p => p.Name != preset.Name)]);
            Status = $"Deleted \"{preset.Name}\".";
        }
    }

    private static List<DnsPreset> ParseImport(string json) =>
        [.. (JsonSerializer.Deserialize<List<JsonElement>>(json) ?? [])
            .Select(i => (Name: i.TryGetProperty("Name", out var n) ? n.GetString() : null, Servers: i.TryGetProperty("Servers", out var s) ? DnsServers.Decode(s.GetString()) : null))
            .Where(i => i.Name is { Length: > 0 } && i.Servers is { Automatic: false })
            .Select(i => new DnsPreset(i.Name!, "Imported.", i.Servers!, IsCustom: true))];

    /// <summary>The user's configurations as JSON, to keep or share.</summary>
    public string Export() => JsonSerializer.Serialize(store.Load().Select(p => new { p.Name, p.Description, Servers = p.Servers.Encode() }), new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Adds configurations from JSON written by <see cref="Export"/>; returns how many.</summary>
    public int Import(string json)
    {
        try
        {
            var added = ParseImport(json);

            Save([.. store.Load().Where(p => added.All(a => a.Name != p.Name)), .. added]);
            Status = added.Count == 1 ? "Imported 1 configuration." : $"Imported {added.Count} configurations.";
            return added.Count;
        }
        catch (JsonException)
        {
            Status = "That file is not a list of DNS configurations.";
            return 0;
        }
    }

    private void Save(IReadOnlyList<DnsPreset> custom)
    {
        store.Save(custom);
        Refresh();
    }

    private static DnsServers Current(DnsAdapter adapter)
    {
        if (adapter.IsAutomatic)
        {
            return DnsServers.Dhcp;
        }

        var v4 = adapter.Current.Where(a => !a.Contains(':', StringComparison.Ordinal)).Take(4).ToList();
        var v6 = adapter.Current.Where(a => a.Contains(':', StringComparison.Ordinal) && !a.StartsWith("fec0:", StringComparison.OrdinalIgnoreCase)).Take(4).ToList();
        return v4.Count + v6.Count == 0 ? DnsServers.Dhcp : new DnsServers(false, v4, v6);
    }

    private async Task<bool> RunAsync(IReadOnlyList<UpdateJob> jobs, string doing)
    {
        IsBusy = true;
        Status = doing;

        try
        {
            var outcomes = await admin.InstallAsync(jobs, new Progress<UpdateOutcome>(), CancellationToken.None);
            var failed = outcomes.Where(o => !o.Succeeded).ToList();
            Status = failed.Count == 0 ? $"Done: {string.Join("; ", outcomes.Select(o => o.Message).Distinct())}" : string.Join(" ", failed.Select(f => f.Message));
            await Task.Delay(500);
            Refresh();
            return failed.Count == 0;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <summary>A hosts entry as a row.</summary>
public sealed partial class HostsRow(HostsLine line) : ObservableObject
{
    /// <summary>The line.</summary>
    public HostsLine Line { get; } = line;

    /// <summary>Whether it is in force.</summary>
    [ObservableProperty]
    public partial bool Enabled { get; set; } = line.Enabled;

    /// <summary>"0.0.0.0".</summary>
    public string Address => Line.Address;

    /// <summary>"example.com www.example.com".</summary>
    public string NamesText => string.Join(" ", Line.Names);

    /// <summary>"Blocks" or "Points to an address".</summary>
    public string Effect => Line.Blocks ? "Blocks" : "Redirects";

    /// <summary>Its package, its comment, or that it does nothing.</summary>
    public string Note => Line.HasNoEffect ? "No effect: an address where a name belongs"
        : Line.Package is { } package ? $"Package: {package}"
        : Line.Comment;

    /// <summary>The line written for the current switch.</summary>
    public HostsLine Current => Enabled == Line.Enabled ? Line : HostsLine.Entry(Line.Address, Line.Names, Enabled, Line.Comment, Line.Package);
}

/// <summary>A ready-made hosts package as a row: applied or not.</summary>
public sealed record HostsPackageRow(HostsPackage Package, bool Applied)
{
    /// <summary>"Add" or "Remove".</summary>
    public string Action => Applied ? "Remove" : "Add";

    /// <summary>"14 names".</summary>
    public string Count => $"{Package.Names.Count} names";
}

/// <summary>The Hosts page: the hosts file's entries to search, switch, add and remove, ready-made packages, imported block lists, and backups.</summary>
/// <remarks>
/// Changes collect until Save, which keeps a copy of the file as it was, then
/// writes it through the administrator helper and empties the DNS cache.
/// </remarks>
public sealed partial class HostsViewModel(IHostsStore store, IUpdateInstaller admin) : ObservableObject
{
    private List<HostsLine> _lines = [];
    private List<HostsRow> _rows = [];
    private string _saved = string.Empty;

    /// <summary>The entries the search lets through.</summary>
    public ObservableCollection<HostsRow> Entries { get; } = [];

    /// <summary>The ready-made packages.</summary>
    public ObservableCollection<HostsPackageRow> Packages { get; } = [];

    /// <summary>Copies kept before earlier saves.</summary>
    public ObservableCollection<string> Backups { get; } = [];

    /// <summary>Narrows to entries whose names or address contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>A new entry's address.</summary>
    [ObservableProperty]
    public partial string NewAddress { get; set; } = "0.0.0.0";

    /// <summary>A new entry's names.</summary>
    [ObservableProperty]
    public partial string NewNames { get; set; } = string.Empty;

    /// <summary>Whether there are changes not saved.</summary>
    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    /// <summary>Whether a save is running.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>The counts, or what happened.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>The selected entry.</summary>
    [ObservableProperty]
    public partial HostsRow? Selected { get; set; }

    /// <summary>The file's path.</summary>
    public string Path => store.Path;

    /// <summary>Reads the file again, dropping unsaved changes.</summary>
    public void Load()
    {
        var (text, problem) = store.Read();
        _saved = text;
        SetLines(HostsFile.Parse(text));
        IsDirty = false;
        Status = problem ?? Summary();

        Backups.Clear();

        foreach (var (path, when) in store.Backups().Take(20))
        {
            Backups.Add($"{when:yyyy-MM-dd HH:mm:ss}  {path}");
        }
    }

    /// <summary>Adds an entry from what was typed, or says what is wrong.</summary>
    public void Add()
    {
        var names = NewNames.Split([' ', ',', ';', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var entry = HostsLine.Entry(NewAddress.Trim(), names);

        if (names.Length == 0)
        {
            Status = "Type at least one name.";
            return;
        }

        if (AdminJob.HostsProblem(entry.Raw) is { } problem)
        {
            Status = problem;
            return;
        }

        Change([.. Lines(), entry]);
        NewNames = string.Empty;
    }

    /// <summary>Removes the selected entry.</summary>
    public void RemoveSelected()
    {
        if (Selected is { } row)
        {
            Change(Lines(except: row.Line));
        }
    }

    /// <summary>Adds or removes a package.</summary>
    public void Toggle(HostsPackageRow row) =>
        Change(row.Applied ? HostsFile.Remove(Lines(), row.Package.Name) : HostsFile.Add(Lines(), row.Package));

    /// <summary>Adds a block list from a hosts-format file as a package; returns how many names it had.</summary>
    public int Import(string name, string text)
    {
        var names = HostsFile.NamesIn(text);

        if (names.Count == 0)
        {
            Status = "That file has no blocking entries in hosts format.";
            return 0;
        }

        Change(HostsFile.Add(HostsFile.Remove(Lines(), $"Imported: {name}"), new HostsPackage($"Imported: {name}", "A list you imported.", names)));
        Status = $"Added {names.Count} names from {name}. Save to put them in force.";
        return names.Count;
    }

    /// <summary>Loads a backup into the editor, to look at and save.</summary>
    public void LoadBackup(string line)
    {
        var path = line[(line.IndexOf("  ", StringComparison.Ordinal) + 2)..];

        try
        {
            SetLines(HostsFile.Parse(File.ReadAllText(path)));
            IsDirty = true;
            Status = "The backup is loaded. Save to put it back in force.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Status = exception.Message;
        }
    }

    /// <summary>Keeps a copy, then writes the file through the administrator helper.</summary>
    public async Task SaveAsync()
    {
        if (!IsDirty || IsBusy)
        {
            return;
        }

        var text = HostsFile.Write(Lines());

        if (AdminJob.HostsProblem(text) is { } problem)
        {
            Status = problem;
            return;
        }

        IsBusy = true;

        try
        {
            store.Backup(_saved);
            var outcome = (await admin.InstallAsync([AdminJob.Hosts(text)], new Progress<UpdateOutcome>(), CancellationToken.None)).FirstOrDefault();

            if (outcome?.Succeeded == true)
            {
                Load();
                Status = $"Saved. {Summary()}";
            }
            else
            {
                Status = outcome?.Message ?? "Nothing was saved.";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSearchChanged(string value) => Filter();

    // The rows carry the switches; every other line is kept exactly as it was.
    // Lines are matched by identity, so two identical lines stay two lines.
    private IReadOnlyList<HostsLine> Lines(HostsLine? except = null)
    {
        var rows = new Dictionary<HostsLine, HostsRow>(ReferenceEqualityComparer.Instance);

        foreach (var row in _rows)
        {
            rows[row.Line] = row;
        }

        return [.. _lines.Where(l => !ReferenceEquals(l, except)).Select(l => rows.TryGetValue(l, out var row) ? row.Current : l)];
    }

    private void Change(IReadOnlyList<HostsLine> lines)
    {
        SetLines(lines);
        IsDirty = HostsFile.Write(lines) != HostsFile.Write(HostsFile.Parse(_saved));
        Status = Summary() + (IsDirty ? " · not saved yet" : string.Empty);
    }

    private void SetLines(IReadOnlyList<HostsLine> lines)
    {
        _lines = [.. lines];
        _rows = [.. _lines.Where(l => l.IsEntry).Select(l => new HostsRow(l))];

        foreach (var row in _rows)
        {
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(HostsRow.Enabled))
                {
                    Change(Lines());
                }
            };
        }

        Packages.Clear();

        foreach (var package in HostsFile.Packages)
        {
            Packages.Add(new HostsPackageRow(package, _lines.Any(l => l.Package == package.Name)));
        }

        foreach (var imported in _lines.Select(l => l.Package).OfType<string>().Distinct().Where(p => HostsFile.Packages.All(k => k.Name != p)))
        {
            Packages.Add(new HostsPackageRow(new HostsPackage(imported, "Added to this file earlier.", [.. _lines.Where(l => l.Package == imported && l.IsEntry).SelectMany(l => l.Names)]), true));
        }

        Filter();
    }

    private void Filter()
    {
        var text = Search.Trim();
        Entries.Clear();

        foreach (var row in _rows.Where(r => text.Length == 0 || r.NamesText.Contains(text, StringComparison.OrdinalIgnoreCase) || r.Address.Contains(text, StringComparison.Ordinal)).Take(2000))
        {
            Entries.Add(row);
        }
    }

    private string Summary()
    {
        var on = _rows.Count(r => r.Enabled);
        var useless = _rows.Count(r => r.Enabled && r.Line.HasNoEffect);
        var blocks = _rows.Count(r => r.Enabled && r.Line.Blocks && !r.Line.HasNoEffect);
        var text = $"{_rows.Count} entries, {on} in force ({blocks} block, {on - blocks - useless} redirect)";
        return useless > 0 ? $"{text} · {useless} have no effect: they name an address, which the hosts file cannot block" : text;
    }
}

/// <summary>The Wi-Fi page: saved networks, their passwords, and forgetting the old ones.</summary>
public sealed partial class WifiViewModel(IWifi wifi, IUpdateInstaller admin) : ObservableObject
{
    /// <summary>The saved networks.</summary>
    public ObservableCollection<WifiProfile> Profiles { get; } = [];

    /// <summary>The selected one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    public partial WifiProfile? Selected { get; set; }

    /// <summary>The network the PC is on, in words.</summary>
    [ObservableProperty]
    public partial string Connection { get; set; } = string.Empty;

    /// <summary>What happened, or why Wi-Fi could not be read.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>A password that was asked for, shown until the selection changes.</summary>
    [ObservableProperty]
    public partial string Key { get; set; } = string.Empty;

    /// <summary>Whether a network is selected.</summary>
    public bool HasSelected => Selected is not null;

    /// <summary>Reads the saved networks.</summary>
    public void Refresh()
    {
        var (profiles, current, problem) = wifi.Read();
        Profiles.Clear();

        foreach (var profile in profiles.OrderByDescending(p => p.IsConnected).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Profiles.Add(profile);
        }

        Connection = current is { } c ? $"Connected to {c.Ssid} · signal {c.SignalPercent}% · access point {c.Bssid}" : string.Empty;
        Status = problem ?? (Profiles.Count == 1 ? "1 saved network." : $"{Profiles.Count} saved networks.");
    }

    /// <summary>Reads the selected network's password, which needs administrator rights.</summary>
    public async Task ShowKeyAsync()
    {
        if (Selected is not { } profile)
        {
            return;
        }

        var outcome = (await admin.InstallAsync([AdminJob.WifiKey(profile.Name)], new Progress<UpdateOutcome>(), CancellationToken.None)).FirstOrDefault();
        Key = outcome is { Succeeded: true } ? (outcome.Message.Length > 0 ? outcome.Message : "This network has no password.") : string.Empty;
        Status = outcome is { Succeeded: true } ? $"Password for {profile.Name} shown below." : outcome?.Message ?? "The password could not be read.";
    }

    /// <summary>Forgets the selected network, asking for administrator rights only when Windows requires them.</summary>
    public async Task ForgetAsync()
    {
        if (Selected is not { } profile)
        {
            return;
        }

        var problem = wifi.Forget(profile.Name);

        if (problem == "needs administrator rights")
        {
            var outcome = (await admin.InstallAsync([AdminJob.WifiForget(profile.Name)], new Progress<UpdateOutcome>(), CancellationToken.None)).FirstOrDefault();
            problem = outcome is { Succeeded: true } ? null : outcome?.Message ?? "It was not forgotten.";
        }

        Refresh();
        Status = problem ?? $"Forgot {profile.Name}. To join it again, pick it from the network list and type its password.";
    }

    partial void OnSelectedChanged(WifiProfile? value) => Key = string.Empty;
}

/// <summary>The Restore points page: the list, making one, and Windows' own tools to restore.</summary>
/// <remarks>Listing and making restore points both need administrator rights, so each asks once when pressed.</remarks>
public sealed partial class RestorePointsViewModel(IRestorePoints points, IUpdateInstaller admin, Func<string, IReadOnlyList<RestorePoint>> parse) : ObservableObject
{
    /// <summary>The restore points, newest first.</summary>
    public ObservableCollection<RestorePoint> Points { get; } = [];

    /// <summary>A new restore point's description.</summary>
    [ObservableProperty]
    public partial string Description { get; set; } = "Before changes made with WinLevers";

    /// <summary>Whether anything is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    /// <summary>Whether the list is being read, as opposed to a restore point being made.</summary>
    [ObservableProperty]
    public partial bool IsListing { get; set; }

    /// <summary>What happened.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = "Restore points are listed when you ask: reading them needs administrator rights.";

    /// <summary>Whether System Protection is on, in words.</summary>
    [ObservableProperty]
    public partial string Protection { get; set; } = string.Empty;

    /// <summary>Whether nothing is running.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>A moment in local time, as the page writes it.</summary>
    public static string When(DateTimeOffset at) => at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Says whether System Protection is on; no rights needed.</summary>
    public void Show() => Protection = points.IsProtectionOn() switch
    {
        true => "System Protection is on: Windows can make restore points.",
        false => "System Protection looks off for this PC: turn it on in System Protection before making a restore point.",
        null => "Whether System Protection is on could not be told.",
    };

    /// <summary>Lists the restore points.</summary>
    public async Task ListAsync()
    {
        IsBusy = true;
        IsListing = true;
        Status = "Reading restore points…";

        try
        {
            var outcome = (await admin.InstallAsync([AdminJob.ListRestorePoints()], new Progress<UpdateOutcome>(), CancellationToken.None)).FirstOrDefault();
            Points.Clear();

            if (outcome is { Succeeded: true })
            {
                foreach (var point in parse(outcome.Message))
                {
                    Points.Add(point);
                }

                Status = Points.Count == 0 ? "There are no restore points." : Points.Count == 1 ? "1 restore point." : $"{Points.Count} restore points.";
            }
            else
            {
                Status = outcome?.Message ?? "They could not be read.";
            }
        }
        finally
        {
            IsListing = false;
            IsBusy = false;
        }
    }

    /// <summary>Makes a restore point, then lists them again.</summary>
    public async Task CreateAsync()
    {
        var description = Description.Trim();

        if (description.Length is 0 or > 64)
        {
            Status = "Describe it in up to 64 characters.";
            return;
        }

        IsBusy = true;
        Status = "Making a restore point: this can take a minute…";

        try
        {
            var outcome = (await admin.InstallAsync([AdminJob.CreateRestorePoint(description)], new Progress<UpdateOutcome>(), CancellationToken.None)).FirstOrDefault();
            Status = outcome?.Message ?? "Nothing was made.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
