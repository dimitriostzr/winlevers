using System.Text;
using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Tweaks;

/// <summary>An app Windows keeps notification settings for.</summary>
/// <param name="Id">Its app id as Windows records it: a package's "family!app", a program's path, or a name the app chose.</param>
/// <param name="Enabled">Whether its notifications are on.</param>
/// <param name="LastNotifiedUtc">When it last sent one, if Windows recorded it.</param>
public sealed record AppNotificationEntry(string Id, bool Enabled, DateTimeOffset? LastNotifiedUtc);

/// <summary>Which apps may show notifications, as Settings → Notifications → Notifications from apps and other senders keeps it.</summary>
/// <remarks>
/// One key per app under the user's notification settings. A missing
/// Enabled value means on, which is Windows' default, so turning an app
/// back on deletes the value rather than writing a 1.
/// </remarks>
public static class AppNotifications
{
    /// <summary>The key with one subkey per app.</summary>
    public const string Key = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";

    /// <summary>The lever id these writes are journaled under.</summary>
    public const string LeverId = "notifications.app";

    /// <summary>Every app Windows has notification settings for, by id.</summary>
    public static IReadOnlyList<AppNotificationEntry> Read(IRegistry registry)
    {
        var entries = new List<AppNotificationEntry>();

        foreach (var id in registry.GetSubKeyNames(RegistryHive.CurrentUser, Key))
        {
            var key = $@"{Key}\{id}";
            var enabled = registry.GetValue(RegistryHive.CurrentUser, key, "Enabled")?.AsInteger() != 0;
            DateTimeOffset? last = null;

            if (registry.GetValue(RegistryHive.CurrentUser, key, "LastNotificationAddedTime")?.AsInteger() is { } fileTime && fileTime > 0)
            {
                try
                {
                    last = DateTimeOffset.FromFileTime(fileTime).ToUniversalTime();
                }
                catch (ArgumentOutOfRangeException)
                {
                    // A value no clock could hold: left out rather than shown wrong.
                }
            }

            entries.Add(new AppNotificationEntry(id, enabled, last));
        }

        return entries;
    }

    /// <summary>Where an app's switch lives.</summary>
    public static SettingAddress AddressOf(string id) => SettingAddress.Registry(RegistryHive.CurrentUser, $@"{Key}\{id}", "Enabled");

    /// <summary>One batch that turns apps' notifications on or off, skipping those already so.</summary>
    /// <param name="changes">Each app's id, its name for the preview, and whether it is to be on.</param>
    /// <param name="store">Where the switches are read.</param>
    public static BatchPlan Plan(IEnumerable<(string Id, string Name, bool On)> changes, ISettingStore store)
    {
        var ops = new List<WriteOp>();
        var same = 0;

        foreach (var (id, name, on) in changes.DistinctBy(c => c.Id))
        {
            var address = AddressOf(id);
            var current = store.Read(address);
            var isOn = current?.AsInteger() != 0;

            if (isOn == on)
            {
                same++;
                continue;
            }

            ops.Add(new WriteOp(LeverId, new AppKey($"notify:{id}"), name, LeverScope.User, $@"HKCU\{Key}\{id}",
                address, current, on ? null : RegistryValue.DWord(0)));
        }

        return new BatchPlan(ops, [], new BatchPreview(ops.Count, ops.Count, 0, same, 0, 0));
    }

    /// <summary>A readable name for an app id, from what this PC knows about its apps and from the shape of the id.</summary>
    /// <param name="id">The app id.</param>
    /// <param name="byPackage">This PC's name for a package family, or null.</param>
    /// <param name="byExecutable">This PC's name for a program by its file name, or null.</param>
    public static string NameFor(string id, Func<string, string?> byPackage, Func<string, string?> byExecutable)
    {
        var bang = id.IndexOf('!');

        if (bang > 0)
        {
            var family = id[..bang];
            var app = id[(bang + 1)..];

            if (Known(family, app) is { } known)
            {
                return known;
            }

            return byPackage(family) ?? Words(family.Split('_')[0].Replace("Microsoft.", string.Empty, StringComparison.OrdinalIgnoreCase));
        }

        if (id.Contains(":/", StringComparison.Ordinal) || id.Contains(":\\", StringComparison.Ordinal) || id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            var file = id.Replace('/', '\\');
            file = file[(file.LastIndexOf('\\') + 1)..];
            return byExecutable(file) ?? Path.GetFileNameWithoutExtension(file);
        }

        if (id.StartsWith("Windows.SystemToast.", StringComparison.OrdinalIgnoreCase))
        {
            return $"Windows: {Sentence(Words(id["Windows.SystemToast.".Length..].Replace('.', ' ')))}";
        }

        if (id.StartsWith("Microsoft.Explorer.Notification.", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("NotifyIconGeneratedAumid_", StringComparison.OrdinalIgnoreCase))
        {
            return "An icon in the notification area";
        }

        if (id.StartsWith('{') && Guid.TryParse(id, out _))
        {
            return "An app known only by an id";
        }

        if (id.Equals("Windows.Defender.SecurityCenter", StringComparison.OrdinalIgnoreCase))
        {
            return "Windows Security";
        }

        // "Microsoft.Office.OUTLOOK.EXE.15": the program's name, in a
        // product's own capitalisation where it can be guessed.
        if (id.StartsWith("Microsoft.Office.", StringComparison.OrdinalIgnoreCase) && id.Split('.') is [_, _, { Length: > 0 } program, ..])
        {
            return byExecutable(program + ".exe") ?? char.ToUpperInvariant(program[0]) + program[1..].ToLowerInvariant();
        }

        var parts = id.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var last = parts.Length > 0 && parts[0].Equals("electron", StringComparison.OrdinalIgnoreCase) ? parts[^1]
            : string.Join(" ", parts.Where(p => !p.Equals("Microsoft", StringComparison.OrdinalIgnoreCase)));
        return Words(last.Length > 0 ? last : id);
    }

    private static string? Known(string family, string app) => family.ToLowerInvariant() switch
    {
        var f when f.StartsWith("windows.immersivecontrolpanel", StringComparison.Ordinal) => "Settings",
        var f when f.StartsWith("microsoft.windowscommunicationsapps", StringComparison.Ordinal) =>
            app.EndsWith("calendar", StringComparison.OrdinalIgnoreCase) ? "Calendar" : "Mail",
        var f when f.StartsWith("microsoft.windowsstore", StringComparison.Ordinal) => "Microsoft Store",
        _ => null,
    };

    // "SecurityAndMaintenance" to "Security And Maintenance"; "PowerToysWin32" to "Power Toys Win32".
    private static string Words(string text)
    {
        var sb = new StringBuilder(text.Length + 8);

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (i > 0 && char.IsUpper(c) && (char.IsLower(text[i - 1]) || (i + 1 < text.Length && char.IsLower(text[i + 1]) && char.IsUpper(text[i - 1]))))
            {
                sb.Append(' ');
            }

            sb.Append(c);
        }

        return sb.ToString().Trim();
    }

    // "Security And Maintenance" to "Security and maintenance".
    private static string Sentence(string words) =>
        words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..].ToLowerInvariant();
}
