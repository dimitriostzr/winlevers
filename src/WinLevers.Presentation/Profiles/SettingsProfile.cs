using System.Text.Json;
using System.Text.Json.Serialization;
using WinLevers.Core.Apply;

namespace WinLevers.Presentation.Profiles;

/// <summary>A tweak in a profile: which one, and whether it is to be on or off.</summary>
/// <param name="Id">The tweak's id in the catalogue.</param>
/// <param name="On">On, or off (Windows' default).</param>
public sealed record ProfileTweak(string Id, bool On);

/// <summary>A power setting in a profile: which one, plugged in or on battery, and its value.</summary>
/// <param name="Id">The setting's id in the power catalogue.</param>
/// <param name="PluggedIn">Plugged in (AC) or on battery (DC).</param>
/// <param name="Value">Seconds for a time, the choice's number otherwise.</param>
public sealed record ProfilePower(string Id, bool PluggedIn, uint Value);

/// <summary>A set of Windows settings to share: tweaks, power settings, firewall packages and app permissions.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Description">What it is for, in the author's words.</param>
/// <param name="Author">Who made it, as they wrote it.</param>
/// <param name="Machine">The PC it was saved on.</param>
/// <param name="SavedUtc">When.</param>
/// <param name="Tweaks">Tweaks, each on or off.</param>
/// <param name="Power">Power settings, each with a value.</param>
/// <param name="FirewallPackages">Built-in firewall packages to apply, by id.</param>
/// <param name="Permissions">App permissions, one rule per app and lever.</param>
/// <remarks>
/// A profile names only things WinLevers already knows: a tweak by its id,
/// a power setting by its id, a firewall package that ships with the app, a
/// permission lever by its id. It never carries a registry path, a command
/// or a rule definition, so a profile from someone else can do no more than
/// tick boxes in WinLevers would, and every change still goes through the
/// preview. Anything a profile names that this build does not know is shown
/// and left alone.
/// </remarks>
public sealed record SettingsProfile(
    string Name,
    string Description,
    string Author,
    string Machine,
    DateTimeOffset SavedUtc,
    IReadOnlyList<ProfileTweak> Tweaks,
    IReadOnlyList<ProfilePower> Power,
    IReadOnlyList<string> FirewallPackages,
    IReadOnlyList<ProfileRule> Permissions)
{
    /// <summary>The file extension, which the installer opens with WinLevers.</summary>
    public const string Extension = ".winlevers";

    /// <summary>The on-disk format this build writes. Format 1 was permissions only.</summary>
    public const int Format = 2;

    /// <summary>What the file says it is, so another app's JSON is not mistaken for a profile.</summary>
    public const string Kind = "winlevers-profile";

    /// <summary>The largest file read: far above any real profile, small enough that a hostile one cannot exhaust memory.</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    private const int MaxItems = 20_000;
    private const int MaxText = 2_000;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 16,
    };

    /// <summary>An empty profile, to start building.</summary>
    public static SettingsProfile Empty(string name, string machine, DateTimeOffset now) =>
        new(name, string.Empty, string.Empty, machine, now, [], [], [], []);

    /// <summary>Whether it holds nothing to apply.</summary>
    public bool IsEmpty => Tweaks.Count + Power.Count + FirewallPackages.Count + Permissions.Count == 0;

    /// <summary>"12 tweaks · 6 power settings · 1 firewall package · 41 app permissions".</summary>
    public string Contents
    {
        get
        {
            var parts = new List<string>();

            void Add(int count, string one, string many)
            {
                if (count > 0)
                {
                    parts.Add(count == 1 ? $"1 {one}" : $"{count} {many}");
                }
            }

            Add(Tweaks.Count, "tweak", "tweaks");
            Add(Power.Count, "power setting", "power settings");
            Add(FirewallPackages.Count, "firewall package", "firewall packages");
            Add(Permissions.Count, "app permission", "app permissions");
            return parts.Count == 0 ? "Nothing in it yet" : string.Join(" · ", parts);
        }
    }

    /// <summary>The profile as the JSON a .winlevers file holds.</summary>
    public string ToJson() => JsonSerializer.Serialize(new Envelope(Kind, Format, this), Options);

    /// <summary>Reads a profile, from this build or an older one; a permissions-only profile from format 1 becomes a profile with permissions only.</summary>
    /// <exception cref="InvalidDataException">The text is not a profile this build can read.</exception>
    public static SettingsProfile FromJson(string json)
    {
        if (json.Length > MaxBytes)
        {
            throw new InvalidDataException("This file is too large to be a WinLevers profile.");
        }

        Envelope? envelope;

        try
        {
            envelope = JsonSerializer.Deserialize<Envelope>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("This file is not a WinLevers profile.", exception);
        }

        if (envelope?.Format == 1)
        {
            // Format 1 files hold permissions only, under the same envelope.
            var old = Profile.FromJson(json);
            return Checked(new SettingsProfile(old.Name, string.Empty, string.Empty, old.Machine, old.SavedUtc, [], [], [], old.Rules));
        }

        if (envelope?.Profile is null || (envelope.Kind is not null && envelope.Kind != Kind))
        {
            throw new InvalidDataException("This file is not a WinLevers profile.");
        }

        if (envelope.Format > Format)
        {
            throw new InvalidDataException($"This profile was made by a newer WinLevers (format {envelope.Format}); this one reads up to format {Format}.");
        }

        return Checked(envelope.Profile);
    }

    // Shapes a hand-edited or hostile file could have that the rest of the
    // app should never see: missing lists, huge lists, huge text.
    private static SettingsProfile Checked(SettingsProfile profile)
    {
        var fixedUp = profile with
        {
            Name = Clip(profile.Name) is { Length: > 0 } name ? name : "Untitled profile",
            Description = Clip(profile.Description),
            Author = Clip(profile.Author),
            Machine = Clip(profile.Machine),
            Tweaks = profile.Tweaks ?? [],
            Power = profile.Power ?? [],
            FirewallPackages = profile.FirewallPackages ?? [],
            Permissions = profile.Permissions ?? [],
        };

        if (fixedUp.Tweaks.Count + fixedUp.Power.Count + fixedUp.FirewallPackages.Count + fixedUp.Permissions.Count > MaxItems)
        {
            throw new InvalidDataException("This profile holds more settings than any real one could.");
        }

        if (fixedUp.Tweaks.Any(t => t?.Id is null) || fixedUp.Power.Any(p => p?.Id is null) || fixedUp.FirewallPackages.Any(f => f is null)
            || fixedUp.Permissions.Any(r => r?.App is null || r.LeverId is null || r.Value is null))
        {
            throw new InvalidDataException("This profile has entries with parts missing.");
        }

        // An app's optional parts, missing from a hand-written file, become
        // empty rather than reaching the matcher as nothing.
        return fixedUp with
        {
            Permissions = [.. fixedUp.Permissions.Select(r => r with
            {
                App = r.App with
                {
                    Key = r.App.Key ?? string.Empty,
                    DisplayName = r.App.DisplayName ?? string.Empty,
                    ExecutableNames = r.App.ExecutableNames ?? [],
                },
            })],
        };
    }

    private static string Clip(string? text) =>
        text is null ? string.Empty : (text.Length > MaxText ? text[..MaxText] : text).Trim();

    // Kind and format sit outside the profile so a build can read them before
    // deciding whether it understands the rest. Format 1 files have no kind.
    private sealed record Envelope(string? Kind, int Format, SettingsProfile? Profile);
}

/// <summary>Puts several plans together into one batch: one preview, one prompt, one entry in History.</summary>
public static class BatchPlans
{
    /// <summary>The plans' ops in order, their rejections, and the sum of their counts.</summary>
    public static BatchPlan Combine(IEnumerable<BatchPlan> plans)
    {
        var all = plans.Where(p => p is not null).ToList();

        if (all.Count == 0)
        {
            return BatchPlan.Empty;
        }

        var ops = all.SelectMany(p => p.Ops).ToList();

        return new BatchPlan(ops, [.. all.SelectMany(p => p.Rejections)], new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Select(o => o.AppKey).Distinct().Count(),
            NotApplicableAppCount: all.Sum(p => p.Preview.NotApplicableAppCount),
            AlreadyAtTargetCount: all.Sum(p => p.Preview.AlreadyAtTargetCount),
            UnrecognisedCount: all.Sum(p => p.Preview.UnrecognisedCount),
            SystemComponentAppCount: all.Sum(p => p.Preview.SystemComponentAppCount)))
        {
            // The parts of a profile do not depend on each other, so the
            // machine-wide part going first, and the rest waiting on it,
            // would only mean that a declined prompt stops everything.
            MachineFirst = false,
        };
    }
}
