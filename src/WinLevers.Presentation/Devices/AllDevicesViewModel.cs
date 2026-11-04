using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Devices;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Devices;

/// <summary>One device as a row, with what Device Manager would say about it.</summary>
public sealed class DeviceRow(DeviceRecord device)
{
    /// <summary>The device.</summary>
    public DeviceRecord Device { get; } = device;

    /// <summary>Its name.</summary>
    public string Name => Device.Name;

    /// <summary>"Network adapters".</summary>
    public string Kind => DeviceWords.ClassName(Device.Class);

    /// <summary>Its manufacturer, or "Unknown".</summary>
    public string Manufacturer => Device.Manufacturer is { Length: > 0 } maker ? maker : "Unknown";

    /// <summary>The bus it is on, in words: "USB", "PCI", "Bluetooth", "Software".</summary>
    public string Connection => Device.Bus switch
    {
        "USB" or "USBSTOR" => "USB",
        "PCI" or "PCIIDE" => "PCI",
        "BTHENUM" or "BTHLE" or "BTHLEDEVICE" or "BTH" => "Bluetooth",
        "HID" => "HID",
        "ACPI" or "ACPI_HAL" => "ACPI (motherboard)",
        "SWD" or "ROOT" or "SW" => "Software",
        "DISPLAY" or "MONITOR" => "Display",
        "STORAGE" or "SCSI" or "NVME" => "Storage",
        var bus => bus,
    };

    /// <summary>Whether Windows reports a problem with it.</summary>
    public bool HasProblem => Device.IsPresent && Device.ProblemCode is { } code && code != 45;

    /// <summary>"Working", "Not connected", or the problem.</summary>
    public string Status => !Device.IsPresent ? "Not connected"
        : HasProblem ? DeviceWords.Problem(Device.ProblemCode!.Value)
        : "Working";

    /// <summary>How the status is drawn.</summary>
    public StateTone StatusTone => !Device.IsPresent ? StateTone.Muted : HasProblem ? (Device.ProblemCode == 22 ? StateTone.Caution : StateTone.Negative) : StateTone.Positive;

    /// <summary>A tick, a warning or a dash.</summary>
    public string StatusGlyph => !Device.IsPresent ? "" : HasProblem ? "" : "";

    /// <summary>"Microsoft 10.0.26100.1, 2006-06-21".</summary>
    public string DriverText
    {
        get
        {
            var parts = new[]
            {
                Device.DriverProvider,
                Device.DriverVersion,
                Device.DriverDateUtc?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            }.Where(p => !string.IsNullOrWhiteSpace(p));

            return string.Join(" · ", parts) is { Length: > 0 } text ? text : "No driver information";
        }
    }

    /// <summary>The facts for the details pane, label and value.</summary>
    public IReadOnlyList<DeviceFact> Facts
    {
        get
        {
            var facts = new List<DeviceFact>();

            void Add(string label, string? value)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    facts.Add(new DeviceFact(label, value));
                }
            }

            Add("Status", Status);
            Add("Kind", Kind);
            Add("Manufacturer", Device.Manufacturer);
            Add("Connected by", Connection);
            Add("Location", Device.Location);
            Add("Driver", DriverText);
            Add("Driver file", Device.DriverInf);
            Add("Driver service", Device.Service);
            Add("First installed", Day(Device.FirstInstalledUtc));
            Add("Last connected", Day(Device.LastArrivalUtc));
            Add("Last removed", Day(Device.LastRemovalUtc));
            Add("Device id", Device.InstanceId);
            Add("Hardware ids", string.Join(Environment.NewLine, Device.HardwareIds));
            return facts;
        }
    }

    /// <summary>What to search the web for: the most specific hardware id finds the exact part; the name, a driver.</summary>
    public string SearchQuery
    {
        get
        {
            if (HasProblem)
            {
                return $"{Name} {Status} driver";
            }

            var id = Device.HardwareIds.FirstOrDefault();
            return id is not null && (id.Contains("VEN_", StringComparison.OrdinalIgnoreCase) || id.Contains("VID_", StringComparison.OrdinalIgnoreCase))
                ? id
                : $"{Name} {Device.Manufacturer} driver";
        }
    }

    private static string? Day(DateTimeOffset? at) => at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => $"{Name}, {Status}";
}

