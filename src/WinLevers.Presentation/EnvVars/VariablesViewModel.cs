using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.EnvVars;
using WinLevers.Core.EnvVars.Analysis;

namespace WinLevers.Presentation.EnvVars;

/// <summary>One of the four lists the Variables page can show.</summary>
/// <param name="Scope">Which variables.</param>
/// <param name="Name">The tab's label.</param>
/// <param name="Note">The sentence under the tabs saying what these are.</param>
public sealed record ScopeOption(EnvScope Scope, string Name, string Note)
{
    /// <summary>Whether variables in this list can be created, edited and deleted.</summary>
    public bool IsEditable => Scope is EnvScope.User or EnvScope.Machine;

    /// <summary>Shield for "needs admin", person for your own, lock for read-only.</summary>
    public string NoteGlyph => Scope switch
    {
        EnvScope.Machine => "",
        EnvScope.User => "",
        _ => "",
    };

    /// <summary>Used by screen readers to name the option.</summary>
    public override string ToString() => Name;
}

/// <summary>The Variables page: the user, machine, session and combined variables, and the way to change them.</summary>
/// <remarks>
/// Produces plans and editors; it never writes. The view shows the editor and
/// the preview, and the preview is the only thing that saves.
/// </remarks>
public sealed partial class VariablesViewModel : ObservableObject
{
    private readonly List<VariableRow> _rows = [];
    private PathAnalysis? _analysis;
    private IFileSystem? _fileSystem;

    /// <summary>Creates the page, showing the user's own variables first.</summary>
    public VariablesViewModel()
    {
        Scopes =
        [
            new(EnvScope.User, "User", "Only for you. Changes need no special permission."),
            new(EnvScope.Machine, "Machine", "For everyone on this PC. Windows asks for administrator permission when you change them."),
            new(EnvScope.Volatile, "Session", "Set by Windows each time you sign in, such as your user name and folders. Read-only."),
            new(EnvScope.Process, "Combined", "What a program you start now gets: machine, user and session variables merged, with %VARIABLES% filled in. Read-only."),
        ];
    }

    /// <summary>The four lists, in tab order.</summary>
    public IReadOnlyList<ScopeOption> Scopes { get; }

    /// <summary>The rows of the chosen list that match the filter, by name.</summary>
    public ObservableCollection<VariableRow> Variables { get; } = [];

    /// <summary>Which of <see cref="Scopes"/> is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedScope), nameof(CanCreate), nameof(CanModify))]
    public partial int SelectedScopeIndex { get; set; }

    /// <summary>Narrows the list to names and values that contain this.</summary>
    [ObservableProperty]
    public partial string Filter { get; set; } = string.Empty;

    /// <summary>The variable whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanModify))]
    public partial VariableRow? SelectedVariable { get; set; }

    /// <summary>The chosen list.</summary>
    public ScopeOption SelectedScope => Scopes[Math.Clamp(SelectedScopeIndex, 0, Scopes.Count - 1)];

    /// <summary>Whether a variable is selected.</summary>
    public bool HasSelection => SelectedVariable is not null;

    /// <summary>Whether a new variable can be created in the chosen list.</summary>
    public bool CanCreate => _analysis is not null && SelectedScope.IsEditable;

    /// <summary>Whether the selected variable can be edited or deleted.</summary>
    public bool CanModify => CanCreate && SelectedVariable is not null;

    /// <summary>Whether the filter hides every row there is.</summary>
    public bool IsFilteredEmpty => Variables.Count == 0 && _rows.Count > 0;

    /// <summary>Shows a fresh reading of the environment, keeping the selection where it can.</summary>
    public void Load(PathAnalysis analysis, IFileSystem fileSystem)
    {
        _analysis = analysis;
        _fileSystem = fileSystem;
        Rebuild();
        OnPropertyChanged(nameof(CanCreate));
        OnPropertyChanged(nameof(CanModify));
    }

    /// <summary>An editor for a new variable in the chosen list, or null if it is read-only.</summary>
    public VariableEditorViewModel? BeginNew() => OpenEditor(null);

    /// <summary>An editor for the selected variable, or null if there is none or it is read-only.</summary>
    public VariableEditorViewModel? BeginEdit() => SelectedVariable is { } row ? OpenEditor(row.Variable) : null;

    /// <summary>The plan that deletes the selected variable, or null if it cannot be deleted.</summary>
    public ChangePlan? PlanDelete() =>
        CanModify && SelectedVariable?.Variable is { } variable
            ? new ChangePlan([new VariableChange(variable.Scope, variable.Name, variable, null)])
            : null;

    partial void OnSelectedScopeIndexChanged(int value) => Rebuild();

    partial void OnFilterChanged(string value) => ApplyFilter();

    private VariableEditorViewModel? OpenEditor(EnvVariable? variable)
    {
        if (_analysis is null || _fileSystem is null || !SelectedScope.IsEditable)
        {
            return null;
        }

        var scope = SelectedScope.Scope;
        return new VariableEditorViewModel(scope, variable, _analysis.State.Get(scope).Select(v => v.Name), Context(scope), _fileSystem);
    }

    private IReadOnlyDictionary<string, string> Context(EnvScope scope) =>
        scope == EnvScope.Machine ? _analysis!.Environment.MachineContext : _analysis!.Environment.UserContext;

