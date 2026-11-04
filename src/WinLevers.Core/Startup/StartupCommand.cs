using System.Text.RegularExpressions;
using WinLevers.Core.EnvVars;

namespace WinLevers.Core.Startup;

/// <summary>Finds the file a startup command actually runs.</summary>
/// <remarks>
/// Commands come in every shape Windows accepts: quoted, unquoted with spaces
/// in the path, %VARIABLES%, a bare file name found in System32, a service's
/// <c>\SystemRoot\</c> form, and <c>rundll32</c> running a DLL, where the DLL is
/// what matters. The answer is the file whose signature and dates describe the
/// item, or null when the command does not name one.
/// </remarks>
public static partial class StartupCommand
{
    /// <summary>The file a command runs, expanded and made absolute, or null.</summary>
    /// <param name="command">The command as registered.</param>
    /// <param name="variables">What %VARIABLES% expand to; SystemRoot is needed for bare names.</param>
    public static string? ImageOf(string command, IReadOnlyDictionary<string, string> variables)
    {
        var text = command.Trim();

        if (text.Length == 0)
        {
            return null;
        }

        var image = FirstPath(text, out var rest);

        if (image is null)
        {
            return null;
        }

        image = Absolute(image, variables);

        // rundll32 is a host; the DLL it is told to load is the program.
        if (System.IO.Path.GetFileName(image).Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase))
        {
            var dll = rest.Trim().Trim('"');
            var comma = dll.IndexOf(',');

            if (comma > 0)
            {
                dll = dll[..comma].Trim().Trim('"');
            }

            if (dll.Length > 0)
            {
                return Absolute(dll, variables);
            }
        }

        return image;
    }

    /// <summary>Makes a registered path absolute the way Windows would resolve it.</summary>
    public static string Absolute(string path, IReadOnlyDictionary<string, string> variables)
    {
        var p = EnvExpander.Expand(path.Trim().Trim('"'), variables).Value;
        var systemRoot = variables.GetValueOrDefault("SystemRoot", @"C:\Windows");

        if (p.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            p = p[4..];
        }

        if (p.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
        {
            p = systemRoot + p[@"\SystemRoot".Length..];
        }
        else if (p.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase))
        {
            p = $@"{systemRoot}\{p}";
        }
        else if (!WindowsPaths.IsFullyQualified(p) && !p.Contains('\\') && !p.Contains('/'))
        {
            // A bare name: Windows finds these in System32.
            p = $@"{systemRoot}\System32\{p}";
        }

        return p;
    }

    private static string? FirstPath(string text, out string rest)
    {
        if (text[0] == '"')
        {
            var end = text.IndexOf('"', 1);

            if (end < 0)
            {
                rest = string.Empty;
                return text[1..];
            }

            rest = text[(end + 1)..];
            return text[1..end];
        }

        // Unquoted, possibly with spaces in the path: the shortest prefix that
        // ends in a runnable extension, followed by a space, a comma or the end.
        var match = Runnable().Match(text);

        if (match.Success)
        {
            rest = text[match.Groups[1].Length..];
            return match.Groups[1].Value;
        }

        var space = text.IndexOf(' ');
        rest = space < 0 ? string.Empty : text[space..];
        return space < 0 ? text : text[..space];
    }

    [GeneratedRegex(@"^(.+?\.(?:exe|com|bat|cmd|dll|scr|cpl|vbs|vbe|js|jse|wsf|ps1|msc|lnk))(?=[\s,]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Runnable();
}