/// <summary>One line of a device's details.</summary>
/// <param name="Label">"Driver".</param>
/// <param name="Value">"Microsoft · 10.0.26100.1 · 2006-06-21".</param>
public sealed record DeviceFact(string Label, string Value);

/// <summary>A group of devices under one heading.</summary>
public sealed class DeviceGroup(string key, IEnumerable<DeviceRow> rows) : List<DeviceRow>(rows)
{
    /// <summary>The heading.</summary>
    public string Key { get; } = key;

    /// <summary>"Network adapters · 10".</summary>
    public string Header => $"{Key} · {Count}";
}

/// <summary>The All devices page: every device Windows has, searchable and grouped, as Device Manager shows them but readable.</summary>
/// <param name="inventory">Reads the devices.</param>
/// <param name="admin">Runs device actions with administrator rights, through the one-prompt helper; without it the page only reads.</param>
public sealed partial class AllDevicesViewModel(IDeviceInventory inventory, IUpdateInstaller? admin = null) : ObservableObject, IReportable
{
    private List<DeviceRow> _all = [];

    /// <summary>The groups the filters let through.</summary>
    public ObservableCollection<DeviceGroup> Groups { get; } = [];

    /// <summary>Narrows to devices whose name, maker, kind or id contains this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>0 by kind, 1 by manufacturer, 2 by connection, 3 by status, 4 not grouped.</summary>
    [ObservableProperty]
    public partial int GroupIndex { get; set; }

    /// <summary>Whether devices that are not connected now are listed.</summary>
    [ObservableProperty]
    public partial bool ShowDisconnected { get; set; }

    /// <summary>Whether only devices with problems are listed.</summary>
    [ObservableProperty]
    public partial bool ProblemsOnly { get; set; }

