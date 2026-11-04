using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Devices;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Devices;

/// <summary>The Bluetooth page: every paired device, its battery and history, rename and forget.</summary>
/// <remarks>
/// A rename is an ordinary batch: previewed, journaled, undone from History.
/// Forgetting is not, because nothing can put a pairing back; the view asks
/// for it one device at a time, after saying so.
/// </remarks>
public sealed partial class BluetoothViewModel : ObservableObject, IReportable
{
    private readonly IDeviceInventory _devices;
    private readonly IBluetoothPairing _pairing;
    private List<BluetoothRow> _all = [];
    private bool _loaded;

    /// <summary>Creates the page.</summary>
    public BluetoothViewModel(IDeviceInventory devices, IBluetoothPairing pairing)
    {
        _devices = devices;
        _pairing = pairing;
    }

    /// <summary>The devices the filter lets through, most recently connected first.</summary>
    public ObservableCollection<BluetoothRow> Rows { get; } = [];

    /// <summary>Narrows the list to names and addresses that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>What the list holds, or what the last action did.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>The device whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial BluetoothRow? Selected { get; set; }

    /// <summary>Whether a device's details are shown.</summary>
    public bool HasDetails => Selected is not null;

    /// <summary>Whether no device is paired at all.</summary>
    public bool IsEmpty => _loaded && _all.Count == 0;

    /// <inheritdoc/>
    public string ReportTitle => "Bluetooth devices";

    /// <inheritdoc/>
    public string ReportSlug => "bluetooth";

    /// <summary>Reads the first time the page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads every paired device again.</summary>
    public async Task RefreshAsync(string? status = null)
    {
        IsBusy = true;

        try
        {
            var records = await Task.Run(() => _devices.List(BluetoothDevices.Buses));
            var selected = Selected?.Device.Address;

            _all = [.. BluetoothDevices.Group(records).Select(d => new BluetoothRow(d))];
            _loaded = true;
            ApplyFilter();

            Selected = Rows.FirstOrDefault(r => r.Device.Address == selected);
            Status = status ?? (_all.Count == 1 ? "1 paired device" : $"{_all.Count} paired devices");
            OnPropertyChanged(nameof(IsEmpty));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The batch that renames the selected device.</summary>
    /// <exception cref="ArgumentException">The name is empty or too long.</exception>
    public BatchPlan PlanRename(string newName) =>
        Selected is { } row ? BluetoothDevices.PlanRename(row.Device, newName) : BatchPlan.Empty;

    /// <summary>Forgets the selected device and reads again. Cannot be undone.</summary>
    public async Task ForgetSelectedAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var problem = await _pairing.ForgetAsync(row.Device);

        await RefreshAsync(problem ?? $"{row.Name} was forgotten. To use it again, pair it from its own pairing mode.");
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Paired devices",
        "Battery is shown only for devices that report it, and only as of their last connection. Windows does not tell other programs which audio codec a device uses.",
        ["Device", "Address", "Kind", "Can do", "Battery", "Paired", "Last connected"],
        [
            .. Rows.Select(r => (IReadOnlyList<string>)
            [
                r.Name, r.Device.DisplayAddress, r.KindText, r.RolesText, r.BatteryText,
                Report.Date(r.Device.PairedUtc), Report.Date(r.Device.LastConnectedUtc),
            ]),
        ]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        CsvTable(),
        new(
            "Services and drivers",
            "Every device node Windows installed for the devices above.",
            ["Device", "Part", "Driver", "Instance id"],
            [.. Rows.SelectMany(r => r.Parts.Select(p => (IReadOnlyList<string>)[r.Name, p.Title, p.DriverText, p.InstanceId]))]),
    ];

    partial void OnSearchChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var row in _all)
        {
            if (text.Length == 0
                || row.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.Device.DisplayAddress.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.Device.Address.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                Rows.Add(row);
            }
        }
    }
}

/// <summary>One paired device as a row, with its parts for the details pane.</summary>
public sealed class BluetoothRow(BluetoothDevice device)
{
    /// <summary>The device.</summary>
    public BluetoothDevice Device { get; } = device;

    /// <summary>What Windows calls it.</summary>
    public string Name => Device.Name;

    /// <summary>What to search the web for.</summary>
    public string SearchQuery => $"{Device.Name} Bluetooth";

    /// <summary>Classic or Low Energy.</summary>
    public string KindText => Device.IsLowEnergy ? "Bluetooth LE" : "Bluetooth";

    /// <summary>What it does, in words.</summary>
    public string RolesText
    {
        get
        {
            var words = new List<string>();
            var roles = Device.Roles;

            if (roles.HasFlag(DeviceRole.Audio)) words.Add("Audio");
            if (roles.HasFlag(DeviceRole.Keyboard)) words.Add("Keyboard");
            if (roles.HasFlag(DeviceRole.Pointer)) words.Add("Pointer");
            if (roles.HasFlag(DeviceRole.Network)) words.Add("Network");
            if (roles.HasFlag(DeviceRole.Other)) words.Add("Other");

            return words.Count == 0 ? "Device" : string.Join(" · ", words);
        }
    }

    /// <summary>"80%", or a dash when it reports none.</summary>
    public string BatteryText => Device.BatteryPercent is { } level ? $"{level}%" : "—";

    /// <summary>How the battery is drawn: low is a warning.</summary>
    public StateTone BatteryTone => Device.BatteryPercent switch
    {
        null => StateTone.Muted,
        <= 15 => StateTone.Negative,
        <= 30 => StateTone.Caution,
        _ => StateTone.Positive,
    };

    /// <summary>When it was paired.</summary>
    public string PairedText => Date(Device.PairedUtc);

    /// <summary>When it was last connected.</summary>
    public string LastConnectedText => Date(Device.LastConnectedUtc);

    /// <summary>Its nodes, for the details pane.</summary>
    public IReadOnlyList<UsbPartRow> Parts => [.. Device.Parts.Select(p => new UsbPartRow(p))];

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => Name;

    private static string Date(DateTimeOffset? at) => at is { } value ? value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "not recorded";
}
