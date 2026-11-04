using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.EnvVars;
using WinLevers.Core.EnvVars.Analysis;
using WinLevers.Core.EnvVars.Analysis.Rules;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.EnvVars;

/// <summary>The PATH page: the health check's findings, the fixes to pick from, and every entry in search order.</summary>
public sealed partial class PathHealthViewModel : ObservableObject
{
    private readonly List<FindingRow> _findings = [];
    private PathAnalysis? _analysis;

    /// <summary>The findings shown: all of them, or only problems and warnings when notes are hidden.</summary>
    public ObservableCollection<FindingRow> Findings { get; } = [];

    /// <summary>The machine PATH, searched first.</summary>
    public ObservableCollection<PathEntryRow> MachineEntries { get; } = [];

    /// <summary>The user PATH, searched after the machine PATH.</summary>
    public ObservableCollection<PathEntryRow> UserEntries { get; } = [];

    /// <summary>"3 things need fixing", or that all is well.</summary>
    [ObservableProperty]
    public partial string Headline { get; set; } = "Checking your PATH…";

    /// <summary>How many entries were checked, and whether the notes matter.</summary>
    [ObservableProperty]
    public partial string Details { get; set; } = string.Empty;

    /// <summary>How the headline is drawn.</summary>
    [ObservableProperty]
    public partial StateTone HealthTone { get; set; } = StateTone.Muted;

    /// <summary>The headline's icon.</summary>
    [ObservableProperty]
    public partial string HealthGlyph { get; set; } = "";

    /// <summary>"1,834 of 2,047 characters".</summary>
    [ObservableProperty]
    public partial string LengthText { get; set; } = string.Empty;

    /// <summary>Where Windows starts cutting PATH off.</summary>
    [ObservableProperty]
    public partial string LengthHint { get; set; } = string.Empty;

    /// <summary>The PATH's length, for the bar.</summary>
    [ObservableProperty]
    public partial double LengthValue { get; set; }

    /// <summary>The bar's end: the soft limit, or the hard one once past it.</summary>
    [ObservableProperty]
    public partial double LengthMaximum { get; set; } = 1;

    /// <summary>How the length bar is drawn.</summary>
    [ObservableProperty]
    public partial StateTone LengthTone { get; set; } = StateTone.Positive;

    /// <summary>Whether there are findings to list.</summary>
    [ObservableProperty]
    public partial bool HasFindings { get; set; }

    /// <summary>Whether any finding comes with a fix.</summary>
    [ObservableProperty]
    public partial bool HasFixes { get; set; }

    /// <summary>Whether notes are listed with problems and warnings.</summary>
    [ObservableProperty]
    public partial bool ShowNotes { get; set; } = true;

    /// <summary>The finding whose entries are highlighted below.</summary>
    [ObservableProperty]
    public partial FindingRow? SelectedFinding { get; set; }

    /// <summary>"Review 2 fixes…".</summary>
    [ObservableProperty]
    public partial string ReviewText { get; set; } = "Review fixes…";

    /// <summary>What happens next, or that Windows will ask for permission.</summary>
    [ObservableProperty]
    public partial string SelectionText { get; set; } = string.Empty;

    /// <summary>Whether any fix is ticked.</summary>
    [ObservableProperty]
    public partial bool CanReviewFixes { get; set; }

