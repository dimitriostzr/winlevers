using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Power;
using WinLevers.Core.Settings;
using WinLevers.Presentation.Reporting;

namespace WinLevers.Presentation.Power;

/// <summary>One side of a power setting, plugged in or on battery: what it is now and what it is to be.</summary>
public sealed partial class PowerChoice : ObservableObject
{
    internal PowerChoice(PowerSetting setting, bool pluggedIn, uint? now, uint? chosen = null)
    {
        Setting = setting;
        PluggedIn = pluggedIn;
        Now = now;

        // A value set outside WinLevers, such as 7 minutes, or one a profile
        // carries, is offered too, so the box can show it and keeping it is
        // a choice.
        var options = setting.Options.ToList();

        foreach (var extra in new[] { now, chosen })
        {
            if (extra is { } value && options.All(o => o.Value != value) && (setting.Accepts(value) || value == now))
            {
                options.Add(new PowerOption(value, setting.LabelFor(value)));
            }
        }

        Options = options;
        Labels = [.. options.Select(o => o.Label)];
        Index = (chosen ?? now) is { } current ? options.FindIndex(o => o.Value == current) : -1;
        _built = true;
    }

    private readonly bool _built;
    private int _lastChosen = -1;

    /// <summary>Whether the user chose a value since the row was made.</summary>
    public bool Touched { get; private set; }

    /// <summary>The setting.</summary>
    public PowerSetting Setting { get; }

    /// <summary>Plugged in or on battery.</summary>
    public bool PluggedIn { get; }

    /// <summary>The value in the plan now, or null when this PC does not have the setting.</summary>
    public uint? Now { get; }

    /// <summary>The values offered.</summary>
    public IReadOnlyList<PowerOption> Options { get; }

    /// <summary>The labels, for the box.</summary>
    /// <remarks>
    /// One List, made once: a dropdown handed a new collection each time it
    /// asks, or a read-only one Windows cannot see as a list, fails when a
    /// row's box is reused for another row after the page is read again.
    /// </remarks>
    public List<string> Labels { get; }

    /// <summary>Which option is chosen, -1 for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged), nameof(Value))]
    public partial int Index { get; set; }

    /// <summary>Whether this PC has the setting.</summary>
    public bool IsAvailable => Now is not null;

    // A box that is reused for another row clears its selection on the way;
    // that -1 is not a choice, and the row keeps the value it had.
    partial void OnIndexChanged(int value)
    {
        if (value == -1 && _built && _lastChosen >= 0)
        {
            Index = _lastChosen;
            return;
        }

        if (_built && value != _lastChosen)
        {
            Touched = true;
        }

        _lastChosen = value;
    }

    /// <summary>The chosen value, or null.</summary>
    public uint? Value => Index >= 0 && Index < Options.Count ? Options[Index].Value : null;

    /// <summary>Whether the choice differs from what the plan holds now.</summary>
    public bool IsChanged => IsAvailable && Value is { } value && value != Now;

    /// <summary>The value now, in words.</summary>
    public string NowText => Setting.LabelFor(Now);

}

/// <summary>A power setting as a row: plugged in, and on battery.</summary>
public sealed class PowerRow(PowerSetting setting, PowerChoice pluggedIn, PowerChoice onBattery)
{
    /// <summary>The setting.</summary>
    public PowerSetting Setting { get; } = setting;

    /// <summary>Plugged in.</summary>
    public PowerChoice PluggedIn { get; } = pluggedIn;

    /// <summary>On battery.</summary>
    public PowerChoice OnBattery { get; } = onBattery;

    /// <summary>Whether this PC has the setting at all.</summary>
    public bool IsAvailable => PluggedIn.IsAvailable || OnBattery.IsAvailable;

    /// <summary>A heading over the first row of each group, empty otherwise.</summary>
    public string GroupTitle { get; init; } = string.Empty;
}

/// <summary>The Power page: the power plan in use, plugged in and on battery, changed as one previewed, journaled, undoable batch.</summary>
public sealed partial class PowerViewModel(ISettingStore store) : ObservableObject, IReportable
{
    /// <summary>Every setting, by group.</summary>
    public ObservableCollection<PowerRow> Rows { get; } = [];

    /// <summary>What is chosen and what is not on this PC.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string ReportTitle => "Power settings";

    /// <inheritdoc/>
    public string ReportSlug => "power";

    /// <summary>Reads every setting from the plan in use; any choice not applied is dropped.</summary>
    public void Refresh()
    {
        Rows.Clear();
        string? group = null;

        foreach (var setting in PowerCatalog.All)
        {
            var row = new PowerRow(
                setting,
                new PowerChoice(setting, true, PowerPlanner.Read(store, setting, true)),
                new PowerChoice(setting, false, PowerPlanner.Read(store, setting, false)))
            {
                GroupTitle = setting.Group != group ? setting.Group.ToUpperInvariant() : string.Empty,
            };

            group = setting.Group;
            row.PluggedIn.PropertyChanged += (_, _) => Describe();
            row.OnBattery.PropertyChanged += (_, _) => Describe();
            Rows.Add(row);
        }

        Describe();
    }

    /// <summary>The choices that differ from the plan.</summary>
    public IReadOnlyList<PowerChange> Changes =>
        [.. Rows.SelectMany(r => new[] { r.PluggedIn, r.OnBattery }).Where(c => c.IsChanged).Select(c => new PowerChange(c.Setting, c.PluggedIn, c.Value!.Value))];

    /// <summary>Whether anything is chosen to change.</summary>
    public bool HasChanges => Changes.Count > 0;

    /// <summary>The batch that makes the chosen changes.</summary>
    public BatchPlan Plan() => PowerPlanner.Plan(Changes, store);

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Power settings",
        "The power plan in use, plugged in and on battery.",
        ["Setting", "Group", "Plugged in", "On battery"],
        [.. Rows.Select(r => (IReadOnlyList<string>)[r.Setting.Name, r.Setting.Group, r.PluggedIn.NowText, r.OnBattery.NowText])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];

    private void Describe()
    {
        var changes = Changes.Count;
        var missing = Rows.Count(r => !r.IsAvailable);
        Status = (changes == 0 ? "Nothing changed yet" : changes == 1 ? "1 change chosen" : $"{changes} changes chosen")
            + (missing == 0 ? string.Empty : $" · {missing} not on this PC");
        OnPropertyChanged(nameof(HasChanges));
    }
}