    /// <summary>The device whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(IsSelectedDisabled), nameof(CanEnable), nameof(CanDisable), nameof(CanRestart), nameof(CanRemove),
        nameof(EnableTip), nameof(DisableTip), nameof(RestartTip), nameof(RemoveTip))]
    public partial DeviceRow? Selected { get; set; }

    /// <summary>Whether a device action is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanEnable), nameof(CanDisable), nameof(CanRestart), nameof(CanRemove), nameof(CanClearLeftovers))]
    public partial bool IsWorking { get; set; }

    /// <summary>What the last device action did, or is doing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActionStatus))]
    public partial string ActionStatus { get; set; } = string.Empty;

    /// <summary>Whether the last device action had failures.</summary>
    [ObservableProperty]
    public partial bool ActionFailed { get; set; }

    /// <summary>Whether there is an action result to show.</summary>
    public bool HasActionStatus => ActionStatus.Length > 0;

    /// <summary>Whether nothing is being done to a device.</summary>
    public bool IsIdle => !IsWorking;

    /// <summary>Whether this page can change devices at all.</summary>
    public bool CanAct => admin is not null;

    /// <summary>Whether the selected device is disabled, so the page offers Enable rather than Disable.</summary>
    public bool IsSelectedDisabled => Selected?.Device.ProblemCode == 22;

    /// <summary>Whether the selected device can be enabled now.</summary>
    public bool CanEnable => Can(DeviceAction.Enable);

    /// <summary>Whether the selected device can be disabled now.</summary>
    public bool CanDisable => Can(DeviceAction.Disable);

    /// <summary>Whether the selected device can be restarted now.</summary>
    public bool CanRestart => Can(DeviceAction.Restart);

    /// <summary>Whether the selected device can be removed now.</summary>
    public bool CanRemove => Can(DeviceAction.Remove);

    /// <summary>What Enable does, or why it cannot.</summary>
    public string EnableTip => Tip(DeviceAction.Enable, "Turn the device back on. Asks for administrator rights.");

    /// <summary>What Disable does, or why it cannot.</summary>
    public string DisableTip => Tip(DeviceAction.Disable, "Turn the device off until it is enabled again; its driver stays. Asks for administrator rights.");

    /// <summary>What Restart does, or why it cannot.</summary>
    public string RestartTip => Tip(DeviceAction.Restart, "Stop and start the device, as unplugging it and plugging it back would. Asks for administrator rights.");

    /// <summary>What Remove does, or why it cannot.</summary>
    public string RemoveTip => Tip(DeviceAction.Remove, "Uninstall the device. Windows sets it up again the next time it finds it. Asks for administrator rights.");

    /// <summary>Devices Windows only remembers, on buses where it sets them up again by itself when they come back.</summary>
    public IReadOnlyList<DeviceRow> Leftovers => [.. _all.Where(r => DeviceActions.IsLeftover(r.Device))];

    /// <summary>Whether there are left-over devices to clear and nothing else is under way.</summary>
    public bool CanClearLeftovers => admin is not null && !IsWorking && Leftovers.Count > 0;

    /// <summary>"Clear 37 left-over devices…".</summary>
    public string LeftoversText => Leftovers.Count switch
    {
        0 => "No left-over devices",
        1 => "Clear 1 left-over device…",
        var n => $"Clear {n} left-over devices…",
    };

    /// <summary>Does an action to the devices given, or scans for hardware changes, through one administrator prompt, then reads the devices again.</summary>
    /// <returns>Whether anything was asked of Windows.</returns>
    public async Task<bool> RunAsync(DeviceAction action, IReadOnlyList<DeviceRow> rows)
    {
        if (admin is null || IsWorking)
        {
            return false;
        }

        IReadOnlyList<UpdateJob> jobs = action == DeviceAction.Scan
            ? [DeviceActions.ScanJob()]
            : [.. rows.Where(r => DeviceActions.Refusal(r.Device, action) is null).Select(r => DeviceActions.Job(r.Device, action))];

        if (jobs.Count == 0)
        {
            ActionStatus = "Nothing to do: none of those devices can take that.";
            ActionFailed = true;
            return false;
        }

        IsWorking = true;
        ActionFailed = false;
        ActionStatus = "Waiting for administrator approval…";
        IReadOnlyList<UpdateOutcome> outcomes;

        try
        {
            outcomes = await admin.InstallAsync(jobs, new Progress<UpdateOutcome>(o =>
            {
                if (o.Status == UpdateStatus.Running && o.Message.Length > 0)
                {
                    ActionStatus = jobs.Count == 1 ? o.Message : $"{o.Message} ({Name(o.Id, jobs)})";
                }
            }), CancellationToken.None);
        }
        finally
        {
            IsWorking = false;
        }

        ActionStatus = Summarise(action, jobs, outcomes);
        ActionFailed = outcomes.Count < jobs.Count || outcomes.Any(o => !o.Succeeded);
        await RefreshAsync();
        return true;
    }

    private static string Name(string id, IReadOnlyList<UpdateJob> jobs) => jobs.FirstOrDefault(j => j.Id == id)?.Name ?? id;

    // One device: what Windows said. Several: how many, and the first failure.
    private static string Summarise(DeviceAction action, IReadOnlyList<UpdateJob> jobs, IReadOnlyList<UpdateOutcome> outcomes)
    {
        if (outcomes.Count == 0)
        {
            return "Nothing was done: administrator approval was not given, or the helper could not start.";
        }

        var restart = outcomes.Any(o => o.Status == UpdateStatus.RestartNeeded) ? " Windows needs a restart to finish." : string.Empty;

        if (jobs.Count == 1)
        {
            var only = outcomes[0];
            return action == DeviceAction.Scan || only.Succeeded
                ? $"{(action == DeviceAction.Scan ? only.Message : $"{jobs[0].Name}: {only.Message}")}{(only.Status == UpdateStatus.RestartNeeded ? string.Empty : restart)}"
                : $"{jobs[0].Name}: {only.Message}";
        }

        var done = outcomes.Count(o => o.Succeeded);
        var failed = outcomes.Where(o => !o.Succeeded).ToList();
        var verb = action switch
        {
            DeviceAction.Remove => "Removed",
            DeviceAction.Enable => "Enabled",
            DeviceAction.Disable => "Disabled",
            _ => "Restarted",
        };

        return $"{verb} {done} of {jobs.Count}." + (failed.Count == 0 ? string.Empty : $" {failed.Count} failed; the first: {Name(failed[0].Id, jobs)}, {failed[0].Message}") + restart;
    }

    private bool Can(DeviceAction action) =>
        admin is not null && !IsWorking && Selected is { } row && DeviceActions.Refusal(row.Device, action) is null;

    private string Tip(DeviceAction action, string what) =>
        admin is null ? "Not available here."
        : Selected is { } row && DeviceActions.Refusal(row.Device, action) is { } why ? why
        : what;

    /// <summary>The counts.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    /// <summary>Whether details are shown.</summary>
    public bool HasSelected => Selected is not null;

    /// <inheritdoc/>
    public string ReportTitle => "Devices";

    /// <inheritdoc/>
    public string ReportSlug => "devices";

    /// <summary>Whether the devices are being read.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Reads every device again.</summary>
    public async Task RefreshAsync()
    {
        IsLoading = true;
        IReadOnlyList<DeviceRecord> devices;

        try
        {
            devices = await Task.Run(inventory.ListAll);
        }
        finally
        {
            IsLoading = false;
        }

        var selected = Selected?.Device.InstanceId;
        _all = [.. devices.Select(d => new DeviceRow(d)).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)];
        Apply();
        Selected = _all.FirstOrDefault(r => r.Device.InstanceId == selected);

        OnPropertyChanged(nameof(Leftovers));
        OnPropertyChanged(nameof(LeftoversText));
        OnPropertyChanged(nameof(CanClearLeftovers));

        var present = _all.Count(r => r.Device.IsPresent);
        var problems = _all.Count(r => r.HasProblem);
        Summary = $"{present} devices connected · {(problems == 0 ? "none with problems" : problems == 1 ? "1 with a problem" : $"{problems} with problems")} · {_all.Count - present} remembered but not connected";
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Devices",
        "Every device Windows has, as Device Manager lists them.",
        ["Name", "Kind", "Manufacturer", "Status", "Driver", "Connected by", "Device id"],
        [.. Groups.SelectMany(g => g).Select(r => (IReadOnlyList<string>)[r.Name, r.Kind, r.Manufacturer, r.Status, r.DriverText, r.Connection, r.Device.InstanceId])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    partial void OnSearchChanged(string value) => Apply();

    partial void OnGroupIndexChanged(int value) => Apply();

    partial void OnShowDisconnectedChanged(bool value) => Apply();

    partial void OnProblemsOnlyChanged(bool value) => Apply();

    private void Apply()
    {
        var text = Search.Trim();

        var rows = _all.Where(r =>
            (ShowDisconnected || r.Device.IsPresent)
            && (!ProblemsOnly || r.HasProblem)
            && (text.Length == 0
                || r.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || r.Manufacturer.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || r.Kind.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || r.Device.InstanceId.Contains(text, StringComparison.OrdinalIgnoreCase)));

        Func<DeviceRow, string> key = GroupIndex switch
        {
            1 => r => r.Manufacturer,
            2 => r => r.Connection,
            3 => r => r.Status,
            4 => _ => "Every device",
            _ => r => r.Kind,
        };

        Groups.Clear();

        foreach (var group in rows.GroupBy(key).OrderBy(g => g.Key == "Working" ? 1 : 0).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            Groups.Add(new DeviceGroup(group.Key, group));
        }
    }
}
