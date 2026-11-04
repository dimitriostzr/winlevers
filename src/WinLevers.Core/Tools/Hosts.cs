using System.Net;
using System.Text;

namespace WinLevers.Core.Tools;

/// <summary>One line of the hosts file: an entry (on or commented out), a comment, or a blank line.</summary>
/// <param name="Raw">The line as it was, so comments and spacing survive a save.</param>
public sealed record HostsLine(string Raw)
{
    /// <summary>Whether it maps names to an address.</summary>
    public bool IsEntry { get; init; }

    /// <summary>Whether the entry is in force, rather than commented out.</summary>
    public bool Enabled { get; init; }

    /// <summary>The address names map to.</summary>
    public string Address { get; init; } = string.Empty;

    /// <summary>The names.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>The comment after the entry, if any.</summary>
    public string Comment { get; init; } = string.Empty;

    /// <summary>The package this line belongs to, if WinLevers added it as one.</summary>
    public string? Package { get; init; }

    /// <summary>Whether it does nothing: every "name" is an IP address, which Windows never looks up in the hosts file.</summary>
    public bool HasNoEffect => IsEntry && Names.Count > 0 && Names.All(n => IPAddress.TryParse(n, out _));

    /// <summary>Whether it blocks: maps to 0.0.0.0 or 127.0.0.1 (or ::), so the name goes nowhere.</summary>
    public bool Blocks => IsEntry && Address is "0.0.0.0" or "127.0.0.1" or "::" or "::1";

    /// <summary>An entry, written the way the hosts file expects.</summary>
    public static HostsLine Entry(string address, IEnumerable<string> names, bool enabled = true, string comment = "", string? package = null)
    {
        var list = names.ToList();
        var text = $"{address}\t{string.Join(' ', list)}" + (comment.Length > 0 ? $"\t# {comment}" : string.Empty);
        return new HostsLine(enabled ? text : "# " + text) { IsEntry = true, Enabled = enabled, Address = address, Names = list, Comment = comment, Package = package };
    }
}

/// <summary>A ready-made set of hosts entries added and removed together, between marker comments.</summary>
/// <param name="Name">"Block social media".</param>
/// <param name="Description">What it does.</param>
/// <param name="Names">The names it sends nowhere.</param>
public sealed record HostsPackage(string Name, string Description, IReadOnlyList<string> Names);

/// <summary>Reads and writes the hosts file's text, keeping every line it does not understand exactly as it was.</summary>
public static class HostsFile
{
    /// <summary>The marker that starts a package's lines.</summary>
    public const string BeginMarker = "# WinLevers package: ";

    /// <summary>The marker that ends them.</summary>
    public const string EndMarker = "# End of WinLevers package: ";

    /// <summary>Ready-made packages. Short and well known; a longer list can be imported from a file.</summary>
    public static IReadOnlyList<HostsPackage> Packages { get; } =
    [
        new("Block social media", "Facebook, Instagram, X, TikTok and Reddit, for focus time.",
            ["facebook.com", "www.facebook.com", "m.facebook.com", "instagram.com", "www.instagram.com", "twitter.com", "www.twitter.com", "x.com", "www.x.com",
             "tiktok.com", "www.tiktok.com", "reddit.com", "www.reddit.com", "old.reddit.com"]),
        new("Block common ad servers", "The best-known ad and tracking servers. Pages may show gaps where ads were.",
            ["doubleclick.net", "ad.doubleclick.net", "googleads.g.doubleclick.net", "pagead2.googlesyndication.com", "adservice.google.com",
             "ads.yahoo.com", "adserver.yahoo.com", "ads.linkedin.com", "analytics.twitter.com", "ads-api.twitter.com", "an.facebook.com",
             "pixel.facebook.com", "ads.pubmatic.com", "ib.adnxs.com", "secure.adnxs.com", "ads.rubiconproject.com", "track.adform.net",
             "static.criteo.net", "bidder.criteo.com", "ad.360yield.com", "ads.yieldmo.com", "c.amazon-adsystem.com", "aax.amazon-adsystem.com",
             "s.amazon-adsystem.com", "taboola.com", "trc.taboola.com", "outbrain.com", "widgets.outbrain.com", "scorecardresearch.com", "sb.scorecardresearch.com"]),
        new("Block gambling sites", "A short list of the largest betting sites.",
            ["bet365.com", "www.bet365.com", "williamhill.com", "www.williamhill.com", "betway.com", "www.betway.com", "pokerstars.com", "www.pokerstars.com",
             "888.com", "www.888.com", "unibet.com", "www.unibet.com", "betfair.com", "www.betfair.com"]),
    ];

