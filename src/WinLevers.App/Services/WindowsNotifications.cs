using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using WinLevers.Presentation.Notifications;

namespace WinLevers.App.Services;

/// <summary>Windows notifications through the Windows App SDK.</summary>
/// <remarks>
/// An unpackaged app registers when it starts and unregisters when it
/// exits. Clicking a notification brings the window to the front. A failure
/// to register or to show is logged and otherwise ignored: no update or
/// change ever fails because a notification could not be shown.
/// </remarks>
internal sealed class WindowsNotifications : INotificationSink
{
    private bool _registered;

    /// <summary>Registers with Windows, once, when the app starts.</summary>
    public void Register()
    {
        try
        {
            AppNotificationManager.Default.NotificationInvoked += (_, _) =>
                App.Shell?.DispatcherQueue.TryEnqueue(() => App.Shell.Activate());

            AppNotificationManager.Default.Register();
            _registered = true;
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("Notifications", exception);
        }
    }

    /// <summary>Unregisters when the app exits.</summary>
    public void Unregister()
    {
        if (!_registered)
        {
            return;
        }

        try
        {
            AppNotificationManager.Default.Unregister();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("Notifications", exception);
        }
    }

    /// <inheritdoc/>
    public void Show(string title, string body)
    {
        if (!_registered)
        {
            return;
        }

        try
        {
            var notification = new AppNotificationBuilder()
                .AddText(title)
                .AddText(body)
                .BuildNotification();

            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log("Notifications", exception);
        }
    }
}
