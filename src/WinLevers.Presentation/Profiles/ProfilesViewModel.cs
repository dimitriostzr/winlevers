using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Firewall;
using WinLevers.Core.Power;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Power;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Profiles;

/// <summary>A tweak in the profile being built: whether it is in, and on or off.</summary>
public sealed partial class EditorTweak(Tweak tweak, TweakState now) : ObservableObject
{
    /// <summary>The tweak.</summary>
    public Tweak Tweak { get; } = tweak;

    /// <summary>Its state on this PC.</summary>
    public TweakState Now { get; } = now;

    /// <summary>"On here", "Off here", "Partly on here".</summary>
    public string NowText => Now switch
    {
        TweakState.On => "On here",
        TweakState.Partly => "Partly on here",
        _ => "Off here",
    };

    /// <summary>A heading over the first tweak of each category, empty otherwise.</summary>
    public string GroupTitle { get; init; } = string.Empty;

    /// <summary>Whether the profile carries it.</summary>
    [ObservableProperty]
    public partial bool Include { get; set; }

    /// <summary>Whether the profile turns it on, rather than off.</summary>
    [ObservableProperty]
    public partial bool On { get; set; }
}

/// <summary>A power setting in the profile being built.</summary>
public sealed partial class EditorPower(PowerRow row) : ObservableObject
{
    /// <summary>The setting, with a choice for plugged in and one for battery.</summary>
    public PowerRow Row { get; } = row;

    /// <summary>Whether the profile carries it.</summary>
    [ObservableProperty]
    public partial bool Include { get; set; }

    /// <summary>Whether the profile being edited carried the plugged-in value, or the setting is new to it.</summary>
    public bool CarriesPluggedIn { get; init; } = true;

    /// <summary>Whether the profile being edited carried the battery value, or the setting is new to it.</summary>
    public bool CarriesBattery { get; init; } = true;

    /// <summary>"Not on this PC: choose values for the PCs it is for." when this PC lacks it.</summary>
    public string Note => Row.IsAvailable ? string.Empty : "Not on this PC; you can still choose values for the PCs it is for.";
}

/// <summary>A firewall package in the profile being built.</summary>
public sealed partial class EditorPackage(FirewallPackage package, PackageState now) : ObservableObject
{
    /// <summary>The package.</summary>
    public FirewallPackage Package { get; } = package;

    /// <summary>"Applied here", "Not applied here".</summary>
    public string NowText => now switch
    {
        PackageState.Applied => "Applied here",
        PackageState.Partly => "Partly applied here",
        _ => "Not applied here",
    };

    /// <summary>Whether the profile applies it.</summary>
    [ObservableProperty]
    public partial bool Include { get; set; }
}

/// <summary>Which part of a profile a review line belongs to.</summary>
public enum ReviewSection
{
    /// <summary>A tweak.</summary>
    Tweaks,

    /// <summary>A power setting.</summary>
    Power,

    /// <summary>A firewall package.</summary>
    Firewall,

    /// <summary>The app permissions, as one line.</summary>
    Permissions,
}

/// <summary>One line of an opened profile: what it sets, what this PC has now, and whether to apply it.</summary>
public sealed partial class ReviewItem : ObservableObject
{
    internal ReviewItem(ReviewSection section, string title, string now, string want, bool known, bool changes, string problem = "")
    {
        Section = section;
        Title = title;
        NowText = now;
        WantText = want;
        IsKnown = known;
        Changes = changes;
        Problem = problem;
        IsTicked = known && changes;
    }

    /// <summary>Which part of the profile.</summary>
    public ReviewSection Section { get; }

    /// <summary>"Show file extensions".</summary>
    public string Title { get; }

    /// <summary>What this PC has.</summary>
    public string NowText { get; }

    /// <summary>What the profile sets.</summary>
    public string WantText { get; }

    /// <summary>Whether this build knows what the profile names.</summary>
    public bool IsKnown { get; }

