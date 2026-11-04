using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Tweaks;

/// <summary>A tweak as a row: ticked or not, and whether it is on.</summary>
public sealed partial class TweakRow(Tweak tweak) : ObservableObject
{
    /// <summary>The tweak.</summary>
    public Tweak Tweak { get; } = tweak;

    /// <summary>Whether it is ticked.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; }

    /// <summary>Whether it is in force.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(StateTone))]
    public partial TweakState State { get; set; }

    /// <summary>Whether this PC has what the tweak changes; a service that is not installed is not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(StateTone))]
    public partial bool IsAvailable { get; set; } = true;

    /// <summary>"On", "Off", "Partly on", "Not on this PC".</summary>
    public string StateText => !IsAvailable ? "Not on this PC" : State switch
    {
        TweakState.On => "On",
        TweakState.Partly => "Partly on",
        _ => "Off",
    };

    /// <summary>How the state is drawn.</summary>
    public StateTone StateTone => !IsAvailable ? StateTone.Muted : State switch
    {
        TweakState.On => StateTone.Positive,
        TweakState.Partly => StateTone.Caution,
        _ => StateTone.Muted,
    };

    /// <summary>"Everyone · administrator" for machine tweaks, "You" otherwise, and when it shows.</summary>
    public string Detail => $"{(Tweak.Scope == LeverScope.Machine ? "Everyone · asks for administrator rights" : Tweak.NeedsAdmin ? "You · a policy, so asks for administrator rights" : "You")} · {Tweak.Takes}";

    /// <summary>The values it sets, one per line, for the tooltip.</summary>
    public string ValuesText => string.Join(Environment.NewLine, Tweak.Values.Select(v => v.Describe()));
}

/// <summary>A tweak group under its heading.</summary>
public sealed class TweakGroup(string key, IEnumerable<TweakRow> rows) : List<TweakRow>(rows)
{
    /// <summary>The heading.</summary>
    public string Key { get; } = key;
}

/// <summary>The Tweaks page: a catalogue of well-known Windows tweaks and packages of them, each turned on or off as one previewed, journaled, undoable batch.</summary>
public sealed partial class TweaksViewModel(ISettingStore store) : ObservableObject, IReportable
{
    private readonly List<TweakRow> _all = [.. TweakCatalog.All.Select(t => new TweakRow(t))];

    /// <summary>The tweaks the filters let through, by category.</summary>
    public ObservableCollection<TweakGroup> Groups { get; } = [];

    /// <summary>Every row.</summary>
    public IReadOnlyList<TweakRow> Rows => _all;

    /// <summary>The rows the filters let through, for the select-all box.</summary>
    /// <remarks>
    /// Ticking all ticks only what can be seen, so a filter never hides a
    /// tweak that would then be turned on with the rest.
    /// </remarks>
    public ObservableCollection<TweakRow> VisibleRows { get; } = [];

    /// <summary>"All categories" and then each category, in the catalogue's order.</summary>
    public List<string> Categories { get; } = ["All categories", .. TweakCatalog.All.Select(t => t.Category).Distinct()];

    /// <summary>Narrows to tweaks whose name, description or registry values contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Which of <see cref="Categories"/> is shown; 0 is all.</summary>
    [ObservableProperty]
    public partial int CategoryIndex { get; set; }

    /// <summary>0 every tweak, 1 only those on (or partly on), 2 only those off.</summary>
    [ObservableProperty]
    public partial int StateIndex { get; set; }

    /// <summary>Whether the filters leave nothing to show.</summary>
    public bool IsEmpty => VisibleRows.Count == 0;

    /// <summary>The ready-made packages.</summary>
    public IReadOnlyList<TweakPackage> Packages => TweakCatalog.Packages;

    /// <summary>The counts.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string ReportTitle => "Tweaks";

    /// <inheritdoc/>
    public string ReportSlug => "tweaks";

    /// <summary>Reads every tweak's state.</summary>
    public void Refresh()
    {
        foreach (var row in _all)
        {
            row.State = TweakPlanner.StateOf(row.Tweak, store);
            row.IsAvailable = TweakPlanner.IsAvailable(row.Tweak, store);
        }

        ApplyFilter();
    }

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnCategoryIndexChanged(int value) => ApplyFilter();

    partial void OnStateIndexChanged(int value) => ApplyFilter();

