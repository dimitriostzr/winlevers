using System.Globalization;
using WinLevers.Core.Apply;
using WinLevers.Core.Apps;
using WinLevers.Core.Levers;
using WinLevers.Core.Registry;
using WinLevers.Core.Settings;

namespace WinLevers.Core.Power;

/// <summary>One value a power setting can take, and its name.</summary>
/// <param name="Value">What the plan holds: seconds for a time, an index for a choice.</param>
/// <param name="Label">"15 minutes", "Sleep".</param>
public sealed record PowerOption(uint Value, string Label);

/// <summary>A power plan setting WinLevers shows and changes, with a value plugged in and one on battery.</summary>
/// <param name="Id">Its stable id, as profiles name it.</param>
/// <param name="Name">"Turn off the screen after".</param>
/// <param name="Description">What it does.</param>
/// <param name="Group">"Screen and sleep", "Buttons and lid", "Battery", "Other".</param>
/// <param name="Subgroup">Windows' GUID for its group.</param>
/// <param name="Setting">Windows' GUID for it.</param>
/// <param name="Options">The values offered, in order.</param>
public sealed record PowerSetting(string Id, string Name, string Description, string Group, Guid Subgroup, Guid Setting, IReadOnlyList<PowerOption> Options)
{
    /// <summary>Whether the value is a time in seconds, where any time up to a day is allowed, not only the ones offered.</summary>
    public bool IsDuration { get; init; }

    /// <summary>The longest time WinLevers sets: a day.</summary>
    public const uint MaxSeconds = 86_400;

    /// <summary>A value's name, or a time in words when it is not one of the options.</summary>
    /// <remarks>Windows stores some "never" times as the largest number it can hold, so any time past a day reads as never.</remarks>
    public string LabelFor(uint? value) => value is not { } v ? "Not on this PC"
        : Options.FirstOrDefault(o => o.Value == v)?.Label
        ?? (IsDuration ? v > MaxSeconds ? "Never" : PowerCatalog.Duration(v) : $"Other ({v.ToString(CultureInfo.InvariantCulture)})");

    /// <summary>Whether a value is one this setting can be given: an offered choice, or any time up to a day.</summary>
    public bool Accepts(uint value) => IsDuration ? value <= MaxSeconds : Options.Any(o => o.Value == value);
}

/// <summary>The power settings WinLevers knows.</summary>
/// <remarks>
/// The ones Settings → Power shows, and a few it hides in Control Panel's
/// advanced options, each by the GUID Windows gives it, the same on every PC.
/// </remarks>
public static class PowerCatalog
{
    private static readonly Guid Video = new("7516b95f-f776-4464-8c53-06167f40cc99");
    private static readonly Guid Sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid Buttons = new("4f971e89-eebd-4455-a8de-9e59040e7347");
    private static readonly Guid Disk = new("0012ee47-9041-4b5d-9b77-535fba8b1442");
    private static readonly Guid Usb = new("2a737441-1930-4402-8d77-b2bebba308a3");
    private static readonly Guid Battery = new("e73a048d-bf27-4f12-9731-8b2076e8891f");

    private static readonly IReadOnlyList<PowerOption> Times =
    [
        new(0, "Never"),
        new(60, "1 minute"),
        new(120, "2 minutes"),
        new(180, "3 minutes"),
        new(300, "5 minutes"),
        new(600, "10 minutes"),
        new(900, "15 minutes"),
        new(1200, "20 minutes"),
        new(1500, "25 minutes"),
        new(1800, "30 minutes"),
        new(2700, "45 minutes"),
        new(3600, "1 hour"),
        new(7200, "2 hours"),
        new(10800, "3 hours"),
        new(14400, "4 hours"),
        new(18000, "5 hours"),
    ];

    private static readonly IReadOnlyList<PowerOption> Actions =
        [new(0, "Do nothing"), new(1, "Sleep"), new(2, "Hibernate"), new(3, "Shut down")];

