using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Firewall;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Devices;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Network;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.Updates;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Home;

/// <summary>One number on Home, with what it counts and where it leads.</summary>
/// <param name="Label">What it counts, in sentence case.</param>
/// <param name="Value">The number or word.</param>
/// <param name="Caption">A line of context under it.</param>
/// <param name="Glyph">An icon that carries the status as well as the colour does.</param>
/// <param name="Tone">The status, which colours only the icon.</param>
/// <param name="Target">The page it opens.</param>
public sealed record HomeTile(string Label, string Value, string Caption, string Glyph, StateTone Tone, LensKind Target);

/// <summary>Something on Home that needs a look, with the page to look at it on.</summary>
/// <param name="Title">What it is.</param>
/// <param name="Detail">Why it matters.</param>
/// <param name="Glyph">Warning or information icon.</param>
/// <param name="Tone">How serious.</param>
/// <param name="Action">The button's label.</param>
/// <param name="Target">The page the button opens.</param>
public sealed record AttentionItem(string Title, string Detail, string Glyph, StateTone Tone, string Action, LensKind Target);

/// <summary>One thing that happened, for Home's timeline.</summary>
/// <param name="AtUtc">When.</param>
/// <param name="Title">What.</param>
/// <param name="Detail">How it went.</param>
/// <param name="Glyph">Update or change icon.</param>
/// <param name="Tone">Its result.</param>
public sealed record ActivityItem(DateTimeOffset AtUtc, string Title, string Detail, string Glyph, StateTone Tone)
{
    /// <summary>"Today 13:10", "Yesterday 09:02" or the date.</summary>
    public string WhenText
    {
        get
        {
            var local = AtUtc.ToLocalTime();
            var days = (DateTimeOffset.Now.Date - local.Date).Days;

            return days switch
            {
                0 => $"Today {local:HH:mm}",
                1 => $"Yesterday {local:HH:mm}",
                _ => local.ToString("d MMM HH:mm", CultureInfo.CurrentCulture),
            };
        }
    }
}

