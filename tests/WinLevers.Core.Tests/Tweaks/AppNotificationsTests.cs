using WinLevers.Core.Registry;
using WinLevers.Core.Settings;
using WinLevers.Core.Tweaks;
using Xunit;

namespace WinLevers.Core.Tests.Tweaks;

/// <summary>Per-app notification switches and the names shown for app ids.</summary>
public class AppNotificationsTests
{
    private readonly InMemoryRegistry _registry = new();

    [Fact]
    public void AppsAreReadWithTheirSwitchesAndAMissingValueIsOn()
    {
        _registry.SetValue(RegistryHive.CurrentUser, $@"{AppNotifications.Key}\Microsoft.WindowsStore_8wekyb3d8bbwe!App", "LastNotificationAddedTime", RegistryValue.QWord(new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc()));
        _registry.SetValue(RegistryHive.CurrentUser, $@"{AppNotifications.Key}\Windows.SystemToast.StartupApp", "Enabled", RegistryValue.DWord(0));

        var entries = AppNotifications.Read(_registry).ToDictionary(e => e.Id);

        Assert.True(entries["Microsoft.WindowsStore_8wekyb3d8bbwe!App"].Enabled);
        Assert.Equal(new DateTimeOffset(2026, 11, 3, 0, 0, 0, TimeSpan.Zero), entries["Microsoft.WindowsStore_8wekyb3d8bbwe!App"].LastNotifiedUtc);
        Assert.False(entries["Windows.SystemToast.StartupApp"].Enabled);
    }

    [Fact]
    public void OffWritesAZeroAndOnDeletesItWhichIsWindowsDefault()
    {
        _registry.SetValue(RegistryHive.CurrentUser, $@"{AppNotifications.Key}\Windows.SystemToast.StartupApp", "Enabled", RegistryValue.DWord(0));
        _registry.SetValue(RegistryHive.CurrentUser, $@"{AppNotifications.Key}\Outlook", "LastNotificationAddedTime", RegistryValue.QWord(1));
        var store = new MachineSettings(_registry);

        var plan = AppNotifications.Plan([("Windows.SystemToast.StartupApp", "Startup app", true), ("Outlook", "Outlook", false), ("Already", "Already", true)], store);

        Assert.Equal(2, plan.Ops.Count);
        Assert.Null(plan.Ops[0].NewValue);
        Assert.Equal(RegistryValue.DWord(0), plan.Ops[1].NewValue);
        Assert.Equal(AppNotifications.AddressOf("Outlook"), plan.Ops[1].Address);
        Assert.Equal(1, plan.Preview.AlreadyAtTargetCount);
    }

    [Theory]
    [InlineData("Microsoft.WindowsStore_8wekyb3d8bbwe!App", "Microsoft Store")]
    [InlineData("windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", "Settings")]
    [InlineData("Windows.SystemToast.SecurityAndMaintenance", "Windows: Security and maintenance")]
    [InlineData("Microsoft.Office.OUTLOOK.EXE.15", "Outlook")]
    [InlineData("C:/Users/x/AppData/Local/Programs/AutoDarkMode/AutoDarkModeSvc.exe", "AutoDarkModeSvc")]
    [InlineData("Microsoft.Explorer.Notification.{46E2BD5E-4FB7-45AC-934E-C6C8B024BF7A}", "An icon in the notification area")]
    [InlineData("{68140A02-14AA-485E-A4EF-BAA0F6DA04E3}", "An app known only by an id")]
    [InlineData("electron.app.balenaEtcher", "balena Etcher")]
    public void AnIdGetsAReadableName(string id, string name) =>
        Assert.Equal(name, AppNotifications.NameFor(id, _ => null, _ => null));

    [Fact]
    public void ThisPcsOwnNamesWinOverGuesses()
    {
        Assert.Equal("Spotify", AppNotifications.NameFor("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", f => f == "SpotifyAB.SpotifyMusic_zpdnekdrzrea0" ? "Spotify" : null, _ => null));
        Assert.Equal("Firefox", AppNotifications.NameFor(@"C:\Program Files\Mozilla Firefox\firefox.exe", _ => null, x => x == "firefox.exe" ? "Firefox" : null));
    }
}
