using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Devices;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Devices;

/// <summary>The USB history page: every gadget ever plugged in, and the ones worth a second look.</summary>
/// <remarks>Reads only. Nothing on this page changes the machine.</remarks>
public sealed partial class UsbHistoryViewModel : ObservableObject
{
    /// <summary>The area name the last check is stored under.</summary>
    public const string Area = "usb";

    private readonly IDeviceInventory _devices;
    private readonly ILastCheckStore _checks;
    private readonly TimeProvider _clock;
    private readonly Notifications.AppNotifier _notifier;
    private List<UsbDeviceRow> _all = [];
    private bool _loaded;

    /// <summary>Creates the page.</summary>
    public UsbHistoryViewModel(IDeviceInventory devices, ILastCheckStore checks, TimeProvider? clock = null, Notifications.AppNotifier? notifier = null)
    {
        _devices = devices;
        _checks = checks;
        _clock = clock ?? TimeProvider.System;
        _notifier = notifier ?? Notifications.AppNotifier.None;
    }

    /// <summary>The gadgets the filters let through, most recently connected first.</summary>
    public ObservableCollection<UsbDeviceRow> Rows { get; } = [];

    /// <summary>Narrows the list to names, makers and USB ids that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether only gadgets connected now are shown.</summary>
    [ObservableProperty]
    public partial bool OnlyConnected { get; set; }

    /// <summary>Whether only keyboards and pointing devices are shown.</summary>
    [ObservableProperty]
    public partial bool OnlyInput { get; set; }

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>What the list holds.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Gadgets that can type and are new, or that type and store at once, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAlert))]
    public partial string Alert { get; set; } = string.Empty;

    /// <summary>The note about the previous visit, or empty.</summary>
    [ObservableProperty]
    public partial string SinceText { get; set; } = string.Empty;

    /// <summary>The gadget whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial UsbDeviceRow? Selected { get; set; }

    /// <summary>Whether there is something worth a second look.</summary>
    public bool HasAlert => Alert.Length > 0;

    /// <summary>Whether a gadget's details are shown.</summary>
    public bool HasDetails => Selected is not null;

    /// <summary>Reads the first time the page is opened.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads every device again and compares with the previous visit.</summary>
    public async Task RefreshAsync()
    {
        IsBusy = true;
        Status = "Reading the devices Windows has set up…";

        try
        {
            var records = await Task.Run(() => _devices.List(UsbHistory.Buses));
            var devices = UsbHistory.Group(records);
            var previous = _checks.Get(Area);
            _checks.Set(Area, _clock.GetUtcNow());

            var newKeyboards = previous is { } since ? UsbHistory.NewKeyboards(devices, since) : [];
            var newKeys = newKeyboards.Select(d => d.Key).ToHashSet();

            _all = [.. devices.Select(d => new UsbDeviceRow(d, previous is { } at && d.FirstConnectedUtc > at, newKeys.Contains(d.Key)))];

            var alerts = new List<string>();

            if (newKeyboards.Count > 0)
            {
                alerts.Add($"{Count(newKeyboards.Count, "device that can type was", "devices that can type were")} plugged in for the first time since your last visit: "
                    + string.Join(", ", newKeyboards.Select(d => d.Name))
                    + ". If you did not plug in a keyboard, unplug it: a device that types can run commands on this PC.");
            }

            var disguised = devices.Where(d => d.IsKeyboardInDisguise).ToList();

            if (disguised.Count > 0)
            {
                alerts.Add($"{Count(disguised.Count, "device acts", "devices act")} as a keyboard and as a drive or network adapter at once, which ordinary keyboards never do: "
                    + string.Join(", ", disguised.Select(d => d.Name)) + ".");
            }

            Alert = string.Join(" ", alerts);

            if (HasAlert)
            {
                _notifier.Notify(Notifications.NotifyTopic.NewKeyboard, "A new device that can type", Alert);
            }
            SinceText = previous is { } last
                ? $"Compared with your last visit, {last.ToLocalTime():d MMM yyyy HH:mm}."
                : "First visit: from now on, devices first plugged in between visits are marked new.";
            _loaded = true;
            ApplyFilter();
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnOnlyConnectedChanged(bool value) => ApplyFilter();

    partial void OnOnlyInputChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        var text = Search.Trim();

        Rows.Clear();

        foreach (var row in _all)
        {
            if ((OnlyConnected && !row.Device.IsPresent)
                || (OnlyInput && (row.Device.Roles & (DeviceRole.Keyboard | DeviceRole.Pointer)) == 0)
                || (text.Length > 0 && !row.Matches(text)))
            {
                continue;
            }

            Rows.Add(row);
        }

        var connected = _all.Count(r => r.Device.IsPresent);
        var typing = _all.Count(r => r.Device.Roles.HasFlag(DeviceRole.Keyboard));
        Status = $"{Count(_all.Count, "device", "devices")} seen · {connected} connected now · {typing} can type";

        if (Selected is not null && !Rows.Contains(Selected))
        {
            Selected = null;
        }
    }

    private static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
}