/// <summary>The Home page: what is running, what needs attention, and what changed, across the whole app.</summary>
/// <remarks>
/// Built from the same view models the pages use, so Home and the pages
/// cannot disagree, and it reads only what is quick: the firewall and the
/// sockets, the journal, the update log and Bluetooth. Checking for updates
/// asks winget and Windows Update and takes a while, so Home only offers it.
/// Status is never colour alone: every tile and item has an icon and words.
/// </remarks>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly UpdatesViewModel _updates;
    private readonly IUpdateLog _log;
    private readonly FirewallViewModel _firewall;
    private readonly HistoryViewModel _history;
    private readonly BluetoothViewModel _bluetooth;
    private readonly ExposureViewModel? _exposure;
    private readonly TimeProvider _clock;
    private readonly Features _features;

    /// <summary>Creates the page over the areas it summarises.</summary>
    /// <remarks>An area the user turned off is neither read nor shown here.</remarks>
    public HomeViewModel(
        UpdatesViewModel updates,
        IUpdateLog log,
        FirewallViewModel firewall,
        HistoryViewModel history,
        BluetoothViewModel bluetooth,
        ExposureViewModel? exposure = null,
        TimeProvider? clock = null,
        Features? features = null)
    {
        _updates = updates;
        _log = log;
        _firewall = firewall;
        _history = history;
        _bluetooth = bluetooth;
        _exposure = exposure;
        _clock = clock ?? TimeProvider.System;
        _features = features ?? new Features();

        // Live while an update run goes on, whichever page started it.
        _updates.PropertyChanged += OnUpdatesChanged;
    }

    /// <summary>The numbers across the top.</summary>
    public ObservableCollection<HomeTile> Tiles { get; } = [];

    /// <summary>What needs a look, most serious first.</summary>
    public ObservableCollection<AttentionItem> Attention { get; } = [];

    /// <summary>The ways into this PC from another one, with whether each is open: SSH, Remote Desktop and the like.</summary>
    public ObservableCollection<ServiceCard> RemoteAccess { get; } = [];

    /// <summary>The names of the servers Home lists under remote access.</summary>
    public static IReadOnlyList<string> RemoteAccessNames { get; } =
        ["SSH", "Remote Desktop", "File sharing (SMB)", "PowerShell remoting (WinRM)", "VNC", "Telnet"];

    /// <summary>Whether the remote-access list has been read.</summary>
    public bool HasRemoteAccess => RemoteAccess.Count > 0;

    /// <summary>Updates and changes, newest first.</summary>
    public ObservableCollection<ActivityItem> Activity { get; } = [];

    /// <summary>The last few batches of changes, newest first.</summary>
    public ObservableCollection<BatchRowViewModel> RecentChanges { get; } = [];

    /// <summary>"Good afternoon" and the time of day's like.</summary>
    public string Greeting => _clock.GetLocalNow().Hour switch
    {
        < 5 => "Good evening",
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening",
    };

    /// <summary>The machine's name.</summary>
    public string MachineName { get; init; } = Environment.MachineName;

    /// <summary>A line under the greeting: the state of things in a sentence.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    /// <summary>Whether nothing needs a look.</summary>
    public bool AllClear => Attention.Count == 0;

    /// <summary>Whether nothing has happened yet to show in the timeline.</summary>
    public bool NoActivity => Activity.Count == 0;

    /// <summary>Whether updates are being installed now.</summary>
    public bool IsUpdating => _updates.IsUpdating;

    /// <summary>Whether anything is under way.</summary>
    public bool IsBusy => _updates.IsUpdating || _updates.IsChecking;

    /// <summary>Whether a check for updates can start: nothing is under way.</summary>
    public bool CanCheck => !IsBusy;

    /// <summary>What is happening now, in words.</summary>
    public string ActivityText => _updates.IsUpdating ? _updates.Status
        : _updates.IsChecking ? "Checking for updates…"
        : "Nothing is running.";

    /// <summary>How far the update run has got, 0 to 100.</summary>
    public double ActivityPercent => _updates.Percent;

    /// <summary>What the last check for updates found.</summary>
    public string UpdatesText => !_updates.HasChecked
        ? "Not checked since WinLevers opened."
        : _updates.Status;

    /// <summary>How many of the available updates are new major versions, in words, or empty.</summary>
    public string MajorText
    {
        get
        {
            var major = MajorCount;
            return !_updates.HasChecked || major == 0 ? string.Empty
                : major == 1 ? "1 is a new major version." : $"{major} are new major versions.";
        }
    }

    /// <summary>The last update WinLevers ran, or empty.</summary>
    [ObservableProperty]
    public partial string LastUpdateText { get; set; } = string.Empty;

    /// <summary>The last seven days of updates, in words.</summary>
    [ObservableProperty]
    public partial string WeekText { get; set; } = string.Empty;

    /// <summary>The firewall's state, in words.</summary>
    public string FirewallText => _firewall.StateText;

    /// <summary>Whether the firewall is off for any network.</summary>
    public bool FirewallWarning => _firewall.IsPartlyOff;

    /// <summary>How many firewall packages are applied.</summary>
    public string PackagesText => $"{AppliedPackages} of {_firewall.Packages.Count} firewall packages applied.";

    /// <summary>Bluetooth devices that need charging, or a summary.</summary>
    [ObservableProperty]
    public partial string DevicesText { get; set; } = string.Empty;

    /// <summary>Whether a Bluetooth device is low on battery.</summary>
    [ObservableProperty]
    public partial bool DevicesWarning { get; set; }

    /// <summary>Whether nothing has been changed yet.</summary>
    public bool NoChanges => RecentChanges.Count == 0;

    /// <summary>Whether the Updates page is on, so Home offers its check.</summary>
    public bool ShowUpdates => _features.IsOn(LensKind.Updates);

    /// <summary>Whether the update log is on, so Home links to it.</summary>
    public bool ShowUpdateLog => _features.IsOn(LensKind.UpdateLog);

    /// <summary>Whether System is on, so Home shows the live charts.</summary>
    public bool ShowSystem => _features.IsOn(LensKind.SystemInfo);

    private bool FirewallOn => _features.IsOn(AppSection.Firewall);

    private bool BluetoothOn => _features.IsOn(LensKind.Bluetooth);

    private bool UpdatesOn => _features.IsOn(AppSection.Updates);

    private int MajorCount => _updates.Rows.Count(r => r.Gap == VersionGap.Major && !r.IsHeld);

    private int AppliedPackages => _firewall.Packages.Count(p => p.State == PackageState.Applied);

    /// <summary>Reads the quick things again; done every time Home is shown.</summary>
    public async Task RefreshAsync()
    {
        _history.Refresh();
        RecentChanges.Clear();

        foreach (var batch in _history.Batches.Take(5))
        {
            RecentChanges.Add(batch);
        }

        DescribeLog();

        if (FirewallOn)
        {
            await (_exposure is not null ? _exposure.RefreshAsync() : _firewall.RefreshAsync());
        }

        if (BluetoothOn)
        {
            await _bluetooth.ShowAsync();
        }

        DescribeDevices();
        Rebuild();

        OnPropertyChanged(string.Empty);
    }

    /// <summary>Asks winget and Windows Update, for the button on Home.</summary>
    public async Task CheckForUpdatesAsync()
    {
        await _updates.RefreshAsync();
        Rebuild();
    }

    private void OnUpdatesChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsUpdating));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanCheck));
        OnPropertyChanged(nameof(ActivityText));
        OnPropertyChanged(nameof(ActivityPercent));
        OnPropertyChanged(nameof(UpdatesText));
        OnPropertyChanged(nameof(MajorText));

        if (e.PropertyName == nameof(UpdatesViewModel.IsUpdating) && !_updates.IsUpdating)
        {
            DescribeLog();
            Rebuild();
        }
    }

    private void Rebuild()
    {
        BuildTiles();
        BuildRemoteAccess();
        BuildAttention();

        // Built for every area, then thinned: a tile or an item whose page
        // is off would open nothing.
        DropOff(Tiles, t => t.Target);
        DropOff(Attention, a => a.Target);

        BuildActivity();
        BuildSummary();
        OnPropertyChanged(nameof(AllClear));
        OnPropertyChanged(nameof(NoActivity));
        OnPropertyChanged(nameof(HasRemoteAccess));
    }

    private void BuildTiles()
    {
        Tiles.Clear();

        var pending = _updates.Rows.Count(r => !r.IsHeld);
        Tiles.Add(_updates.HasChecked
            ? new HomeTile("Updates available", pending.ToString(CultureInfo.CurrentCulture),
                MajorCount > 0 ? $"{MajorCount} major" : pending == 0 ? "All up to date" : "No major versions",
                pending == 0 ? "" : "", pending == 0 ? StateTone.Positive : MajorCount > 0 ? StateTone.Caution : StateTone.Neutral, LensKind.Updates)
            : new HomeTile("Updates available", "—", "Not checked yet", "", StateTone.Muted, LensKind.Updates));

        var off = FirewallProfiles.All & ~_firewall.State.On;
        Tiles.Add(new HomeTile("Firewall",
            off == FirewallProfiles.None ? "On" : "Partly off",
            $"{AppliedPackages} of {_firewall.Packages.Count} packages applied",
            off == FirewallProfiles.None ? "" : "",
            off == FirewallProfiles.None ? StateTone.Positive : StateTone.Negative,
            LensKind.FirewallExposure));

        if (_exposure is { HasLoaded: true } exposure)
        {
            var reachable = exposure.Services.Where(s => s.IsReachable).Select(s => s.Service.Name).ToList();
            Tiles.Add(new HomeTile("Reachable servers", reachable.Count.ToString(CultureInfo.CurrentCulture),
                reachable.Count == 0 ? $"of {exposure.Services.Count} checked" : string.Join(", ", reachable),
                reachable.Count == 0 ? "" : "", reachable.Count == 0 ? StateTone.Positive : StateTone.Caution, LensKind.FirewallExposure));

            Tiles.Add(new HomeTile("Programs online", exposure.OnlineCount.ToString(CultureInfo.CurrentCulture),
                exposure.Online.Count == 0 ? "None right now" : string.Join(", ", exposure.Online.Take(2).Select(o => o.Process.Name.Replace(".exe", string.Empty, StringComparison.OrdinalIgnoreCase))),
                "", StateTone.Neutral, LensKind.FirewallConnections));
        }

        var week = _clock.GetUtcNow().AddDays(-7);
        var changes = _history.Batches.Count(b => b.StartedUtc >= week);
        Tiles.Add(new HomeTile("Changes, last 7 days", changes.ToString(CultureInfo.CurrentCulture),
            _history.Batches.FirstOrDefault() is { } last ? $"Last {last.When}" : "None yet",
            "", StateTone.Neutral, LensKind.History));

        var low = _bluetooth.Rows.Count(r => r.Device.BatteryPercent is <= 30);
        Tiles.Add(new HomeTile("Bluetooth low on battery", low.ToString(CultureInfo.CurrentCulture),
            _bluetooth.Rows.Count == 0 ? "No devices paired" : $"of {_bluetooth.Rows.Count} paired",
            low > 0 ? "" : "", low > 0 ? StateTone.Caution : StateTone.Neutral, LensKind.Bluetooth));
    }

    private void DropOff<T>(ObservableCollection<T> items, Func<T, LensKind> target)
    {
        foreach (var item in items.Where(i => !_features.IsOn(target(i))).ToList())
        {
            items.Remove(item);
        }
    }

    private void BuildRemoteAccess()
    {
        RemoteAccess.Clear();

        if (!_features.IsOn(LensKind.FirewallExposure) || _exposure is not { HasLoaded: true } exposure)
        {
            return;
        }

        foreach (var name in RemoteAccessNames)
        {
            if (exposure.Services.FirstOrDefault(s => s.Service.Name == name) is { } card)
            {
                RemoteAccess.Add(card);
            }
        }
    }

    private void BuildAttention()
    {
        Attention.Clear();

        if (_firewall.IsPartlyOff)
        {
            Attention.Add(new AttentionItem("Windows Firewall is off", _firewall.StateText, "", StateTone.Negative, "Open firewall", LensKind.FirewallExposure));
        }

        foreach (var service in _exposure?.Services.Where(s => s.IsReachable) ?? [])
        {
            Attention.Add(new AttentionItem($"{service.Service.Name} can be reached", $"{service.StateText}. {service.Service.Why}",
                "", StateTone.Caution, "See who", LensKind.FirewallExposure));
        }

        var failed = _log.Read().Where(e => e.FinishedUtc >= _clock.GetUtcNow().AddDays(-7) && e.Status == UpdateStatus.Failed).ToList();

        if (failed.Count > 0)
        {
            Attention.Add(new AttentionItem(failed.Count == 1 ? "1 update failed this week" : $"{failed.Count} updates failed this week",
                string.Join(", ", failed.Select(f => f.Name).Distinct().Take(4)), "", StateTone.Caution, "Open log", LensKind.UpdateLog));
        }

        if (_updates.HasChecked && MajorCount > 0)
        {
            Attention.Add(new AttentionItem(MajorCount == 1 ? "A new major version is waiting" : $"{MajorCount} new major versions are waiting",
                "A major version can change how an app works. Read what changed before updating.", "", StateTone.Neutral, "Open updates", LensKind.Updates));
        }

        if (_history.Batches.FirstOrDefault() is { FailCount: > 0 } batch)
        {
            Attention.Add(new AttentionItem("The last batch of changes had failures", batch.Outcome, "", StateTone.Caution, "Open history", LensKind.History));
        }

        if (DevicesWarning)
        {
            Attention.Add(new AttentionItem("A Bluetooth device needs charging", DevicesText, "", StateTone.Neutral, "Open Bluetooth", LensKind.Bluetooth));
        }

        if (!_updates.HasChecked && !_updates.IsChecking)
        {
            Attention.Add(new AttentionItem("Updates not checked yet", "Check now to see what winget and Windows Update have waiting.", "", StateTone.Muted, "Open updates", LensKind.Updates));
        }
    }

    private void BuildActivity()
    {
        var items = (UpdatesOn ? _log.Read() : [])
            .Select(e => new ActivityItem(e.FinishedUtc, e.Name, $"{new UpdateLogRow(e).ResultText} · {new UpdateLogRow(e).VersionText}",
                "", e.Status switch
                {
                    UpdateStatus.Updated or UpdateStatus.Started => StateTone.Positive,
                    UpdateStatus.RestartNeeded => StateTone.Caution,
                    UpdateStatus.Failed => StateTone.Negative,
                    _ => StateTone.Muted,
                }))
            .Concat(_history.Batches.Take(20).Select(b => new ActivityItem(b.StartedUtc, b.Kind == "Revert" ? "Changes undone" : "Changes applied", b.Outcome,
                "", b.FailCount > 0 ? StateTone.Caution : StateTone.Positive)))
            .OrderByDescending(i => i.AtUtc)
            .Take(8);

        Activity.Clear();

        foreach (var item in items)
        {
            Activity.Add(item);
        }
    }

    private void BuildSummary()
    {
        var parts = new List<string>();

        if (FirewallOn)
        {
            parts.Add(_firewall.IsPartlyOff ? "the firewall is partly off" : "the firewall is on");
        }

        if (UpdatesOn && _updates.HasChecked)
        {
            var pending = _updates.Rows.Count(r => !r.IsHeld);
            parts.Add(pending == 0 ? "everything is up to date" : pending == 1 ? "1 update is waiting" : $"{pending} updates are waiting");
        }

        var attention = Attention.Count(a => a.Tone is StateTone.Negative or StateTone.Caution);
        var needs = $"{(attention == 1 ? "1 thing needs" : $"{attention} things need")} a look.";

        // With Firewall and Updates both off there is nothing to lead with.
        if (parts.Count == 0)
        {
            Summary = attention == 0 ? "Nothing needs a look." : needs;
            return;
        }

        var text = string.Join(", ", parts);
        Summary = char.ToUpperInvariant(text[0]) + text[1..] + (attention == 0 ? ", and nothing needs a look." : $". {needs}");
    }

    private void DescribeLog()
    {
        var entries = _log.Read();

        if (entries.Count == 0)
        {
            LastUpdateText = "WinLevers has not updated anything yet.";
            WeekText = string.Empty;
            return;
        }

        var last = entries[^1];
        var row = new UpdateLogRow(last);
        LastUpdateText = $"Last: {last.Name}, {row.ResultText.ToLowerInvariant()} ({row.VersionText}), {row.WhenText}.";

        var week = entries.Where(e => e.FinishedUtc >= _clock.GetUtcNow().AddDays(-7)).ToList();
        var updated = week.Count(e => e.Status is UpdateStatus.Updated or UpdateStatus.RestartNeeded);
        var failed = week.Count(e => e.Status == UpdateStatus.Failed);

        WeekText = week.Count == 0 ? string.Empty
            : $"Last 7 days: {updated} updated" + (failed > 0 ? $", {failed} failed." : ".");
    }

    private void DescribeDevices()
    {
        var low = BluetoothOn ? _bluetooth.Rows.Where(r => r.Device.BatteryPercent is <= 30).ToList() : [];

        DevicesWarning = low.Count > 0;
        DevicesText = low.Count > 0
            ? "Low on battery: " + string.Join(", ", low.Select(r => $"{r.Name} {r.BatteryText}")) + "."
            : _bluetooth.Rows.Count == 0
                ? "No Bluetooth devices paired."
                : _bluetooth.Rows.Count == 1 ? "1 Bluetooth device paired, battery fine." : $"{_bluetooth.Rows.Count} Bluetooth devices paired, batteries fine.";
    }
}
