using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.EnvVars;

namespace WinLevers.Presentation.EnvVars;

/// <summary>A variable that changed since WinLevers last looked, in words.</summary>
public sealed class EnvChangeRow(VariableChange change)
{
    /// <summary>The change.</summary>
    public VariableChange Change { get; } = change;

    /// <summary>"PATH (you)", "JAVA_HOME (everyone)".</summary>
    public string Title => $"{Change.Name} ({(Change.Scope == EnvScope.Machine ? "everyone" : "you")})";

    /// <summary>"Added", "Removed", "Changed".</summary>
    public string Kind => Change.Kind switch
    {
        ChangeKind.Added => "Added",
        ChangeKind.Removed => "Removed",
        _ => "Changed",
    };

    /// <summary>What changed: entries for a list such as PATH, old and new value otherwise.</summary>
    public string Detail
    {
        get
        {
            if (EnvironmentDiff.Entries(Change) is { } list && Change.Kind == ChangeKind.Modified)
            {
                var lines = list.Added.Select(a => $"+ {a}").Concat(list.Removed.Select(r => $"− {r}")).ToList();
                return lines.Count > 0 ? string.Join(Environment.NewLine, lines) : "Same entries, in a different order";
            }

            return Change.Kind switch
            {
                ChangeKind.Added => Change.After!.RawValue,
                ChangeKind.Removed => $"was {Change.Before!.RawValue}",
                _ => $"was {Change.Before!.RawValue}{Environment.NewLine}now {Change.After!.RawValue}",
            };
        }
    }
}

/// <summary>A saved profile as a row.</summary>
public sealed record EnvProfileRow(EnvironmentProfile Profile)
{
    /// <summary>"12 variables, yours and everyone's · saved 2026-11-03 17:20".</summary>
    public string Detail =>
        $"{Profile.Variables.Count} variables, {(Profile.HasMachine ? "yours and everyone's" : "yours only")} · saved {Profile.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";
}

