using System.Globalization;

namespace WinLevers.Core.Updates;

/// <summary>How far apart the installed and the available version are.</summary>
public enum VersionGap
{
    /// <summary>One of them is not a version WinLevers can compare, such as "Unknown" or a KB number.</summary>
    Unknown,

    /// <summary>Only the third part or later differs: a fix release.</summary>
    Patch,

    /// <summary>The second part differs: new features, usually compatible.</summary>
    Minor,

    /// <summary>The first part differs: a new major version, which may change how the app works.</summary>
    Major,
}

/// <summary>Compares version strings the way winget prints them.</summary>
public static class VersionGaps
{
    /// <summary>The gap between two versions.</summary>
    /// <remarks>
    /// Compares the leading numbers of the dot-separated parts, so
    /// "14.32.31332.0" and "14.51.36247.0" are a minor gap and "1.16.5" and
    /// "2.5.5" a major one. A range such as "&lt; 4.0" is read as its number.
    /// </remarks>
    public static VersionGap Of(string? installed, string? available)
    {
        if (Parts(installed) is not { Count: > 0 } from || Parts(available) is not { Count: > 0 } to)
        {
            return VersionGap.Unknown;
        }

        if (from[0] != to[0])
        {
            return VersionGap.Major;
        }

        return Part(from, 1) != Part(to, 1) ? VersionGap.Minor : VersionGap.Patch;
    }

    private static long Part(List<long> parts, int index) => index < parts.Count ? parts[index] : 0;

    private static List<long>? Parts(string? version)
    {
        var text = version?.Trim().TrimStart('<', '>', '=', ' ', 'v', 'V');

        if (string.IsNullOrEmpty(text) || !char.IsAsciiDigit(text[0]))
        {
            return null;
        }

        var parts = new List<long>();

        foreach (var part in text.Split('.'))
        {
            var digits = new string([.. part.TakeWhile(char.IsAsciiDigit)]);

            if (digits.Length == 0 || !long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                break;
            }

            parts.Add(number);
        }

        return parts;
    }
}