    /// <summary>Whether applying it would change anything here.</summary>
    public bool Changes { get; }

    /// <summary>Why it cannot be applied, or empty.</summary>
    public string Problem { get; }

    /// <summary>Whether it can be ticked: known, and different from what is here.</summary>
    public bool CanTick => IsKnown && Changes;

    /// <summary>"Same here", "Changes", or the problem.</summary>
    public string Verdict => !IsKnown ? Problem : Changes ? "Changes" : "Same here";

    /// <summary>A heading over the first line of each part, empty otherwise.</summary>
    public string GroupTitle { get; internal set; } = string.Empty;

    /// <summary>Whether it is to be applied.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; }

    internal Tweak? Tweak { get; init; }

    internal bool TurnOn { get; init; }

    internal PowerChange? Power { get; init; }

    internal FirewallPackage? Package { get; init; }

    internal ProfileMatch? Permissions { get; init; }
}

/// <summary>The Profiles area: profiles kept on this PC, building or editing one, and opening one to apply.</summary>
/// <remarks>
/// A profile is a list of things WinLevers already knows how to set, so it
/// travels: build it here, send the .winlevers file, and the other PC opens
/// it, sees each line against what it has, ticks what to take, and applies
/// it as one previewed batch that its History can undo.
/// </remarks>
public sealed partial class ProfilesViewModel : ObservableObject
{
    private readonly ISettingStore _store;
    private readonly ShellViewModel _shell;
    private readonly FirewallViewModel _firewall;
    private readonly ProfileLibrary _library;
    private readonly TimeProvider _clock;
    private List<ProfileRule> _permissions = [];
    private int _editorRequest;
    private string _clean = string.Empty;

    /// <summary>Creates the area over the parts of the app a profile reaches.</summary>
    public ProfilesViewModel(ISettingStore store, ShellViewModel shell, FirewallViewModel firewall, ProfileLibrary library, TimeProvider? clock = null)
    {
        _store = store;
        _shell = shell;
        _firewall = firewall;
        _library = library;
        _clock = clock ?? TimeProvider.System;
    }

    // ----- The library -----

    /// <summary>The profiles kept on this PC, newest first.</summary>
    public ObservableCollection<SavedProfile> Saved { get; } = [];

    /// <summary>Whether none are kept.</summary>
    public bool HasNoSaved => Saved.Count == 0;

    /// <summary>Where they are kept.</summary>
    public string LibraryFolder => _library.Folder;

    /// <summary>Reads the library again.</summary>
    public void RefreshLibrary()
    {
        Saved.Clear();

        foreach (var profile in _library.List())
        {
            Saved.Add(profile);
        }

        OnPropertyChanged(nameof(HasNoSaved));
    }

    /// <summary>Removes a profile from the library.</summary>
    public void Delete(SavedProfile profile)
    {
        _library.Delete(profile.Path);
        RefreshLibrary();
    }

    /// <summary>Whether a file is one of the library's own.</summary>
    public bool IsInLibrary(string path) => _library.Contains(path);

    /// <summary>Copies a profile from anywhere into the library.</summary>
    /// <returns>The copy in the library.</returns>
    public SavedProfile Import(SettingsProfile profile)
    {
        var path = _library.Save(profile);
        RefreshLibrary();
        return new SavedProfile(path, profile);
    }

    // ----- Building and editing -----

    /// <summary>What the profile is called.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>What it is for.</summary>
    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    /// <summary>Who made it.</summary>
    [ObservableProperty]
    public partial string Author { get; set; } = string.Empty;

    /// <summary>"New profile" or "Editing “Office laptops”".</summary>
    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New profile";

    /// <summary>The library file being edited, or null for a new profile.</summary>
    public string? EditingPath { get; private set; }

    /// <summary>Every tweak, each in or out of the profile.</summary>
    public ObservableCollection<EditorTweak> Tweaks { get; } = [];

