namespace WinLevers.Presentation.Notifications;

/// <summary>The kinds of event WinLevers can tell the user about with a Windows notification.</summary>
public enum NotifyTopic
{
    /// <summary>One app or Windows update went in.</summary>
    UpdateEach,

    /// <summary>A run of updates finished.</summary>
    UpdateRun,

    /// <summary>An update failed.</summary>
    UpdateFailed,

    /// <summary>A batch of changes was written, from any page.</summary>
    ChangesApplied,

    /// <summary>A batch of changes had failures.</summary>
    ChangesFailed,

    /// <summary>Windows Firewall was found off for a kind of network.</summary>
    FirewallOff,

    /// <summary>A keyboard was plugged in for the first time since the last visit.</summary>
    NewKeyboard,

    /// <summary>A run of uninstalls finished.</summary>
    UninstallRun,
}

/// <summary>Which events show a notification. Saved with the other settings.</summary>
/// <remarks>
/// WinLevers runs nothing in the background, so these fire only while it is
/// open: a long update run while the user works in another window is the
/// case they are for, which is why "only when WinLevers is not in front" is
/// on by default.
/// </remarks>
public sealed class NotificationSettings
{
    /// <summary>Each update that goes in.</summary>
    public bool UpdateEach { get; set; }

    /// <summary>When a run of updates finishes.</summary>
    public bool UpdateRun { get; set; } = true;

    /// <summary>Each update that fails.</summary>
    public bool UpdateFailed { get; set; } = true;

    /// <summary>Every batch of changes written.</summary>
    public bool ChangesApplied { get; set; }

    /// <summary>A batch of changes with failures.</summary>
    public bool ChangesFailed { get; set; } = true;

    /// <summary>Windows Firewall found off.</summary>
    public bool FirewallOff { get; set; } = true;

    /// <summary>A new keyboard since the last visit.</summary>
    public bool NewKeyboard { get; set; } = true;

    /// <summary>When a run of uninstalls finishes.</summary>
    public bool UninstallRun { get; set; } = true;

    /// <summary>Whether to stay quiet while WinLevers is the window in front, where the page already shows it.</summary>
    public bool OnlyInBackground { get; set; } = true;

    /// <summary>Whether a topic is switched on.</summary>
    public bool IsOn(NotifyTopic topic) => topic switch
    {
        NotifyTopic.UpdateEach => UpdateEach,
        NotifyTopic.UpdateRun => UpdateRun,
        NotifyTopic.UpdateFailed => UpdateFailed,
        NotifyTopic.ChangesApplied => ChangesApplied,
        NotifyTopic.ChangesFailed => ChangesFailed,
        NotifyTopic.FirewallOff => FirewallOff,
        NotifyTopic.NewKeyboard => NewKeyboard,
        NotifyTopic.UninstallRun => UninstallRun,
        _ => false,
    };
}

/// <summary>Shows a notification on the desktop.</summary>
public interface INotificationSink
{
    /// <summary>Shows one. Never throws: a notification that cannot be shown is not worth failing an update over.</summary>
    void Show(string title, string body);
}

/// <summary>Decides whether an event is worth a notification, by the user's settings, and sends it.</summary>
/// <param name="sink">Where notifications go.</param>
/// <param name="settings">The current settings, read at each event so a change applies at once.</param>
/// <param name="isInFront">Whether WinLevers is the window in front.</param>
public sealed class AppNotifier(INotificationSink sink, Func<NotificationSettings> settings, Func<bool> isInFront)
{
    /// <summary>A notifier that never shows anything, for pages built without one.</summary>
    public static AppNotifier None { get; } = new(new NoSink(), () => new NotificationSettings(), () => true);

    /// <summary>Shows a notification if its topic is on; returns whether it did.</summary>
    public bool Notify(NotifyTopic topic, string title, string body)
    {
        var current = settings();

        if (!current.IsOn(topic) || (current.OnlyInBackground && isInFront()))
        {
            return false;
        }

        sink.Show(title, body);
        return true;
    }

    private sealed class NoSink : INotificationSink
    {
        public void Show(string title, string body)
        {
        }
    }
}