    private void Rebuild()
    {
        if (_analysis is null || _fileSystem is null)
        {
            return;
        }

        var scope = SelectedScope.Scope;
        var variables = scope == EnvScope.Process
            ? Combined(_analysis)
            : _analysis.State.Get(scope).Select(v => (Variable: v, Origin: (string?)null));
        var context = Context(scope);

        _rows.Clear();
        _rows.AddRange(variables
            .OrderBy(x => x.Variable.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => new VariableRow(x.Variable, context, _fileSystem, x.Origin)));

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var selectedName = SelectedVariable?.Name;
        var text = Filter.Trim();

        Variables.Clear();

        foreach (var row in _rows)
        {
            if (text.Length == 0
                || row.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.Raw.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                Variables.Add(row);
            }
        }

        SelectedVariable = Variables.FirstOrDefault(v => EnvNames.Comparer.Equals(v.Name, selectedName)) ?? Variables.FirstOrDefault();
        OnPropertyChanged(nameof(IsFilteredEmpty));
    }

    /// <summary>The environment a newly started program gets, with where each value comes from.</summary>
    private static IEnumerable<(EnvVariable Variable, string? Origin)> Combined(PathAnalysis analysis)
    {
        var state = analysis.State;

        foreach (var (name, value) in analysis.Environment.Variables)
        {
            var inUser = state.Find(EnvScope.User, name) is not null;
            var inMachine = state.Find(EnvScope.Machine, name) is not null;
            var origin = inUser && inMachine && EnvNames.IsConcatenated(name) ? "Machine + User"
                : inUser ? "User"
                : inMachine ? "Machine"
                : state.Find(EnvScope.Volatile, name) is not null ? "Session"
                : "Windows";

            yield return (new EnvVariable(EnvScope.Process, name, value, EnvValueKind.String), origin);
        }
    }
}

/// <summary>One variable in the list, with what it expands to.</summary>
public sealed class VariableRow
{
    /// <summary>Creates the row.</summary>
    /// <param name="variable">The variable as stored.</param>
    /// <param name="context">The variables its %VAR% references expand against.</param>
    /// <param name="fileSystem">For marking list entries whose folder does not exist.</param>
    /// <param name="origin">For the combined view: where the value comes from, such as "User".</param>
    public VariableRow(EnvVariable variable, IReadOnlyDictionary<string, string> context, IFileSystem fileSystem, string? origin = null)
    {
        Variable = variable;
        Origin = origin is null ? string.Empty : $"from {origin}";
        Expanded = variable.IsExpandable ? EnvExpander.Expand(variable.RawValue, context).Value : variable.RawValue;
        IsList = EnvNames.IsListVariable(variable.Name) || variable.RawValue.Contains(PathList.Separator);
        Items = IsList ? BuildItems(variable, context, fileSystem) : [];
    }

    /// <summary>The variable as stored.</summary>
    public EnvVariable Variable { get; }

    /// <summary>Its name.</summary>
    public string Name => Variable.Name;

    /// <summary>Its value as stored, before expansion.</summary>
    public string Raw => Variable.RawValue;

    /// <summary>The value on one line, for the list.</summary>
    public string RawPreview => Raw.Length == 0 ? "(empty)" : Raw;

    /// <summary>REG_SZ or REG_EXPAND_SZ; empty in the combined view, where values are already expanded.</summary>
    public string KindDisplay => Variable.Scope == EnvScope.Process ? string.Empty : Variable.KindDisplay;

    /// <summary>Where a combined value comes from, such as "from User"; empty elsewhere.</summary>
    public string Origin { get; }

    /// <summary>The value with %VAR% references filled in.</summary>
    public string Expanded { get; }

    /// <summary>Whether expansion changes the value, so it is worth showing both.</summary>
    public bool ExpandsDifferently => Expanded != Raw;

    /// <summary>Whether the value is a semicolon-separated list.</summary>
    public bool IsList { get; }

    /// <summary>Whether it is a single value, shown whole.</summary>
    public bool IsSingle => !IsList;

    /// <summary>The list's entries, in order.</summary>
    public IReadOnlyList<ListItemRow> Items { get; }

    /// <summary>"12 entries".</summary>
    public string ItemsHeader => Items.Count == 1 ? "1 entry" : $"{Items.Count} entries";

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => Name;

    private static List<ListItemRow> BuildItems(EnvVariable variable, IReadOnlyDictionary<string, string> context, IFileSystem fileSystem)
    {
        var (parts, _) = PathList.Split(variable.RawValue);

        return [.. parts.Select((raw, i) =>
        {
            var expanded = variable.IsExpandable ? EnvExpander.Expand(raw, context).Value : raw;

            // Only folder lists get an existence check; PATHEXT and friends are not paths.
            var missing = WindowsPaths.IsFullyQualified(expanded.Trim()) && !fileSystem.DirectoryExists(expanded.Trim());

            return new ListItemRow(i + 1, raw.Length == 0 ? "(empty)" : raw, expanded == raw ? string.Empty : expanded, missing);
        })];
    }
}

/// <summary>One entry of a list variable.</summary>
/// <param name="Number">Its position, from 1.</param>
/// <param name="Raw">The entry as stored.</param>
/// <param name="Expanded">What it expands to, or empty when that is the same.</param>
/// <param name="IsMissing">Whether it names a folder that does not exist.</param>
public sealed record ListItemRow(int Number, string Raw, string Expanded, bool IsMissing)
{
    /// <summary>Whether there is an expanded form to show under it.</summary>
    public bool HasExpanded => Expanded.Length > 0;
}