    /// <summary>Every power setting, by group.</summary>
    public static IReadOnlyList<PowerSetting> All { get; } =
    [
        new("screen.off", "Turn off the screen after", "How long the PC waits, with nothing happening, before the screen goes dark.", "Screen and sleep",
            Video, new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"), Times) { IsDuration = true },
        new("sleep.after", "Sleep after", "How long the PC waits, with nothing happening, before it goes to sleep.", "Screen and sleep",
            Sleep, new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"), Times) { IsDuration = true },
        new("hibernate.after", "Hibernate after", "How long a PC that is asleep waits before it hibernates, saving everything to disk and using no power.", "Screen and sleep",
            Sleep, new("9d7815a6-7ee4-497e-8888-515a05f02364"), Times) { IsDuration = true },
        new("disk.off", "Turn off hard disks after", "How long an idle hard disk keeps spinning. Has no effect on SSDs.", "Screen and sleep",
            Disk, new("6738e2c4-e8a5-4a42-b16a-e040e769756e"), Times) { IsDuration = true },
        new("lid.action", "Closing the lid", "What happens when a laptop's lid is closed.", "Buttons and lid",
            Buttons, new("5ca83367-6e45-459f-a27b-476b1d01c936"), Actions),
        new("power.button", "Pressing the power button", "What the power button does.", "Buttons and lid",
            Buttons, new("7648efa3-dd9c-4e3e-b566-50f929386280"), [.. Actions, new(4, "Turn off the screen")]),
        new("sleep.button", "Pressing the sleep button", "What a keyboard's or PC's sleep button does.", "Buttons and lid",
            Buttons, new("96996bc0-ad50-47ec-923b-6f41874dd9eb"), Actions),
        new("battery.critical", "When the battery is nearly empty", "What the PC does when the battery reaches its critical level.", "Battery",
            Battery, new("637ea02f-bbcb-4015-8e2c-a1c7b9c0b546"), Actions),
        new("usb.suspend", "Let USB devices save power", "Windows may switch off idle USB devices. Turn it off if a USB device drops out or wakes slowly.", "Other",
            Usb, new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226"), [new(0, "Off"), new(1, "On")]),
        new("wake.timers", "Wake timers", "Whether scheduled tasks, such as updates, may wake the PC from sleep.", "Other",
            Sleep, new("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d"), [new(0, "Off"), new(1, "On"), new(2, "Important ones only")]),
    ];

    /// <summary>A setting by id, or null.</summary>
    public static PowerSetting? Find(string id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>A time in words: "Never", "7 minutes", "1 hour 30 minutes".</summary>
    public static string Duration(uint seconds)
    {
        if (seconds == 0)
        {
            return "Never";
        }

        var span = TimeSpan.FromSeconds(seconds);
        var parts = new List<string>();

        if ((int)span.TotalHours > 0)
        {
            parts.Add((int)span.TotalHours == 1 ? "1 hour" : $"{(int)span.TotalHours} hours");
        }

        if (span.Minutes > 0)
        {
            parts.Add(span.Minutes == 1 ? "1 minute" : $"{span.Minutes} minutes");
        }

        if (parts.Count == 0 || span.Seconds > 0 && span.TotalMinutes < 1)
        {
            parts.Add(span.Seconds == 1 ? "1 second" : $"{span.Seconds} seconds");
        }

        return string.Join(" ", parts);
    }
}

/// <summary>One power setting to give one value, plugged in or on battery.</summary>
public sealed record PowerChange(PowerSetting Setting, bool PluggedIn, uint Value);

/// <summary>Reads power settings and plans changing them as one batch.</summary>
public static class PowerPlanner
{
    /// <summary>The lever id a power setting's writes are journaled under.</summary>
    public static string LeverIdFor(PowerSetting setting) => $"power.{setting.Id}";

    /// <summary>Where a setting lives.</summary>
    public static SettingAddress AddressOf(PowerSetting setting, bool pluggedIn) => SettingAddress.Power(setting.Subgroup, setting.Setting, pluggedIn);

    /// <summary>A setting's value now, or null when this PC does not have it.</summary>
    public static uint? Read(ISettingStore store, PowerSetting setting, bool pluggedIn)
    {
        try
        {
            return store.Read(AddressOf(setting, pluggedIn))?.AsInteger() is { } value ? unchecked((uint)value) : null;
        }
        catch (SettingAccessException)
        {
            return null;
        }
    }

    /// <summary>One batch that gives the settings their values, skipping those already there and refusing values a setting does not take.</summary>
    public static BatchPlan Plan(IEnumerable<PowerChange> changes, ISettingStore store)
    {
        var ops = new List<WriteOp>();
        var rejections = new List<PlanRejection>();

        foreach (var change in changes.DistinctBy(c => (c.Setting.Id, c.PluggedIn)))
        {
            var key = new AppKey($"power:{change.Setting.Id}");
            var name = $"{change.Setting.Name} ({(change.PluggedIn ? "plugged in" : "on battery")})";

            if (!change.Setting.Accepts(change.Value))
            {
                rejections.Add(new PlanRejection(LeverIdFor(change.Setting), key, name, RejectionReason.NotApplicable, $"{change.Value} is not a value it takes."));
                continue;
            }

            var current = Read(store, change.Setting, change.PluggedIn);

            if (current is null)
            {
                rejections.Add(new PlanRejection(LeverIdFor(change.Setting), key, name, RejectionReason.NotApplicable, "This PC's power plan does not have it."));
                continue;
            }

            if (current == change.Value)
            {
                rejections.Add(new PlanRejection(LeverIdFor(change.Setting), key, name, RejectionReason.AlreadyAtTarget, "Already set."));
                continue;
            }

            ops.Add(new WriteOp(LeverIdFor(change.Setting), key, name, LeverScope.User, "Power plan in use",
                AddressOf(change.Setting, change.PluggedIn), RegistryValue.DWord(unchecked((int)current.Value)), RegistryValue.DWord(unchecked((int)change.Value))));
        }

        return new BatchPlan(ops, rejections, new BatchPreview(
            ChangeCount: ops.Count,
            AppCount: ops.Select(o => o.AppKey).Distinct().Count(),
            NotApplicableAppCount: rejections.Count(r => r.Reason == RejectionReason.NotApplicable),
            AlreadyAtTargetCount: rejections.Count(r => r.Reason == RejectionReason.AlreadyAtTarget),
            UnrecognisedCount: 0,
            SystemComponentAppCount: 0));
    }
}