    /// <summary>Every power setting, each in or out.</summary>
    public ObservableCollection<EditorPower> Power { get; } = [];

    /// <summary>Every built-in firewall package, each in or out.</summary>
    public ObservableCollection<EditorPackage> Packages { get; } = [];

    /// <summary>"41 app permissions, from PC-1" or "None".</summary>
    [ObservableProperty]
    public partial string PermissionsText { get; set; } = "None";

    /// <summary>Whether the profile carries app permissions.</summary>
    public bool HasPermissions => _permissions.Count > 0;

    /// <summary>What the profile holds so far, in words.</summary>
    [ObservableProperty]
    public partial string EditorSummary { get; set; } = string.Empty;

    /// <summary>Starts a new profile from this PC: the tweaks on here, the firewall packages applied here; power and permissions left for the user to add.</summary>
    public async Task BeginNewAsync()
    {
        // The firewall's first read can take a moment; a later request made
        // meanwhile wins, and this one is dropped.
        var request = ++_editorRequest;
        await _firewall.ShowAsync();

        if (request != _editorRequest)
        {
            return;
        }

        EditingPath = null;
        EditorTitle = "New profile";
        Name = $"Settings from {Environment.MachineName}";
        Description = string.Empty;
        Author = string.Empty;
        _permissions = [];
        Fill(null);
        MarkClean();
    }

    /// <summary>Opens a profile in the editor: what it carries is ticked with its values; everything else is offered with this PC's.</summary>
    public async Task BeginEditAsync(SettingsProfile profile, string? path)
    {
        var request = ++_editorRequest;
        await _firewall.ShowAsync();

        if (request != _editorRequest)
        {
            return;
        }

        EditingPath = path;
        EditorTitle = $"Editing “{profile.Name}”";
        Name = profile.Name;
        Description = profile.Description;
        Author = profile.Author;
        _permissions = [.. profile.Permissions];
        Fill(profile);
        MarkClean();
    }

    /// <summary>Whether the profile being built has changes not saved.</summary>
    public bool IsDirty => Tweaks.Count > 0 && Snapshot() != _clean;

    // The profile as it would be saved, without the parts that change by
    // themselves: when, and on which PC.
    private string Snapshot() => (BuildProfile() with { SavedUtc = default, Machine = string.Empty }).ToJson();

    private void MarkClean() => _clean = Snapshot();

    /// <summary>Puts every explicit app permission on this PC into the profile.</summary>
    public void TakePermissionsFromThisPc()
    {
        _permissions = [.. Profile.Capture(_shell.Scan, Name, Environment.MachineName, _clock.GetUtcNow()).Rules];
        DescribeEditor();
    }

    /// <summary>Leaves app permissions out.</summary>
    public void LeaveOutPermissions()
    {
        _permissions = [];
        DescribeEditor();
    }

    /// <summary>The profile as built.</summary>
    public SettingsProfile BuildProfile() => new(
        Name.Trim().Length > 0 ? Name.Trim() : "Untitled profile",
        Description.Trim(),
        Author.Trim(),
        Environment.MachineName,
        _clock.GetUtcNow(),
        [.. Tweaks.Where(t => t.Include).Select(t => new ProfileTweak(t.Tweak.Id, t.On))],
        // A side the profile did not carry is added only if chosen here, so
        // re-saving a profile from someone else does not slip this PC's
        // battery value into it.
        [.. Power.Where(p => p.Include).SelectMany(p => new[] { (p.Row.PluggedIn, p.CarriesPluggedIn), (p.Row.OnBattery, p.CarriesBattery) })
            .Where(s => s.Item1.Value is not null && (s.Item2 || s.Item1.Touched))
            .Select(s => new ProfilePower(s.Item1.Setting.Id, s.Item1.PluggedIn, s.Item1.Value!.Value))],
        [.. Packages.Where(p => p.Include).Select(p => p.Package.Id)],
        [.. _permissions]);

