using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinLevers.Core.EnvVars;

namespace WinLevers.Presentation.EnvVars;

/// <summary>Creates or edits one User or Machine variable. Produces a change; it never writes anything itself.</summary>
public sealed partial class VariableEditorViewModel : ObservableObject
{
    private readonly EnvVariable? _original;
    private readonly IReadOnlyDictionary<string, string> _context;
    private readonly IFileSystem _fileSystem;
    private readonly HashSet<string> _otherNames;
    private readonly bool _trailingSeparator;
    private bool _syncing;

    /// <summary>Creates the editor.</summary>
    /// <param name="scope">User or Machine.</param>
    /// <param name="original">The variable being edited, or null for a new one.</param>
    /// <param name="namesInScope">Every name already in the scope, to refuse a duplicate.</param>
    /// <param name="context">The variables %VAR% references expand against, for the preview.</param>
    /// <param name="fileSystem">For marking folders that do not exist.</param>
    public VariableEditorViewModel(
        EnvScope scope,
        EnvVariable? original,
        IEnumerable<string> namesInScope,
        IReadOnlyDictionary<string, string> context,
        IFileSystem fileSystem)
    {
        Scope = scope;
        _original = original;
        _context = context;
        _fileSystem = fileSystem;
        _otherNames = new HashSet<string>(namesInScope, EnvNames.Comparer);

        if (original is not null)
        {
            _otherNames.Remove(original.Name);
        }

        var raw = original?.RawValue ?? string.Empty;
        var (parts, trailing) = PathList.Split(raw);
        _trailingSeparator = trailing;

        _syncing = true;
        Name = original?.Name ?? string.Empty;
        IsExpandable = original?.IsExpandable ?? true;
        Text = raw;

        foreach (var part in parts)
        {
            Items.Add(new EditableItem(part, this));
        }

        IsListMode = original is not null && (EnvNames.IsListVariable(original.Name) || raw.Contains(PathList.Separator));
        _syncing = false;
        Update();
    }

    /// <summary>User or Machine.</summary>
    public EnvScope Scope { get; }

    /// <summary>Whether this creates a variable rather than editing one.</summary>
    public bool IsNew => _original is null;

    /// <summary>The dialog's title.</summary>
    public string Title => IsNew
        ? $"New {Scope.ToString().ToLowerInvariant()} variable"
        : $"Edit {Scope.ToString().ToLowerInvariant()} variable";

    /// <summary>Who the variable applies to, and what saving it needs.</summary>
    public string ScopeNote => Scope == EnvScope.Machine
        ? "Machine variables apply to everyone on this PC. Saving them needs administrator permission."
        : "User variables apply only to you.";

    /// <summary>The entries, while editing as a list.</summary>
    public ObservableCollection<EditableItem> Items { get; } = [];

    /// <summary>The variable's name.</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>Whether %VAR% references are expanded (REG_EXPAND_SZ) or kept as typed (REG_SZ).</summary>
    [ObservableProperty]
    public partial bool IsExpandable { get; set; }

    /// <summary>Whether the value is edited one entry per line rather than as one string.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextMode))]
    public partial bool IsListMode { get; set; }

    /// <summary>The value, while editing as one string.</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>The entry the list buttons act on.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveItemCommand), nameof(MoveUpCommand), nameof(MoveDownCommand))]
    public partial EditableItem? SelectedItem { get; set; }

    /// <summary>"Expands to: …", or empty when expansion changes nothing.</summary>
    [ObservableProperty]
    public partial string ExpandedPreview { get; set; } = string.Empty;

    /// <summary>Why the variable cannot be saved, or null.</summary>
    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>Something worth knowing that does not stop the save, or null.</summary>
    [ObservableProperty]
    public partial string? Warning { get; set; }

    /// <summary>Whether there is a valid change to review.</summary>
    [ObservableProperty]
    public partial bool CanSave { get; set; }

    /// <summary>Whether the value is edited as one string.</summary>
    public bool IsTextMode => !IsListMode;

    /// <summary>The value as it would be stored.</summary>
    public string Value => IsListMode ? PathList.Join(Items.Select(i => i.Text), _trailingSeparator) : Text;

    /// <summary>Moves an entry, for the up and down buttons and for drag and drop.</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= Items.Count)
        {
            return;
        }

        to = Math.Clamp(to, 0, Items.Count - 1);

