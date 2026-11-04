using System.Globalization;

namespace WinLevers.Core.SystemInfo;

/// <summary>One fact about the PC.</summary>
/// <param name="Label">What it is, such as "Processor".</param>
/// <param name="Value">Its value, as people read it.</param>
public sealed record InfoItem(string Label, string Value);

/// <summary>A group of facts: the processor, memory, one network adapter and so on.</summary>
/// <param name="Title">What the group is about.</param>
/// <param name="Glyph">Its icon.</param>
/// <param name="Items">The facts, in reading order.</param>
public sealed record InfoSection(string Title, string Glyph, IReadOnlyList<InfoItem> Items);

/// <summary>Everything read about the PC, with what could not be read.</summary>
/// <param name="Sections">The groups of facts.</param>
/// <param name="Problems">What could not be read, and why.</param>
public sealed record SystemReport(IReadOnlyList<InfoSection> Sections, IReadOnlyList<string> Problems)
{
    /// <summary>The value of a fact in a section, or null.</summary>
    public string? Find(string section, string label) =>
        Sections.FirstOrDefault(s => s.Title == section)?.Items.FirstOrDefault(i => i.Label == label)?.Value;
}

/// <summary>Reads what there is to know about this PC. No administrator rights needed.</summary>
public interface ISystemInfoReader
{
    /// <summary>Reads everything. Never throws: a part that cannot be read is in the problems.</summary>
    Task<SystemReport> ReadAsync(CancellationToken cancellationToken = default);
}

/// <summary>Asks a public service which address the internet sees this PC as.</summary>
/// <remarks>The one network request in the System page, sent only when the user asks.</remarks>
public interface IPublicAddress
{
    /// <summary>The public IP address, or null with a reason. Never throws.</summary>
    Task<(string? Address, string? Problem)> LookUpAsync(CancellationToken cancellationToken = default);
}

/// <summary>Turning raw numbers into the words the System page shows.</summary>
public static class InfoFormat
{
    /// <summary>"16 GB", "512 MB", "1.9 TB": binary units, one decimal where it helps.</summary>
    public static string Bytes(double bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB", "PB"];
        var unit = 0;

        while (bytes >= 1024 && unit < units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{bytes:0} bytes"
            : bytes >= 100 || Math.Abs(bytes - Math.Round(bytes)) < 0.05
                ? string.Create(CultureInfo.CurrentCulture, $"{bytes:0} {units[unit]}")
                : string.Create(CultureInfo.CurrentCulture, $"{bytes:0.0} {units[unit]}");
    }

    /// <summary>"3 days, 4 hours", "2 hours, 5 minutes", "12 minutes".</summary>
    public static string Duration(TimeSpan span)
    {
        static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

        return span.TotalDays >= 1 ? $"{Plural((int)span.TotalDays, "day")}, {Plural(span.Hours, "hour")}"
            : span.TotalHours >= 1 ? $"{Plural((int)span.TotalHours, "hour")}, {Plural(span.Minutes, "minute")}"
            : Plural(Math.Max(0, (int)span.TotalMinutes), "minute");
    }

    /// <summary>"1 Gbps", "866.7 Mbps": a link speed in bits per second.</summary>
    public static string Speed(long bitsPerSecond) => bitsPerSecond switch
    {
        <= 0 => "Unknown",
        >= 1_000_000_000 => string.Create(CultureInfo.CurrentCulture, $"{bitsPerSecond / 1e9:0.#} Gbps"),
        >= 1_000_000 => string.Create(CultureInfo.CurrentCulture, $"{bitsPerSecond / 1e6:0.#} Mbps"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bitsPerSecond / 1e3:0.#} Kbps"),
    };

    /// <summary>"00-1A-7D-DA-71-13" for six bytes; empty for none.</summary>
    public static string Mac(byte[] bytes) => bytes.Length == 0 ? string.Empty : string.Join('-', bytes.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    /// <summary>A WMI date (20260803120000.000000+060) as a local date, or null.</summary>
    public static DateTimeOffset? WmiDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 14
            || !DateTime.TryParseExact(value[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return null;
        }

        var offset = value.Length >= 25 && int.TryParse(value[21..25], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var minutes)
            ? TimeSpan.FromMinutes(minutes)
            : TimeSpan.Zero;

        return new DateTimeOffset(local, offset);
    }
}