    /// <summary>Saves the profile into the library, over the one being edited if there is one.</summary>
    /// <returns>The file written.</returns>
    public string Save()
    {
        var path = _library.Save(BuildProfile(), EditingPath);
        EditingPath = path;
        EditorTitle = $"Editing “{BuildProfile().Name}”";
        RefreshLibrary();
        MarkClean();
        return path;
    }

    private void Fill(SettingsProfile? profile)
    {
        Tweaks.Clear();
        Power.Clear();
        Packages.Clear();

        var tweaks = profile?.Tweaks.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        string? category = null;

        foreach (var tweak in TweakCatalog.All)
        {
            var now = TweakPlanner.StateOf(tweak, _store);
            var row = new EditorTweak(tweak, now) { GroupTitle = tweak.Category != category ? tweak.Category.ToUpperInvariant() : string.Empty };
            category = tweak.Category;

            if (tweaks is null)
            {
                row.Include = now == TweakState.On;
                row.On = now != TweakState.Off;
            }
            else
            {
                row.Include = tweaks.TryGetValue(tweak.Id, out var wanted);
                row.On = wanted?.On ?? now != TweakState.Off;
            }

            Watch(row);
            Tweaks.Add(row);
        }

        var power = profile?.Power.ToLookup(p => (p.Id, p.PluggedIn));
        string? group = null;

        foreach (var setting in PowerCatalog.All)
        {
            uint? Chosen(bool pluggedIn) => power?[(setting.Id, pluggedIn)].FirstOrDefault()?.Value;

            var row = new PowerRow(
                setting,
                new PowerChoice(setting, true, PowerPlanner.Read(_store, setting, true), Chosen(true)),
                new PowerChoice(setting, false, PowerPlanner.Read(_store, setting, false), Chosen(false)))
            {
                GroupTitle = setting.Group != group ? setting.Group.ToUpperInvariant() : string.Empty,
            };

            group = setting.Group;
            var carried = power is not null && (power.Contains((setting.Id, true)) || power.Contains((setting.Id, false)));
            var editor = new EditorPower(row)
            {
                Include = carried,
                CarriesPluggedIn = !carried || power!.Contains((setting.Id, true)),
                CarriesBattery = !carried || power!.Contains((setting.Id, false)),
            };
            Watch(editor);
            row.PluggedIn.PropertyChanged += (_, _) => DescribeEditor();
            row.OnBattery.PropertyChanged += (_, _) => DescribeEditor();
            Power.Add(editor);
        }

        var packages = profile?.FirewallPackages.ToHashSet(StringComparer.Ordinal);

        foreach (var package in FirewallPackages.BuiltIn)
        {
            var now = _firewall.StateOf(package);
            var row = new EditorPackage(package, now) { Include = packages?.Contains(package.Id) ?? now == PackageState.Applied };
            Watch(row);
            Packages.Add(row);
        }

        DescribeEditor();
    }

    private void Watch(ObservableObject row) => row.PropertyChanged += (_, _) => DescribeEditor();

    private void DescribeEditor()
    {
        PermissionsText = _permissions.Count == 0
            ? "None. App permissions name apps by their file or package name, so they apply to the same apps on the other PC."
            : $"{_permissions.Count} settings across {_permissions.Select(r => r.App.DisplayName).Distinct().Count()} apps.";
        OnPropertyChanged(nameof(HasPermissions));
        EditorSummary = BuildProfile().Contents;
    }

    // ----- Opening a profile to apply -----

    /// <summary>The profile open for review, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReview), nameof(ReviewTitle), nameof(ReviewAbout))]
    public partial SettingsProfile? Reviewing { get; set; }

    /// <summary>Where it came from: a file, or the library.</summary>
    public string ReviewSource { get; private set; } = string.Empty;

    /// <summary>Whether a profile is open.</summary>
    public bool HasReview => Reviewing is not null;

    /// <summary>Its name.</summary>
    public string ReviewTitle => Reviewing?.Name ?? string.Empty;

