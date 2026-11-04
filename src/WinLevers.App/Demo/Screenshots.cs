using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using WinLevers.App.Views;
using WinLevers.Core.Levers;
using WinLevers.Presentation;
using WinLevers.Presentation.Privacy;
using WinLevers.Presentation.Profiles;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.App.Demo;

/// <summary>Takes the README's screenshots from the demo: <c>WinLevers.App.exe --demo --screenshots &lt;folder&gt;</c>.</summary>
/// <remarks>
/// Opens each page in turn, waits for it to settle, and saves what the window
/// shows as a PNG, once in the light theme and once in the dark, named
/// "&lt;page&gt;-light.png" and "&lt;page&gt;-dark.png"; then closes the app.
/// Drawn by WinUI itself, so it needs no screen capture and nothing on top
/// of the window can get into the picture.
/// </remarks>
internal static class Screenshots
{
    // Logical size of the window for every picture.
    private const int Width = 1600;
    private const int Height = 980;

    // Logical size of the window for the short-screen pictures.
    private const int SmallWidth = 1280;
    private const int SmallHeight = 760;

    /// <summary>Takes every picture and closes the window.</summary>
    public static async Task TakeAsync(MainWindow window, FrameworkElement root, string folder)
    {
        Directory.CreateDirectory(folder);
        var shell = App.GetService<ShellViewModel>();
        var scale = root.XamlRoot?.RasterizationScale ?? 1.0;
        window.AppWindow.Resize(new global::Windows.Graphics.SizeInt32((int)(Width * scale), (int)(Height * scale)));
        await Task.Delay(800);

        // A profile from a colleague, open on the review page.
        await App.GetService<ProfilesViewModel>().OpenAsync(DemoMode.ColleagueProfile, "Support laptops.winlevers");

        var pages = new (string Name, Action Open)[]
        {
            ("home", () => shell.Show(LensKind.Home)),
            ("apps-grid", () => OpenLever(shell, "permission.microphone")),
            ("privacy-advisor", () => shell.Show(LensKind.Privacy)),
            ("tweaks", () => shell.Show(LensKind.Tweaks)),
            ("power", () => shell.Show(LensKind.Power)),
            ("notifications", () => shell.Show(LensKind.AppNotifications)),
            ("profiles", () => shell.Show(LensKind.ProfileApply)),
            ("profile-editor", () => shell.Show(LensKind.ProfileEditor)),
            ("updates", () => shell.Show(LensKind.Updates)),
            ("startup", () => shell.Show(LensKind.StartupSignIn)),
            ("firewall-rules", () => shell.Show(LensKind.FirewallRules)),
            ("devices", () => shell.Show(LensKind.AllDevices)),
            ("bluetooth", () => shell.Show(LensKind.Bluetooth)),
            ("networks", () => shell.Show(LensKind.KnownNetworks)),
            ("history", () => shell.Show(LensKind.History)),
            ("settings-features", () =>
            {
                shell.Show(LensKind.Settings);
                window.SettingsPage.ShowTab("FeaturesTab");
            }),
        };

        var settings = App.GetService<UiSettingsStore>().Current;

        foreach (var theme in new[] { ElementTheme.Light, ElementTheme.Dark })
        {
            var suffix = theme == ElementTheme.Light ? "light" : "dark";
            SetTheme(root, theme);
            await Task.Delay(600);

            foreach (var (name, open) in pages)
            {
                open();
                await Task.Delay(1800);
                await SaveAsync(root, Path.Combine(folder, $"{name}-{suffix}.png"));
            }

            // A short window, with the left column drawn compact and then
            // as icons alone.
            window.AppWindow.Resize(new global::Windows.Graphics.SizeInt32((int)(SmallWidth * scale), (int)(SmallHeight * scale)));
            shell.Show(LensKind.Home);
            settings.Sidebar = SidebarStyle.Compact;
            window.ApplySidebarStyle();
            await Task.Delay(1800);
            await SaveAsync(root, Path.Combine(folder, $"sidebar-compact-{suffix}.png"));

            settings.Sidebar = SidebarStyle.IconsOnly;
            window.ApplySidebarStyle();
            await Task.Delay(1200);
            await SaveAsync(root, Path.Combine(folder, $"sidebar-icons-{suffix}.png"));

            settings.Sidebar = SidebarStyle.IconsAndLabels;
            window.ApplySidebarStyle();
            window.AppWindow.Resize(new global::Windows.Graphics.SizeInt32((int)(Width * scale), (int)(Height * scale)));
            await Task.Delay(800);
        }

        window.Close();
    }

    private static void OpenLever(ShellViewModel shell, string id)
    {
        if (shell.Scan.Levers.FirstOrDefault(l => l.Id == id) is ILever lever)
        {
            shell.ShowLens(lever);
        }
    }

    // As Settings does when the theme changes: the root, then the brushes
    // converters supplied, which do not follow the root on their own.
    private static void SetTheme(FrameworkElement root, ElementTheme theme)
    {
        root.RequestedTheme = theme;
        App.GetService<ShellViewModel>().NotifyThemeChanged();
        App.GetService<HistoryViewModel>().Refresh();
        App.GetService<DashboardViewModel>().Refresh();
        App.GetService<PrivacyAdvisorViewModel>().Refresh();
    }

    private static async Task SaveAsync(FrameworkElement root, string path)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(root);
        var pixels = await bitmap.GetPixelsAsync();
        var bytes = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels);
        var dpi = 96.0 * (root.XamlRoot?.RasterizationScale ?? 1.0);

        using var stream = new global::Windows.Storage.Streams.InMemoryRandomAccessStream();
        var encoder = await global::Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(global::Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(global::Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, global::Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
            (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, dpi, dpi, bytes);
        await encoder.FlushAsync();

        stream.Seek(0);
        using var file = File.Create(path);
        await System.IO.WindowsRuntimeStreamExtensions.AsStreamForRead(stream).CopyToAsync(file);
    }
}