    private void ApplyFilter()
    {
        var text = Search.Trim();
        var category = CategoryIndex > 0 && CategoryIndex < Categories.Count ? Categories[CategoryIndex] : null;

        var visible = _all.Where(r =>
            (category is null || r.Tweak.Category == category)
            && (StateIndex switch
            {
                1 => r.State != TweakState.Off,
                2 => r.State == TweakState.Off,
                _ => true,
            })
            && (text.Length == 0
                || r.Tweak.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || r.Tweak.Description.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || r.ValuesText.Contains(text, StringComparison.OrdinalIgnoreCase))).ToList();

        Groups.Clear();

        foreach (var group in visible.GroupBy(r => r.Tweak.Category))
        {
            Groups.Add(new TweakGroup(group.Key, group));
        }

        VisibleRows.Clear();

        foreach (var row in visible)
        {
            VisibleRows.Add(row);
        }

        var on = _all.Count(r => r.State == TweakState.On);
        Status = visible.Count == _all.Count
            ? $"{on} of {_all.Count} on"
            : $"{on} of {_all.Count} on · {visible.Count} shown";
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Ticks a package's tweaks.</summary>
    public void Tick(TweakPackage package)
    {
        // Every tweak of the package must be visible to be ticked and applied.
        Search = string.Empty;
        CategoryIndex = 0;
        StateIndex = 0;

        foreach (var row in _all)
        {
            row.IsTicked = package.TweakIds.Contains(row.Tweak.Id);
        }

        Status = $"Ticked \"{package.Name}\": {package.TweakIds.Count} tweaks. Turn them on to see exactly what changes.";
    }

    /// <summary>The batch that turns the ticked tweaks on or off.</summary>
    /// <remarks>Only ticked tweaks the filters leave visible: what cannot be seen is not changed.</remarks>
    public BatchPlan Plan(bool on) => TweakPlanner.Plan(VisibleRows.Where(r => r.IsTicked).Select(r => r.Tweak), on, store);

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Tweaks",
        "Every tweak WinLevers offers and whether it is on.",
        ["Tweak", "Category", "State", "For", "What it sets"],
        [.. _all.Select(r => (IReadOnlyList<string>)[r.Tweak.Name, r.Tweak.Category, r.StateText, r.Tweak.Scope == LeverScope.Machine ? "Everyone" : "You", r.ValuesText.Replace(Environment.NewLine, "; ")])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() => [CsvTable()];
}

/// <summary>One value in an imported .reg file: where, what it is now, and what the file sets.</summary>
public sealed record RegEntryRow(RegEntry Entry, RegistryValue? Current)
{
    /// <summary>"HKCU\Software\Test\Name".</summary>
    public string Where => $@"{(Entry.Hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU")}\{Entry.Key}\{(Entry.Name.Length == 0 ? "(Default)" : Entry.Name)}";

    /// <summary>What is there now.</summary>
    public string Now => ValueText.Of(Current);

    /// <summary>What the file sets.</summary>
    public string New => Entry.Value is null ? "deleted" : ValueText.Of(Entry.Value);

    /// <summary>Whether applying it changes anything.</summary>
    public bool Changes => !Equals(Current, Entry.Value);

    /// <summary>"Changes" or "Already set".</summary>
    public string Effect => Changes ? (Entry.Hive == RegistryHive.LocalMachine ? "Changes · administrator" : "Changes") : "Already set";
}

/// <summary>The Import page: a .reg file read, each value compared with the PC, applied as one previewed, journaled, undoable batch.</summary>
public sealed partial class RegImportViewModel(ISettingStore store) : ObservableObject
{
    private RegFileContents? _file;

    /// <summary>The file's values.</summary>
    public ObservableCollection<RegEntryRow> Entries { get; } = [];

    /// <summary>Lines the file has that WinLevers will not apply, with why.</summary>
    public ObservableCollection<string> Skipped { get; } = [];

    /// <summary>The file's name.</summary>
    [ObservableProperty]
    public partial string FileName { get; set; } = string.Empty;

    /// <summary>What the file does, in a line.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = "Open a .reg file to see exactly what it would change before anything is written.";

    /// <summary>Whether a file is loaded with something to change.</summary>
    [ObservableProperty]
    public partial bool CanApply { get; set; }

    /// <summary>Whether some lines are skipped.</summary>
    [ObservableProperty]
    public partial bool HasSkipped { get; set; }

    /// <summary>Reads a .reg file and compares each value with the PC.</summary>
    public void Load(string name, string text)
    {
        FileName = name;
        _file = RegFile.Parse(text);
        Compare();
    }

    /// <summary>Compares again, as after applying.</summary>
    public void Compare()
    {
        Entries.Clear();
        Skipped.Clear();

        if (_file is null)
        {
            return;
        }

        foreach (var entry in _file.Entries)
        {
            Entries.Add(new RegEntryRow(entry, Read(entry)));
        }

        foreach (var line in _file.Skipped)
        {
            Skipped.Add(line);
        }

        var changes = Entries.Count(e => e.Changes);
        var machine = Entries.Count(e => e.Changes && e.Entry.Hive == RegistryHive.LocalMachine);
        Summary = $"{FileName}: {Entries.Count} values, {changes} would change" +
                  (machine > 0 ? $", {machine} of them machine-wide (administrator)" : string.Empty) +
                  (Skipped.Count > 0 ? $"; {Skipped.Count} lines WinLevers will not apply, listed below" : string.Empty) + ".";
        CanApply = changes > 0;
        HasSkipped = Skipped.Count > 0;
    }

    /// <summary>The batch that applies the file.</summary>
    public BatchPlan Plan() => _file is null ? BatchPlan.Empty : TweakPlanner.PlanImport(FileName, _file.Entries, store);

    private RegistryValue? Read(RegEntry entry)
    {
        try
        {
            return store.Read(SettingAddress.Registry(entry.Hive, entry.Key, entry.Name));
        }
        catch (Exception exception) when (exception is RegistryAccessDeniedException or SettingAccessException)
        {
            return null;
        }
    }
}