    /// <summary>Who, where and when, and the author's description.</summary>
    public string ReviewAbout => Reviewing is not { } profile ? string.Empty
        : $"{new SavedProfile(ReviewSource, profile).SavedText}. {profile.Contents}." + (profile.Description.Length > 0 ? $"{Environment.NewLine}{profile.Description}" : string.Empty);

    /// <summary>Every line of the profile against this PC.</summary>
    public ObservableCollection<ReviewItem> ReviewItems { get; } = [];

    /// <summary>"7 of 23 would change here; 2 are not known to this version".</summary>
    [ObservableProperty]
    public partial string ReviewSummary { get; set; } = string.Empty;

    /// <summary>Whether anything ticked would change.</summary>
    public bool CanApply => ReviewItems.Any(i => i.IsTicked && i.CanTick);

    /// <summary>Opens a profile and compares every line with this PC.</summary>
    public async Task OpenAsync(SettingsProfile profile, string source)
    {
        await _firewall.ShowAsync();
        ReviewSource = source;
        Reviewing = profile;
        ReviewItems.Clear();

        foreach (var wanted in profile.Tweaks.DistinctBy(t => t.Id))
        {
            if (TweakCatalog.All.FirstOrDefault(t => t.Id == wanted.Id) is not { } tweak)
            {
                Add(new ReviewItem(ReviewSection.Tweaks, wanted.Id, "—", wanted.On ? "On" : "Off", false, false, "Not known to this version"));
                continue;
            }

            var now = TweakPlanner.StateOf(tweak, _store);
            var changes = wanted.On ? now != TweakState.On : now != TweakState.Off;
            Add(new ReviewItem(ReviewSection.Tweaks, tweak.Name, now switch { TweakState.On => "On", TweakState.Partly => "Partly on", _ => "Off" }, wanted.On ? "On" : "Off", true, changes)
            {
                Tweak = tweak,
                TurnOn = wanted.On,
            });
        }

        foreach (var wanted in profile.Power.DistinctBy(p => (p.Id, p.PluggedIn)))
        {
            var side = wanted.PluggedIn ? "plugged in" : "on battery";

            if (PowerCatalog.Find(wanted.Id) is not { } setting)
            {
                Add(new ReviewItem(ReviewSection.Power, $"{wanted.Id} ({side})", "—", wanted.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), false, false, "Not known to this version"));
                continue;
            }

            var title = $"{setting.Name} ({side})";

            if (!setting.Accepts(wanted.Value))
            {
                Add(new ReviewItem(ReviewSection.Power, title, "—", wanted.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), false, false, "Not a value it takes"));
                continue;
            }

            var now = PowerPlanner.Read(_store, setting, wanted.PluggedIn);