    /// <summary>Shows a fresh analysis.</summary>
    public void Load(PathAnalysis analysis)
    {
        _analysis = analysis;

        foreach (var row in _findings)
        {
            row.PropertyChanged -= OnFindingRowChanged;
        }

        _findings.Clear();

        foreach (var finding in analysis.Findings)
        {
            var row = new FindingRow(finding);
            row.PropertyChanged += OnFindingRowChanged;
            _findings.Add(row);
        }

        var statuses = EntryStatuses(analysis);
        MachineEntries.Clear();
        UserEntries.Clear();

        foreach (var entry in analysis.Entries)
        {
            statuses.TryGetValue((entry.Scope, entry.ScopeIndex), out var status);
            (entry.Scope == EnvScope.Machine ? MachineEntries : UserEntries)
                .Add(new PathEntryRow(entry, status.Text, status.Severity));
        }

        var problems = _findings.Count(f => f.Severity == Severity.Error);
        var warnings = _findings.Count(f => f.Severity == Severity.Warning);
        var notes = _findings.Count(f => f.Severity == Severity.Info);
        var toFix = problems + warnings;

        (HealthTone, HealthGlyph, Headline) = (problems, warnings) switch
        {
            ( > 0, _) => (StateTone.Negative, "", toFix == 1 ? "1 thing needs fixing" : $"{toFix} things need fixing"),
            (_, > 0) => (StateTone.Caution, "", toFix == 1 ? "1 thing is worth fixing" : $"{toFix} things are worth fixing"),
            _ => (StateTone.Positive, "", "Your PATH is in good shape"),
        };

        Details = $"{MachineEntries.Count} machine and {UserEntries.Count} user {(UserEntries.Count == 1 ? "entry" : "entries")} checked." +
            (notes > 0 && toFix == 0 ? $" {notes} {(notes == 1 ? "note" : "notes")} below, nothing urgent." : string.Empty);

        var limits = LengthLimits.Default;
        var length = analysis.EffectiveLength;
        LengthValue = length;
        LengthMaximum = length > limits.Soft ? limits.Hard : limits.Soft;
        LengthTone = length > limits.Hard ? StateTone.Negative : length > limits.Soft ? StateTone.Caution : StateTone.Positive;
        LengthText = string.Create(CultureInfo.CurrentCulture, $"{length:N0} of {LengthMaximum:N0} characters");
        LengthHint = string.Create(CultureInfo.CurrentCulture,
            $"Windows and some programs start cutting PATH off past {limits.Soft:N0} characters.");

        HasFixes = _findings.Any(f => f.HasFix);
        ApplyNotesFilter();
        UpdateSelection();
    }

    /// <summary>One plan for every ticked fix, or null when none is ticked.</summary>
    /// <exception cref="ArgumentException">Two fixes cannot be combined.</exception>
    public ChangePlan? PlanFixes()
    {
        if (_analysis is null)
        {
            return null;
        }

        var selected = _findings.Where(f => f.IsSelected && f.Finding.Fix is not null).ToList();

        return selected.Count == 0
            ? null
            : PathFixPlanner.Plan(_analysis.State, selected.SelectMany(f => f.Finding.Fix!.Edits));
    }

    partial void OnShowNotesChanged(bool value) => ApplyNotesFilter();

    partial void OnSelectedFindingChanged(FindingRow? value)
    {
        var involved = value?.Finding.Entries.Select(e => (e.Scope, e.ScopeIndex)).ToHashSet() ?? [];

        foreach (var row in MachineEntries.Concat(UserEntries))
        {
            row.IsHighlighted = involved.Contains((row.Entry.Scope, row.Entry.ScopeIndex));
        }
    }

    private void ApplyNotesFilter()
    {
        Findings.Clear();

        foreach (var row in _findings)
        {
            if (ShowNotes || row.Severity != Severity.Info)
            {
                Findings.Add(row);
            }
        }

        HasFindings = Findings.Count > 0;
    }