    /// <summary>Every line, with entries read and package lines labelled.</summary>
    public static IReadOnlyList<HostsLine> Parse(string text)
    {
        var lines = new List<HostsLine>();
        string? package = null;

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();

            if (line.StartsWith(BeginMarker, StringComparison.Ordinal))
            {
                package = line[BeginMarker.Length..].Trim();
                lines.Add(new HostsLine(raw) { Package = package });
                continue;
            }

            if (line.StartsWith(EndMarker, StringComparison.Ordinal))
            {
                lines.Add(new HostsLine(raw) { Package = package });
                package = null;
                continue;
            }

            lines.Add(Read(raw) with { Package = package });
        }

        // A trailing newline is not an extra blank line.
        if (lines.Count > 0 && lines[^1].Raw.Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    /// <summary>The lines as the file's text, ending with a newline.</summary>
    public static string Write(IEnumerable<HostsLine> lines)
    {
        var sb = new StringBuilder();

        foreach (var line in lines)
        {
            sb.Append(line.Raw).Append("\r\n");
        }

        return sb.ToString();
    }

    /// <summary>The lines with a package added at the end, or unchanged when it is there already.</summary>
    public static IReadOnlyList<HostsLine> Add(IReadOnlyList<HostsLine> lines, HostsPackage package)
    {
        if (lines.Any(l => l.Package == package.Name))
        {
            return lines;
        }

        var result = lines.ToList();
        result.Add(new HostsLine(string.Empty));
        result.Add(new HostsLine(BeginMarker + package.Name) { Package = package.Name });
        result.AddRange(package.Names.Select(n => HostsLine.Entry("0.0.0.0", [n], package: package.Name)));
        result.Add(new HostsLine(EndMarker + package.Name) { Package = package.Name });
        return result;
    }

    /// <summary>The lines without a package's, and without the blank line before it.</summary>
    public static IReadOnlyList<HostsLine> Remove(IReadOnlyList<HostsLine> lines, string package)
    {
        var result = new List<HostsLine>();

        foreach (var line in lines)
        {
            if (line.Package == package)
            {
                if (result.Count > 0 && result[^1].Raw.Trim().Length == 0 && result[^1].Package is null)
                {
                    result.RemoveAt(result.Count - 1);
                }

                continue;
            }

            result.Add(line);
        }

        return result;
    }

    /// <summary>The entries in a hosts-format block list, such as one downloaded from a list maintainer.</summary>
    public static IReadOnlyList<string> NamesIn(string text) =>
        [.. Parse(text).Where(l => l.IsEntry && l.Enabled && l.Blocks).SelectMany(l => l.Names).Where(n => n is not ("localhost" or "localhost.localdomain" or "local" or "broadcasthost" or "0.0.0.0")).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static HostsLine Read(string raw)
    {
        var line = raw.Trim();
        var enabled = true;

        if (line.StartsWith('#'))
        {
            enabled = false;
            line = line.TrimStart('#').Trim();
        }

        var hash = line.IndexOf('#');
        var comment = hash >= 0 ? line[(hash + 1)..].Trim() : string.Empty;
        var parts = (hash >= 0 ? line[..hash] : line).Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

        return parts.Length >= 2 && IPAddress.TryParse(parts[0], out _)
            ? new HostsLine(raw) { IsEntry = true, Enabled = enabled, Address = parts[0], Names = parts[1..], Comment = comment }
            : new HostsLine(raw);
    }
}

/// <summary>Reads the hosts file; writing it needs administrator rights and goes through the helper.</summary>
public interface IHostsStore
{
    /// <summary>The hosts file's path.</summary>
    string Path { get; }

    /// <summary>Its text. Never throws: a problem is returned instead.</summary>
    (string Text, string? Problem) Read();

    /// <summary>Keeps a copy of the current text before a save, and returns where.</summary>
    string? Backup(string text);

    /// <summary>The copies kept, newest first.</summary>
    IReadOnlyList<(string Path, DateTimeOffset When)> Backups();
}