            Add(now is null
                ? new ReviewItem(ReviewSection.Power, title, "—", setting.LabelFor(wanted.Value), false, false, "Not on this PC")
                : new ReviewItem(ReviewSection.Power, title, setting.LabelFor(now), setting.LabelFor(wanted.Value), true, now != wanted.Value)
                {
                    Power = new PowerChange(setting, wanted.PluggedIn, wanted.Value),
                });
        }

        foreach (var id in profile.FirewallPackages.Distinct(StringComparer.Ordinal))
        {
            if (FirewallPackages.BuiltIn.FirstOrDefault(p => p.Id == id) is not { } package)
            {
                Add(new ReviewItem(ReviewSection.Firewall, id, "—", "Applied", false, false, "Not a package this version has"));
                continue;
            }

            var now = _firewall.StateOf(package);
            Add(new ReviewItem(ReviewSection.Firewall, package.Name, now switch { PackageState.Applied => "Applied", PackageState.Partly => "Partly applied", _ => "Not applied" }, "Applied", true, now != PackageState.Applied)
            {
                Package = package,
            });
        }

        if (profile.Permissions.Count > 0)
        {
            var match = ProfileMatcher.Match(new Profile(profile.Name, profile.SavedUtc, profile.Machine, profile.Permissions), _shell.Scan);
            var changes = match.ToPlan().Ops.Count;
            Add(new ReviewItem(ReviewSection.Permissions, "App permissions", $"{match.Matched.Count} of {profile.Permissions.Count} match apps here",
                changes == 1 ? "1 setting to change" : $"{changes} settings to change", match.Matched.Count > 0, changes > 0,
                match.Matched.Count == 0 ? "No app here matches" : string.Empty)
            {
                Permissions = match,
            });
        }

        string? section = null;

        foreach (var item in ReviewItems)
        {
            item.GroupTitle = item.Section.ToString() != section ? Heading(item.Section) : string.Empty;
            section = item.Section.ToString();
        }

        DescribeReview();
    }

    /// <summary>Compares the open profile with this PC again, after applying it: the firewall is read afresh too.</summary>
    public async Task ReopenAsync()
    {
        if (Reviewing is { } profile)
        {
            await _firewall.RefreshAsync();
            await OpenAsync(profile, ReviewSource);
        }
    }

    /// <summary>Ticks every line that would change, or none.</summary>
    public void TickAll(bool on)
    {
        foreach (var item in ReviewItems.Where(i => i.CanTick))
        {
            item.IsTicked = on;
        }
    }

    /// <summary>One batch for every ticked line: one preview, one prompt if any needs administrator rights, one entry in History.</summary>
    public BatchPlan PlanReview()
    {
        var ticked = ReviewItems.Where(i => i.IsTicked && i.CanTick).ToList();
        var plans = new List<BatchPlan>();

        var tweaksOn = ticked.Where(i => i.Tweak is not null && i.TurnOn).Select(i => i.Tweak!).ToList();
        var tweaksOff = ticked.Where(i => i.Tweak is not null && !i.TurnOn).Select(i => i.Tweak!).ToList();

        if (tweaksOn.Count > 0)
        {
            plans.Add(TweakPlanner.Plan(tweaksOn, on: true, _store));
        }

        if (tweaksOff.Count > 0)
        {
            plans.Add(TweakPlanner.Plan(tweaksOff, on: false, _store));
        }

        var power = ticked.Where(i => i.Power is not null).Select(i => i.Power!).ToList();

        if (power.Count > 0)
        {
            plans.Add(PowerPlanner.Plan(power, _store));
        }

        plans.AddRange(ticked.Where(i => i.Package is not null).Select(i => _firewall.PlanApply(i.Package!)));
        plans.AddRange(ticked.Where(i => i.Permissions is not null).Select(i => i.Permissions!.ToPlan()));

        return BatchPlans.Combine(plans);
    }

    /// <summary>Closes the open profile.</summary>
    public void CloseReview()
    {
        Reviewing = null;
        ReviewItems.Clear();
        DescribeReview();
    }

    private static string Heading(ReviewSection section) => section switch
    {
        ReviewSection.Tweaks => "TWEAKS",
        ReviewSection.Power => "POWER",
        ReviewSection.Firewall => "FIREWALL PACKAGES",
        _ => "APP PERMISSIONS",
    };

    private void Add(ReviewItem item)
    {
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReviewItem.IsTicked))
            {
                DescribeReview();
            }
        };
        ReviewItems.Add(item);
    }

    private void DescribeReview()
    {
        var changes = ReviewItems.Count(i => i.CanTick);
        var unknown = ReviewItems.Count(i => !i.IsKnown);
        var ticked = ReviewItems.Count(i => i.IsTicked && i.CanTick);

        ReviewSummary = ReviewItems.Count == 0 ? string.Empty
            : (changes == 0 ? "This PC already has everything in it" : $"{changes} of {ReviewItems.Count} would change here, {ticked} ticked")
              + (unknown == 0 ? "." : $"; {unknown} can't be applied here and are left alone.");
        OnPropertyChanged(nameof(CanApply));
    }
}
