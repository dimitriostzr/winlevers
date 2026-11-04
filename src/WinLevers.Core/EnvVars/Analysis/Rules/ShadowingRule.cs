namespace WinLevers.Core.EnvVars.Analysis.Rules;

/// <summary>
/// Commands that exist in more than one PATH folder: the first folder wins and the others are hidden.
/// Reported once per (winning folder, hidden folder) pair. Machine-hides-User cases get their own rule id,
/// because Windows always puts the machine PATH first. (User entries can never hide machine entries.)
/// </summary>
public sealed class ShadowingRule : IPathRule
{
    /// <inheritdoc/>
    public IEnumerable<Finding> Evaluate(PathContext context)
    {
        var owners = new Dictionary<string, Location>(StringComparer.OrdinalIgnoreCase);
        var seenDirectories = new HashSet<string>(PathNormalizer.Comparer);
        var pairs = new Dictionary<(string Winner, string Hidden), Pair>();

        foreach (var entry in context.Entries.Where(e => e.IsCheckable))
        {
            foreach (var directory in entry.Directories)
            {
                var key = PathNormalizer.Normalize(directory);
                if (!seenDirectories.Add(key) || !context.DirectoryExists(directory))
                {
                    continue; // duplicates are reported by DuplicateRule
                }

                foreach (var (command, file) in Commands(context, directory))
                {
                    if (owners.TryGetValue(command, out var winner))
                    {
                        if (file.IsAppExecutionAlias)
                        {
                            continue; // a Store alias losing to a real program is what people want
                        }

                        var pairKey = (PathNormalizer.Normalize(winner.Directory), key);
                        if (!pairs.TryGetValue(pairKey, out var pair))
                        {
                            pair = new Pair(winner.Entry, winner.Directory, entry, directory);
                            pairs[pairKey] = pair;
                        }

                        pair.Commands.Add(new Shadowed(command, winner.File, file));
                    }
                    else
                    {
                        owners[command] = new Location(entry, directory, file);
                    }
                }
            }
        }

        return pairs.Values.Select(ToFinding);
    }

    /// <summary>The command names a folder provides, each with the file PATHEXT priority picks.</summary>
    private static IEnumerable<(string Command, FileEntry File)> Commands(PathContext context, string directory)
    {
        var extensions = context.PathExtensions;
        return context.GetFiles(directory)
            .Select(f => (File: f, Rank: IndexOf(extensions, Path.GetExtension(f.Name))))
            .Where(x => x.Rank >= 0)
            .GroupBy(x => Path.GetFileNameWithoutExtension(x.File.Name), StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.MinBy(x => x.Rank).File));
    }

    private static int IndexOf(IReadOnlyList<string> extensions, string extension)
    {
        for (var i = 0; i < extensions.Count; i++)
        {
            if (string.Equals(extensions[i], extension, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static Finding ToFinding(Pair pair)
    {
        var names = pair.Commands.Select(c => c.Command).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var nameList = Text.List(names);
        var one = names.Count == 1;
        var crossScope = pair.WinnerEntry.Scope == EnvScope.Machine && pair.HiddenEntry.Scope == EnvScope.User;
        var ruleId = crossScope ? RuleIds.ScopeOrder : RuleIds.Shadowing;
        var fix = CreateFix(pair, crossScope);
        IReadOnlyList<PathEntry> entries = [pair.WinnerEntry, pair.HiddenEntry];

        var aliases = pair.Commands.Where(c => c.Winner.IsAppExecutionAlias && !c.Hidden.IsAppExecutionAlias).ToList();
        if (aliases.Count > 0)
        {
            var aliasNames = Text.List(aliases.Select(c => c.Command).ToList());
            return new Finding(
                ruleId,
                Severity.Warning,
                $"Typing {aliases[0].Command} opens the Microsoft Store",
                $"The Microsoft Store shortcut for {aliasNames} in {pair.WinnerDirectory} comes before " +
                $"{pair.HiddenDirectory}, so it runs instead of the program you installed. Move {pair.HiddenDirectory} " +
                "higher, or turn the shortcut off in Settings > Apps > Advanced app settings > App execution aliases.",
                entries,
                fix);
        }

        if (crossScope)
        {
            return new Finding(
                ruleId,
                Severity.Warning,
                one ? $"Your copy of {nameList} never runs" : $"Your copies of {nameList} never run",
                $"Windows always searches the machine PATH before your user PATH. {pair.WinnerDirectory} also has " +
                $"{nameList}, so {(one ? "that copy runs" : "those copies run")} instead of the " +
                $"{(one ? "one" : "ones")} in {pair.HiddenDirectory}. To use yours, move {pair.HiddenDirectory} into " +
                $"the machine PATH above {pair.WinnerDirectory}.",
                entries,
                fix);
        }

        return new Finding(
            ruleId,
            Severity.Info,
            $"{nameList} in {pair.HiddenDirectory} {(one ? "is" : "are")} overridden",
            $"{pair.WinnerDirectory} comes earlier in PATH and has {nameList} too, so its " +
            $"{(one ? "copy runs" : "copies run")}. This is often on purpose. Only change it if the wrong version runs.",
            entries,
            fix);
    }

    private static ProposedFix? CreateFix(Pair pair, bool crossScope)
    {
        if (pair.WinnerEntry == pair.HiddenEntry)
        {
            return null; // both folders come from the same %VAR%
        }

        var move = new MoveEntry(pair.HiddenEntry.Scope, pair.HiddenEntry.ScopeIndex, pair.WinnerEntry.Scope, pair.WinnerEntry.ScopeIndex);
        var description = crossScope
            ? $"Move {pair.HiddenDirectory} into the machine PATH, above {pair.WinnerDirectory}"
            : $"Move {pair.HiddenDirectory} above {pair.WinnerDirectory}";
        return new ProposedFix(description + ". This affects every program in both folders.", [move]);
    }

    private sealed record Location(PathEntry Entry, string Directory, FileEntry File);

    private sealed record Shadowed(string Command, FileEntry Winner, FileEntry Hidden);

    private sealed record Pair(PathEntry WinnerEntry, string WinnerDirectory, PathEntry HiddenEntry, string HiddenDirectory)
    {
        public List<Shadowed> Commands { get; } = [];
    }
}
