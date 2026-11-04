using System.Text;

namespace WinLevers.Core.EnvVars;

/// <summary>A value with its %VAR% references replaced.</summary>
/// <param name="Value">The expanded text.</param>
/// <param name="Unresolved">The names of references that were left as they were, because no such variable exists.</param>
public sealed record ExpansionResult(string Value, IReadOnlyList<string> Unresolved);

/// <summary>%VAR% expansion with the same rules as ExpandEnvironmentStrings.</summary>
public static class EnvExpander
{
    /// <summary>
    /// Replaces each %NAME% with its value. Unknown references are left as-is, and their closing '%' may start
    /// the next reference, which is what Windows does. Expansion is a single pass: values are not re-expanded.
    /// </summary>
    public static ExpansionResult Expand(string raw, IReadOnlyDictionary<string, string> variables)
    {
        if (!raw.Contains('%'))
        {
            return new ExpansionResult(raw, []);
        }

        var sb = new StringBuilder(raw.Length * 2);
        List<string>? unresolved = null;
        var i = 0;
        while (i < raw.Length)
        {
            var start = raw.IndexOf('%', i);
            if (start < 0)
            {
                sb.Append(raw, i, raw.Length - i);
                break;
            }

            sb.Append(raw, i, start - i);
            var end = raw.IndexOf('%', start + 1);
            if (end < 0)
            {
                sb.Append(raw, start, raw.Length - start);
                break;
            }

            var name = raw.Substring(start + 1, end - start - 1);
            if (name.Length > 0 && variables.TryGetValue(name, out var value))
            {
                sb.Append(value);
                i = end + 1;
            }
            else
            {
                sb.Append(raw, start, end - start);
                if (LooksLikeVariableName(name))
                {
                    (unresolved ??= []).Add(name);
                }

                i = end;
            }
        }

        return new ExpansionResult(sb.ToString(), unresolved ?? (IReadOnlyList<string>)[]);
    }

    /// <summary>Whether text between two '%' is plausibly meant as a reference, unlike the "\foo" in "100%\foo%".</summary>
    private static bool LooksLikeVariableName(string name) =>
        name.Length > 0
        && name.Trim().Length == name.Length
        && !name.Any(c => c is '\\' or '/' or ':' or ';' or '"' or '=' || char.IsControl(c));
}