/// <summary>One gadget as a row, with its parts for the details pane.</summary>
public sealed class UsbDeviceRow
{
    /// <summary>Creates the row.</summary>
    public UsbDeviceRow(UsbDevice device, bool isNew, bool isNewKeyboard)
    {
        Device = device;
        IsNew = isNew;
        IsNewKeyboard = isNewKeyboard;
    }

    /// <summary>The gadget.</summary>
    public UsbDevice Device { get; }

    /// <summary>Whether it was first plugged in since the previous visit.</summary>
    public bool IsNew { get; }

    /// <summary>Whether it is new and can type.</summary>
    public bool IsNewKeyboard { get; }

    /// <summary>Whether it deserves a second look.</summary>
    public bool NeedsLook => IsNewKeyboard || Device.IsKeyboardInDisguise;

    /// <summary>What to call it.</summary>
    public string Name => Device.Name;

    /// <summary>What to search the web for: its name and its USB id.</summary>
    public string SearchQuery => Device.UsbId is { } id ? $"{Device.Name} USB {id}" : $"{Device.Name} USB";

    /// <summary>What it can do, in words.</summary>
    public string RolesText
    {
        get
        {
            var words = new List<string>();
            var roles = Device.Roles;

            if (roles.HasFlag(DeviceRole.Keyboard)) words.Add("Keyboard");
            if (roles.HasFlag(DeviceRole.Pointer)) words.Add("Pointer");
            if (roles.HasFlag(DeviceRole.Storage)) words.Add("Storage");
            if (roles.HasFlag(DeviceRole.Network)) words.Add("Network");
            if (roles.HasFlag(DeviceRole.Audio)) words.Add("Audio");
            if (roles.HasFlag(DeviceRole.Camera)) words.Add("Camera");
            if (roles.HasFlag(DeviceRole.Other)) words.Add("Other");

            return words.Count == 0 ? "USB device" : string.Join(" · ", words);
        }
    }

    /// <summary>Who made it, or its USB id when its drivers do not say.</summary>
    public string MakerText => Device.Manufacturer ?? (Device.UsbId is { } id ? $"USB {id}" : "—");

    /// <summary>When it was first plugged in.</summary>
    public string FirstText => Date(Device.FirstConnectedUtc);

    /// <summary>When it was last plugged in.</summary>
    public string LastText => Device.IsPresent ? "Connected now" : Date(Device.LastConnectedUtc);

    /// <summary>Connected or not, in a word.</summary>
    public string PresenceLabel => Device.IsPresent ? "Connected" : "Not connected";

    /// <summary>How the presence word is drawn.</summary>
    public StateTone PresenceTone => Device.IsPresent ? StateTone.Positive : StateTone.Muted;

    /// <summary>Why it deserves a second look, or empty.</summary>
    public string WarningText => Device.IsKeyboardInDisguise
        ? "Acts as a keyboard and as a drive or network adapter at once. Ordinary keyboards never do; attack tools that type commands do."
        : IsNewKeyboard
            ? "Can type, and was plugged in for the first time since your last visit. If you did not plug in a keyboard, unplug it."
            : string.Empty;

    /// <summary>Every date on record, in one line.</summary>
    public string DatesText =>
        $"First plugged in {Date(Device.FirstConnectedUtc)} · last connected {Date(Device.LastConnectedUtc)} · last removed {Date(Device.LastRemovedUtc)}";

    /// <summary>The device nodes Windows installed for it.</summary>
    public IReadOnlyList<UsbPartRow> Parts => [.. Device.Interfaces.Select(i => new UsbPartRow(i))];

    /// <summary>Whether a filter word matches it.</summary>
    public bool Matches(string text) =>
        Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || MakerText.Contains(text, StringComparison.OrdinalIgnoreCase)
        || Device.Interfaces.Any(i => i.InstanceId.Contains(text, StringComparison.OrdinalIgnoreCase)
                                      || i.Name.Contains(text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => Name;

    private static string Date(DateTimeOffset? at) => at is { } value ? value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "not recorded";
}

/// <summary>One device node of a gadget, for the details pane.</summary>
/// <param name="Node">The node.</param>
public sealed record UsbPartRow(DeviceRecord Node)
{
    /// <summary>Its name and class.</summary>
    public string Title => Node.Class is { } cls ? $"{Node.Name} ({cls})" : Node.Name;

    /// <summary>Its driver, and who published it.</summary>
    public string DriverText => Node.Service is null && Node.DriverProvider is null
        ? "No driver recorded"
        : $"Driver {Node.Service ?? "?"} · {Node.DriverProvider ?? "unknown publisher"} {Node.DriverVersion}".TrimEnd();

    /// <summary>Windows' id for it.</summary>
    public string InstanceId => Node.InstanceId;
}
