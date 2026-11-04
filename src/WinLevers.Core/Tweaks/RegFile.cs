using System.Globalization;
using System.Text;
using WinLevers.Core.Registry;

namespace WinLevers.Core.Tweaks;

/// <summary>One value a .reg file sets or deletes.</summary>
/// <param name="Hive">HKCU or HKLM.</param>
/// <param name="Key">The key under the hive.</param>
/// <param name="Name">The value's name; empty for the default value.</param>
/// <param name="Value">What to write, or null to delete it.</param>
public sealed record RegEntry(RegistryHive Hive, string Key, string Name, RegistryValue? Value);

/// <summary>What a .reg file holds: the values WinLevers can apply, and the lines it cannot, with why.</summary>
public sealed record RegFileContents(IReadOnlyList<RegEntry> Entries, IReadOnlyList<string> Skipped);

/// <summary>Reads the format regedit exports (REGEDIT4 and Windows Registry Editor Version 5.00).</summary>
/// <remarks>
/// Only what WinLevers can write, journal and undo is taken: string, DWORD,
/// QWORD, expandable string and binary values, and deleting a value. Deleting
/// a whole key, multi-string values and hives other than HKCU and HKLM are
/// listed as skipped, never half-applied.
/// </remarks>
public static class RegFile
{
    /// <summary>Reads a .reg file's text.</summary>
    public static RegFileContents Parse(string text)
    {
        var entries = new List<RegEntry>();
        var skipped = new List<string>();
        (RegistryHive Hive, string Key)? current = null;
        var keySkipped = false;

        foreach (var line in Lines(text))
        {
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith("Windows Registry Editor", StringComparison.OrdinalIgnoreCase) || line.Equals("REGEDIT4", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var path = line[1..^1].Trim();
                keySkipped = false;
                current = null;

                if (path.StartsWith('-'))
                {
                    skipped.Add($"[{path}]: deleting a whole key is not something WinLevers does; delete its values instead.");
                    keySkipped = true;
                    continue;
                }

                if (Root(path) is { } root)
                {
                    current = root;
                }
                else
                {
                    skipped.Add($"[{path}]: only HKEY_CURRENT_USER and HKEY_LOCAL_MACHINE are supported.");
                    keySkipped = true;
                }

                continue;
            }

            if (keySkipped)
            {
                continue;
            }

            if (current is not { } key)
            {
                skipped.Add($"{Short(line)}: a value before any [key].");
                continue;
            }

            if (Value(line) is not { } parsed)
            {
                skipped.Add($"{Short(line)}: not a value line WinLevers can read.");
                continue;
            }

            if (parsed.Problem is { } problem)
            {
                skipped.Add($"{Short(line)}: {problem}");
                continue;
            }

            entries.Add(new RegEntry(key.Hive, key.Key, parsed.Name, parsed.Value));
        }

        return new RegFileContents(entries, skipped);
    }

    // Lines with continuations (a trailing backslash) joined, trimmed.
    private static IEnumerable<string> Lines(string text)
    {
        var sb = new StringBuilder();

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();

            if (line.EndsWith('\\') && !line.TrimStart().StartsWith('['))
            {
                sb.Append(line[..^1].Trim());
                continue;
            }

            sb.Append(sb.Length > 0 ? line.Trim() : line.Trim());
            yield return sb.ToString();
            sb.Clear();
        }

        if (sb.Length > 0)
        {
            yield return sb.ToString();
        }
    }

    private static (RegistryHive, string)? Root(string path)
    {
        var slash = path.IndexOf('\\');
        var hive = slash < 0 ? path : path[..slash];
        var rest = slash < 0 ? string.Empty : path[(slash + 1)..];

        return hive.ToUpperInvariant() switch
        {
            "HKEY_CURRENT_USER" or "HKCU" => (RegistryHive.CurrentUser, rest),
            "HKEY_LOCAL_MACHINE" or "HKLM" => (RegistryHive.LocalMachine, rest),
            _ => null,
        };
    }

    private static (string Name, RegistryValue? Value, string? Problem)? Value(string line)
    {
        string name;
        string rest;

        if (line.StartsWith('@'))
        {
            name = string.Empty;
            rest = line[1..].TrimStart();
        }
        else if (line.StartsWith('"'))
        {
            var (quoted, end) = Quoted(line, 0);

            if (quoted is null)
            {
                return null;
            }

            name = quoted;
            rest = line[end..].TrimStart();
        }
        else
        {
            return null;
        }

        if (!rest.StartsWith('='))
        {
            return null;
        }

        rest = rest[1..].Trim();

        if (rest == "-")
        {
            return (name, null, null);
        }

        if (rest.StartsWith('"'))
        {
            var (text, _) = Quoted(rest, 0);
            return text is null ? null : (name, RegistryValue.String(text), null);
        }

        if (rest.StartsWith("dword:", StringComparison.OrdinalIgnoreCase))
        {
            return uint.TryParse(rest[6..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var dword)
                ? (name, RegistryValue.DWord(unchecked((int)dword)), null)
                : (name, null, "the DWORD is not a hexadecimal number.");
        }

        if (rest.StartsWith("hex", StringComparison.OrdinalIgnoreCase))
        {
            var colon = rest.IndexOf(':');

            if (colon < 3)
            {
                return (name, null, "the hex value has no data.");
            }

            var kind = rest[3..colon].Trim('(', ')');
            var bytes = Bytes(rest[(colon + 1)..]);

            if (bytes is null)
            {
                return (name, null, "the hex data does not read.");
            }

            return kind.ToLowerInvariant() switch
            {
                "" or "3" => (name, RegistryValue.Binary(bytes), null),
                "2" => (name, RegistryValue.ExpandString(Utf16(bytes)), null),
                "1" => (name, RegistryValue.String(Utf16(bytes)), null),
                "4" => bytes.Length == 4 ? (name, RegistryValue.DWord(BitConverter.ToInt32(bytes)), null) : (name, null, "a DWORD must be four bytes."),
                "b" => bytes.Length == 8 ? (name, RegistryValue.QWord(BitConverter.ToInt64(bytes)), null) : (name, null, "a QWORD must be eight bytes."),
                "7" => (name, null, "multi-string values are not supported."),
                _ => (name, null, $"value type hex({kind}) is not supported."),
            };
        }

        return null;
    }

    // A quoted string with regedit's escapes: \\ and \".
    private static (string? Text, int End) Quoted(string line, int start)
    {
        var sb = new StringBuilder();

        for (var i = start + 1; i < line.Length; i++)
        {
            var c = line[i];

            if (c == '\\' && i + 1 < line.Length)
            {
                sb.Append(line[++i]);
            }
            else if (c == '"')
            {
                return (sb.ToString(), i + 1);
            }
            else
            {
                sb.Append(c);
            }
        }

        return (null, line.Length);
    }

    private static byte[]? Bytes(string hex)
    {
        var parts = hex.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var bytes = new byte[parts.Length];

        for (var i = 0; i < parts.Length; i++)
        {
            if (!byte.TryParse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return null;
            }
        }

        return bytes;
    }

    // REG_SZ and REG_EXPAND_SZ in hex are UTF-16 with a terminating null.
    private static string Utf16(byte[] bytes) => Encoding.Unicode.GetString(bytes).TrimEnd('\0');

    private static string Short(string line) => line.Length > 60 ? line[..60] + "…" : line;
}
