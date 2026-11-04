using WinLevers.Core.EnvVars;
using WinLevers.Core.EnvVars.Analysis;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.EnvVars;

/// <summary>One line of a variable's diff.</summary>
/// <param name="Kind">Kept, removed or added.</param>
/// <param name="Text">The entry, or the whole value for a variable that is not a list.</param>
public sealed record DiffLineView(DiffKind Kind, string Text)
{
    /// <summary>"+", "−" or a space, so the change reads without colour.</summary>
    public string Marker => Kind switch
    {
        DiffKind.Added => "+",
        DiffKind.Removed => "−",
        _ => " ",
    };

    /// <summary>How the line is drawn.</summary>
    public StateTone Tone => Kind switch
    {
        DiffKind.Added => StateTone.Positive,
        DiffKind.Removed => StateTone.Negative,
        _ => StateTone.Muted,
    };
}

/// <summary>One variable's part of the preview.</summary>
/// <param name="Header">The variable's name.</param>
/// <param name="What">"User variable · changed".</param>
/// <param name="KindChange">"Type: REG_SZ → REG_EXPAND_SZ", or empty when the type stays.</param>
/// <param name="Lines">The diff, one line per list entry.</param>
public sealed record ChangeView(string Header, string What, string KindChange, IReadOnlyList<DiffLineView> Lines)
{
    /// <summary>Whether the type changes too.</summary>
    public bool HasKindChange => KindChange.Length > 0;

    /// <summary>Builds the view of one change.</summary>
    public static ChangeView From(VariableChange change)
    {
        var what = change.Kind switch
        {
            ChangeKind.Added => "new",
            ChangeKind.Removed => "deleted",
            _ => change.Before!.Name != change.After!.Name && !EnvNames.Comparer.Equals(change.Before.Name, change.After.Name)
                ? $"renamed from {change.Before.Name}"
                : "changed",
        };

        var kindChange = change is { Before: { } before, After: { } after } && before.Kind != after.Kind
            ? $"Type: {before.KindDisplay} → {after.KindDisplay}"
            : string.Empty;

        return new ChangeView(
            change.Name,
            $"{change.Scope} variable  ·  {what}",
            kindChange,
            [.. ListDiff.Compute(ToLines(change.Before), ToLines(change.After), PathNormalizer.Comparer)
                .Select(line => new DiffLineView(line.Kind, line.Text))]);
    }

    private static List<string> ToLines(EnvVariable? variable) =>
        variable is null ? []
        : EnvNames.IsListVariable(variable.Name) || variable.RawValue.Contains(PathList.Separator)
            ? [.. PathList.Split(variable.RawValue).Parts.Select(p => p.Length == 0 ? "(empty)" : p)]
            : [variable.RawValue.Length == 0 ? "(empty)" : variable.RawValue];
}

/// <summary>What the preview shows before a save: every variable that changes, as a diff.</summary>
public sealed class EnvironmentPreviewViewModel
{
    /// <summary>Creates the preview of a plan that has written nothing.</summary>
    public EnvironmentPreviewViewModel(ChangePlan plan)
    {
        Plan = plan;
        Changes = [.. plan.Changes.Select(ChangeView.From)];
        Summary = plan.IsEmpty ? "Nothing would change."
            : plan.Changes.Count == 1 ? "1 variable will change"
            : $"{plan.Changes.Count} variables will change";
    }

    /// <summary>The plan, for the save.</summary>
    public ChangePlan Plan { get; }

    /// <summary>"3 variables will change".</summary>
    public string Summary { get; }

    /// <summary>Whether saving shows the administrator prompt.</summary>
    public bool RequiresElevation => Plan.RequiresElevation;

    /// <summary>The changes, machine variables first.</summary>
    public IReadOnlyList<ChangeView> Changes { get; }

    /// <summary>The sentence under the diff.</summary>
    public string AfterNote =>
        "Saved changes can be undone from History. " + EnvironmentSaveResult.OpenProgramsNote;
}
