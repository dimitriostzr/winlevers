using WinLevers.Core.EnvVars.Analysis;

namespace WinLevers.Core.EnvVars;

/// <summary>Turns PATH edits (usually from several selected fixes) into one <see cref="ChangePlan"/>.</summary>
public static class PathFixPlanner
{
    private static readonly EnvScope[] s_scopes = [EnvScope.Machine, EnvScope.User];

    /// <remarks>
    /// Edits refer to entries by their position in <paramref name="state"/>, so they combine without interfering:
    /// a removal wins over a move of the same entry, and a moved entry lands before its anchor even if the anchor
    /// itself is removed.
    /// </remarks>
    public static ChangePlan Plan(EnvironmentState state, IEnumerable<PathEdit> edits)
    {
        var all = edits.ToList();
        var parts = s_scopes.ToDictionary(s => s, s => PathList.Split(state.Find(s, EnvNames.Path)?.RawValue));
        Validate(all, parts);

        var removed = all.OfType<RemoveEntry>().Select(e => (e.Scope, e.ScopeIndex)).ToHashSet();
        var replaced = new Dictionary<(EnvScope, int), string>();
        var kinds = new Dictionary<EnvScope, EnvValueKind>();
        foreach (var edit in all)
        {
            switch (edit)
            {
                case ReplaceEntry r:
                    replaced[(r.Scope, r.ScopeIndex)] = r.NewRaw;
                    break;
                case SetPathKind k:
                    kinds[k.Scope] = k.Kind;
                    break;
            }
        }

        var moves = all.OfType<MoveEntry>()
            .Where(m => !removed.Contains((m.Scope, m.ScopeIndex)))
            .GroupBy(m => (m.Scope, m.ScopeIndex))
            .Select(g => g.Last())
            .ToList();
        var movedOut = moves.Select(m => (m.Scope, m.ScopeIndex)).ToHashSet();

        string TextOf(EnvScope scope, int index) =>
            replaced.TryGetValue((scope, index), out var text) ? text : parts[scope].Parts[index];

        var changes = new List<VariableChange>();
        foreach (var scope in s_scopes)
        {
            var (items, trailing) = parts[scope];
            var result = new List<string>();
            for (var i = 0; i < items.Count; i++)
            {
                result.AddRange(moves.Where(m => m.TargetScope == scope && m.BeforeScopeIndex == i).Select(m => TextOf(m.Scope, m.ScopeIndex)));
                if (!removed.Contains((scope, i)) && !movedOut.Contains((scope, i)))
                {
                    result.Add(TextOf(scope, i));
                }
            }

            result.AddRange(moves
                .Where(m => m.TargetScope == scope && (m.BeforeScopeIndex is null || m.BeforeScopeIndex >= items.Count))
                .Select(m => TextOf(m.Scope, m.ScopeIndex)));

            var original = state.Find(scope, EnvNames.Path);
            var kind = kinds.TryGetValue(scope, out var k) ? k : original?.Kind ?? EnvValueKind.ExpandString;
            var value = PathList.Join(result, trailing);

            if (original is null)
            {
                if (result.Count > 0)
                {
                    changes.Add(new VariableChange(scope, EnvNames.Path, null, new EnvVariable(scope, EnvNames.Path, value, kind)));
                }
            }
            else if (value != original.RawValue || kind != original.Kind)
            {
                changes.Add(new VariableChange(scope, original.Name, original, original with { RawValue = value, Kind = kind }));
            }
        }

        return new ChangePlan(changes);
    }

    private static void Validate(List<PathEdit> edits, Dictionary<EnvScope, (List<string> Parts, bool TrailingSeparator)> parts)
    {
        foreach (var edit in edits)
        {
            var (scope, index) = edit switch
            {
                RemoveEntry r => (r.Scope, r.ScopeIndex),
                ReplaceEntry r => (r.Scope, r.ScopeIndex),
                MoveEntry m => (m.Scope, m.ScopeIndex),
                _ => (EnvScope.Machine, -1),
            };
            if (index != -1 && (!parts.TryGetValue(scope, out var p) || index < 0 || index >= p.Parts.Count))
            {
                throw new ArgumentException($"{edit} refers to an entry that does not exist in the {scope} PATH.", nameof(edits));
            }
        }
    }
}