        if (from != to)
        {
            var item = Items[from];
            Items.Move(from, to);
            SelectedItem = item;
            Update();
        }
    }

    /// <summary>The change to review, or null when nothing differs from the stored value.</summary>
    public VariableChange? BuildChange()
    {
        if (!CanSave)
        {
            return null;
        }

        var after = new EnvVariable(Scope, Name.Trim(), Value, IsExpandable ? EnvValueKind.ExpandString : EnvValueKind.String);
        return after == _original ? null : new VariableChange(Scope, after.Name, _original, after);
    }

    internal void OnItemChanged() => Update();

    internal (string Expanded, bool IsMissing) Evaluate(string raw)
    {
        var expanded = IsExpandable ? EnvExpander.Expand(raw, _context).Value : raw;
        var trimmed = expanded.Trim();
        var missing = trimmed.Length > 0 && WindowsPaths.IsFullyQualified(trimmed) && !_fileSystem.DirectoryExists(trimmed);
        return (expanded == raw ? string.Empty : expanded, missing);
    }

    partial void OnNameChanged(string value) => Update();

    partial void OnTextChanged(string value) => Update();

    partial void OnIsExpandableChanged(bool value)
    {
        foreach (var item in Items)
        {
            item.Refresh();
        }

        Update();
    }

    partial void OnIsListModeChanged(bool value)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;

        if (value)
        {
            Items.Clear();

            foreach (var part in PathList.Split(Text).Parts)
            {
                Items.Add(new EditableItem(part, this));
            }
        }
        else
        {
            Text = PathList.Join(Items.Select(i => i.Text), _trailingSeparator);
        }

        _syncing = false;
        Update();
    }

    [RelayCommand]
    private void AddItem()
    {
        var item = new EditableItem(string.Empty, this);
        var index = SelectedItem is null ? Items.Count : Items.IndexOf(SelectedItem) + 1;
        Items.Insert(index, item);
        SelectedItem = item;
        Update();
    }

    private bool HasSelectedItem() => SelectedItem is not null;

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void RemoveItem()
    {
        if (SelectedItem is null)
        {
            return;
        }

        var index = Items.IndexOf(SelectedItem);
        Items.RemoveAt(index);
        SelectedItem = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        Update();
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void MoveUp() => MoveSelected(-1);

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void MoveDown() => MoveSelected(1);

    private void MoveSelected(int delta)
    {
        if (SelectedItem is not null)
        {
            var from = Items.IndexOf(SelectedItem);
            Move(from, from + delta);
        }
    }

    private void Update()
    {
        if (_syncing)
        {
            return;
        }

        var name = Name.Trim();
        var value = Value;
        var scope = Scope.ToString().ToLowerInvariant();

        Error = name.Length == 0 ? "Enter a name."
            : !ChangeValidator.IsValidName(name) ? "Names cannot contain '=' or control characters, or start or end with a space."
            : _otherNames.Contains(name) ? $"There is already a {scope} variable called {name}."
            : value.Length > ChangeValidator.MaxValueLength ? $"The value is longer than {ChangeValidator.MaxValueLength} characters."
            : null;

        var caseOnly = _original is not null
            && EnvNames.Comparer.Equals(_original.Name, name)
            && !string.Equals(_original.Name, name, StringComparison.Ordinal);

        Warning = caseOnly
            ? $"Windows keeps a variable's name as it was first written, so it stays {_original!.Name}. To change only the capitals, delete it and create it again."
            : !IsExpandable && value.Count(c => c == '%') >= 2
                ? "The value contains %VARIABLES%, but they are only replaced when \"Expand %VARIABLES%\" is on (REG_EXPAND_SZ)."
                : IsListMode && Items.Any(i => i.IsMissing)
                    ? "Some folders do not exist. That is allowed, but they will do nothing."
                    : null;

        var expanded = IsListMode ? string.Empty : Evaluate(Text).Expanded;
        ExpandedPreview = expanded.Length == 0 ? string.Empty : "Expands to:  " + expanded;

        // A change of capitals alone is not saved, so on its own it is no change.
        var unchanged = _original is not null
            && EnvNames.Comparer.Equals(_original.Name, name)
            && _original.RawValue == value
            && _original.IsExpandable == IsExpandable;

        CanSave = Error is null && !unchanged;
    }
}

/// <summary>One entry while editing a list variable.</summary>
public sealed partial class EditableItem : ObservableObject
{
    private readonly VariableEditorViewModel _owner;

    /// <summary>Creates the entry.</summary>
    public EditableItem(string text, VariableEditorViewModel owner)
    {
        _owner = owner;
        Text = text;
    }

    /// <summary>The entry as it will be stored.</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>What it expands to, or empty when that is the same.</summary>
    public string Expanded => _owner.Evaluate(Text).Expanded;

    /// <summary>Whether it names a folder that does not exist.</summary>
    public bool IsMissing => _owner.Evaluate(Text).IsMissing;

    internal void Refresh()
    {
        OnPropertyChanged(nameof(Expanded));
        OnPropertyChanged(nameof(IsMissing));
    }

    partial void OnTextChanged(string value)
    {
        Refresh();
        _owner?.OnItemChanged();
    }
}