    private void OnFindingRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FindingRow.IsSelected))
        {
            UpdateSelection();
        }
    }

    private void UpdateSelection()
    {
        var selected = _findings.Count(f => f.IsSelected);

        ReviewText = selected switch
        {
            0 => "Review fixes…",
            1 => "Review 1 fix…",
            _ => $"Review {selected} fixes…",
        };

        SelectionText = selected == 0
            ? "Tick the fixes you want, then review them. Nothing changes until you save."
            : _findings.Any(f => f.IsSelected && f.NeedsAdmin)
                ? "Some of these change machine variables, so Windows will ask for permission."
                : string.Empty;

        CanReviewFixes = selected > 0;
    }

    /// <summary>A short status for each PATH entry, from the most severe finding that involves it.</summary>
    private static Dictionary<(EnvScope, int), (string Text, Severity Severity)> EntryStatuses(PathAnalysis analysis)
    {
        var result = new Dictionary<(EnvScope, int), (string Text, Severity Severity)>();

        void Mark(PathEntry entry, string text, Severity severity)
        {
            var key = (entry.Scope, entry.ScopeIndex);

            if (!result.TryGetValue(key, out var existing) || existing.Severity < severity)
            {
                result[key] = (text, severity);
            }
        }

        foreach (var finding in analysis.Findings)
        {
            switch (finding.RuleId)
            {
                case RuleIds.Dead:
                    finding.Entries.ToList().ForEach(e => Mark(e, "Not found", finding.Severity));
                    break;
                case RuleIds.Duplicate:
                    finding.Entries.Skip(1).ToList().ForEach(e => Mark(e, "Duplicate", finding.Severity));
                    break;
                case RuleIds.Unresolved:
                    finding.Entries.ToList().ForEach(e => Mark(e, "Unknown %VAR%", finding.Severity));
                    break;
                case RuleIds.PathKind:
                    finding.Entries.ToList().ForEach(e => Mark(e, "Not expanded", finding.Severity));
                    break;
                case RuleIds.Malformed:
                    finding.Entries.ToList().ForEach(e => Mark(e, e.IsEmpty ? "Empty" : "Malformed", finding.Severity));
                    break;
                case RuleIds.Shadowing or RuleIds.ScopeOrder when finding.Entries.Count == 2:
                    Mark(finding.Entries[1], "Overridden", finding.Severity);
                    break;
            }
        }

        return result;
    }

    internal static StateTone ToneOf(Severity severity) => severity switch
    {
        Severity.Error => StateTone.Negative,
        Severity.Warning => StateTone.Caution,
        _ => StateTone.Neutral,
    };
}

/// <summary>One finding, with a tick box when it comes with a fix.</summary>
public sealed partial class FindingRow(Finding finding) : ObservableObject
{
    /// <summary>The finding.</summary>
    public Finding Finding { get; } = finding;

    /// <summary>How much it matters.</summary>
    public Severity Severity => Finding.Severity;

    /// <summary>"Problem", "Warning" or "Note": the severity as a word as well as a colour.</summary>
    public string SeverityLabel => Severity switch
    {
        Severity.Error => "Problem",
        Severity.Warning => "Warning",
        _ => "Note",
    };

    /// <summary>How the severity is drawn.</summary>
    public StateTone Tone => PathHealthViewModel.ToneOf(Severity);

    /// <summary>What is wrong.</summary>
    public string Title => Finding.Title;

    /// <summary>Why it matters.</summary>
    public string Explanation => Finding.Explanation;

    /// <summary>Whether it comes with a fix.</summary>
    public bool HasFix => Finding.Fix is not null;

    /// <summary>What the fix does.</summary>
    public string FixDescription => Finding.Fix?.Description ?? string.Empty;

    /// <summary>Whether the fix changes the machine PATH.</summary>
    public bool NeedsAdmin => Finding.Fix?.RequiresElevation == true;

    /// <summary>Whether the fix is ticked.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>One PATH entry in the list below the findings.</summary>
public sealed partial class PathEntryRow(PathEntry entry, string? status, Severity severity) : ObservableObject
{
    /// <summary>The entry.</summary>
    public PathEntry Entry { get; } = entry;

    /// <summary>Its position in the effective PATH, from 1.</summary>
    public int Number => Entry.Index + 1;

    /// <summary>The entry as stored.</summary>
    public string Raw => Entry.IsEmpty ? "(empty)" : Entry.Raw;

    /// <summary>What it expands to, or empty when that is the same.</summary>
    public string Expanded => Entry.Expanded == Entry.Raw ? string.Empty : Entry.Expanded;

    /// <summary>Whether there is an expanded form to show.</summary>
    public bool HasExpanded => Expanded.Length > 0;

    /// <summary>"Not found", "Duplicate" and so on, or empty when nothing is wrong.</summary>
    public string Status => status ?? string.Empty;

    /// <summary>Whether a finding involves it.</summary>
    public bool HasStatus => status is not null;

    /// <summary>How the status is drawn.</summary>
    public StateTone Tone => PathHealthViewModel.ToneOf(severity);

    /// <summary>Whether the selected finding involves it.</summary>
    [ObservableProperty]
    public partial bool IsHighlighted { get; set; }
}