/// <summary>The Profiles page: what changed in the environment since WinLevers last looked, and saved profiles to load again.</summary>
/// <remarks>
/// Installers add to PATH and set variables without saying so; comparing with
/// the copy kept last time shows what they did, and Put back undoes it
/// through the same reviewed save as any edit.
/// </remarks>
public sealed partial class EnvProfilesViewModel(Func<EnvironmentState> capture, IEnvironmentProfileStore store, TimeProvider? clock = null) : ObservableObject
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private EnvironmentState? _current;

    /// <summary>What changed since the environment was last seen.</summary>
    public ObservableCollection<EnvChangeRow> Changes { get; } = [];

    /// <summary>The saved profiles.</summary>
    public ObservableCollection<EnvProfileRow> Profiles { get; } = [];

    /// <summary>"Since 2026-11-01 10:00:" or why there is nothing to compare.</summary>
    [ObservableProperty]
    public partial string ChangesSummary { get; set; } = string.Empty;

    /// <summary>Whether anything changed.</summary>
    [ObservableProperty]
    public partial bool HasChanges { get; set; }

    /// <summary>A new profile's name.</summary>
    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    /// <summary>Whether a new profile includes everyone's variables.</summary>
    [ObservableProperty]
    public partial bool IncludeMachine { get; set; }

    /// <summary>Whether loading a profile also removes variables it does not have.</summary>
    [ObservableProperty]
    public partial bool Exact { get; set; }

    /// <summary>What happened last.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Reads the environment and compares it with the copy kept last time; the first time, keeps one.</summary>
    public void Refresh()
    {
        _current = capture();
        var seen = store.LoadSeen();
        var now = Variables(_current);

        Changes.Clear();

        if (seen is null)
        {
            store.SaveSeen(new EnvironmentSeen(_clock.GetUtcNow(), now));
            ChangesSummary = "WinLevers keeps a copy of your variables from now on, and shows here what installers change in them.";
        }
        else
        {
            foreach (var change in EnvironmentDiff.Between(seen.Variables, now))
            {
                Changes.Add(new EnvChangeRow(change));
            }

            var since = seen.SeenUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            ChangesSummary = Changes.Count == 0
                ? $"Nothing changed since {since}."
                : $"{(Changes.Count == 1 ? "1 change" : $"{Changes.Count} changes")} since {since}: something other than WinLevers changed these.";
        }

        HasChanges = Changes.Count > 0;

        Profiles.Clear();

        foreach (var profile in store.LoadProfiles().OrderByDescending(p => p.SavedUtc))
        {
            Profiles.Add(new EnvProfileRow(profile));
        }
    }

    /// <summary>Takes the environment as it is now as the copy to compare with next time.</summary>
    public void Accept()
    {
        _current ??= capture();
        store.SaveSeen(new EnvironmentSeen(_clock.GetUtcNow(), Variables(_current)));
        Refresh();
        Status = "Noted. Changes from here on will show.";
    }

    /// <summary>Folds a save WinLevers made into the copy kept, so its own edits never show as someone else's.</summary>
    /// <remarks>Only the saved changes are folded in: anything an installer did meanwhile still shows.</remarks>
    public void NoteSaved(ChangePlan plan)
    {
        if (store.LoadSeen() is not { } seen)
        {
            return;
        }

        var variables = seen.Variables.ToList();

        foreach (var change in plan.Changes)
        {
            variables.RemoveAll(v => v.Scope == change.Scope && EnvNames.Comparer.Equals(v.Name, change.Name));

            if (change.After is { } after)
            {
                variables.Add(after);
            }
        }

        store.SaveSeen(seen with { Variables = variables });
    }

    /// <summary>The plan that undoes the changes, to review and save.</summary>
    public ChangePlan PlanPutBack(IEnumerable<EnvChangeRow> rows) => EnvironmentDiff.PutBack(rows.Select(r => r.Change));

    /// <summary>Saves the environment as a profile, replacing one with the same name.</summary>
    public void SaveProfile()
    {
        var name = NewName.Trim();

        if (name.Length == 0)
        {
            Status = "Give the profile a name.";
            return;
        }

        _current ??= capture();
        var variables = Variables(_current).Where(v => IncludeMachine || v.Scope == EnvScope.User).ToList();
        store.SaveProfiles([.. store.LoadProfiles().Where(p => p.Name != name), new EnvironmentProfile(name, _clock.GetUtcNow(), variables)]);
        NewName = string.Empty;
        Refresh();
        Status = $"Saved \"{name}\" with {variables.Count} variables.";
    }

    /// <summary>The plan that loads a profile, to review and save.</summary>
    public ChangePlan PlanLoad(EnvProfileRow row)
    {
        _current = capture();
        return EnvironmentDiff.Load(row.Profile, _current, Exact, row.Profile.HasMachine);
    }

    /// <summary>Deletes a profile.</summary>
    public void Delete(EnvProfileRow row)
    {
        store.SaveProfiles([.. store.LoadProfiles().Where(p => p.Name != row.Profile.Name)]);
        Refresh();
        Status = $"Deleted \"{row.Profile.Name}\".";
    }

    /// <summary>The profiles as JSON, to keep or move to another PC.</summary>
    public string Export() => System.Text.Json.JsonSerializer.Serialize(store.LoadProfiles(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

    /// <summary>Adds profiles from JSON written by <see cref="Export"/>; returns how many.</summary>
    public int Import(string json)
    {
        try
        {
            var imported = ParseImport(json);
            store.SaveProfiles([.. store.LoadProfiles().Where(p => imported.All(i => i.Name != p.Name)), .. imported]);
            Refresh();
            Status = imported.Count == 1 ? "Imported 1 profile." : $"Imported {imported.Count} profiles.";
            return imported.Count;
        }
        catch (System.Text.Json.JsonException)
        {
            Status = "That file is not a list of environment profiles.";
            return 0;
        }
    }

    /// <summary>The saved profiles an import of this file would replace, by name.</summary>
    public IReadOnlyList<string> NamesReplacedBy(string json)
    {
        try
        {
            var saved = store.LoadProfiles().Select(p => p.Name).ToHashSet();
            return [.. ParseImport(json).Select(p => p.Name).Where(saved.Contains).Distinct()];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private static List<EnvironmentProfile> ParseImport(string json) =>
        [.. (System.Text.Json.JsonSerializer.Deserialize<List<EnvironmentProfile>>(json) ?? []).Where(p => p.Name is { Length: > 0 } && p.Variables is not null)];

    private static List<EnvVariable> Variables(EnvironmentState state) => [.. state.User, .. state.Machine];
}
