namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>
/// An edit to the Machine or User PATH. Entries are identified by their position in the analysed state,
/// so edits from several fixes can be combined in one go. See <see cref="PathFixPlanner"/>.
/// </summary>
public abstract record PathEdit
{
    /// <summary>Whether this edit changes the given scope's PATH.</summary>
    public abstract bool Touches(EnvScope scope);
}

/// <summary>Removes an entry.</summary>
/// <param name="Scope">The PATH it is in.</param>
/// <param name="ScopeIndex">Its position in that PATH.</param>
public sealed record RemoveEntry(EnvScope Scope, int ScopeIndex) : PathEdit
{
    /// <inheritdoc/>
    public override bool Touches(EnvScope scope) => Scope == scope;
}

/// <summary>Replaces an entry's text.</summary>
/// <param name="Scope">The PATH it is in.</param>
/// <param name="ScopeIndex">Its position in that PATH.</param>
/// <param name="NewRaw">The new text, as stored.</param>
public sealed record ReplaceEntry(EnvScope Scope, int ScopeIndex, string NewRaw) : PathEdit
{
    /// <inheritdoc/>
    public override bool Touches(EnvScope scope) => Scope == scope;
}

/// <summary>Moves an entry, possibly into the other scope's PATH.</summary>
/// <param name="Scope">The PATH it is in now.</param>
/// <param name="ScopeIndex">Its position in that PATH.</param>
/// <param name="TargetScope">The PATH it moves to.</param>
/// <param name="BeforeScopeIndex">Insert before this entry of <paramref name="TargetScope"/>; null appends.</param>
public sealed record MoveEntry(EnvScope Scope, int ScopeIndex, EnvScope TargetScope, int? BeforeScopeIndex) : PathEdit
{
    /// <inheritdoc/>
    public override bool Touches(EnvScope scope) => Scope == scope || TargetScope == scope;
}

/// <summary>Changes the registry type of a scope's PATH value.</summary>
/// <param name="Scope">Whose PATH.</param>
/// <param name="Kind">The new type.</param>
public sealed record SetPathKind(EnvScope Scope, EnvValueKind Kind) : PathEdit
{
    /// <inheritdoc/>
    public override bool Touches(EnvScope scope) => Scope == scope;
}
