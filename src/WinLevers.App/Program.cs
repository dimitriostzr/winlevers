using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using WinLevers.Data.Elevation;
using WinLevers.Windows.Updates;

namespace WinLevers.App;

/// <summary>The entry point, in place of the one XAML generates.</summary>
/// <remarks>
/// The same exe is the administrator helper. Started with
/// <see cref="ElevatedPlanFile.Flag"/>, it makes the approved machine-wide
/// changes, or with <see cref="ElevatedUpdateFile.Flag"/> installs the
/// approved updates, and exits before any window, theme or journal exists; otherwise it
/// starts the app exactly as the generated entry point would.
/// </remarks>
public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Programs this process starts by name must come from Windows, never
        // from whatever folder it was started in: a profile opened from a
        // download folder must not bring its own winget.exe or msiexec.exe.
        Environment.CurrentDirectory = Environment.SystemDirectory;
        Environment.SetEnvironmentVariable("NoDefaultCurrentDirectoryInExePath", "1");

        if (ElevatedHelper.IsRequested(args))
        {
            return ElevatedHelper.Run(args, AppHost.MachineStore(), AppHost.IsElevated(), Services.HelperSecurity.Checks);
        }

        if (ElevatedUpdateHelper.IsRequested(args))
        {
            return ElevatedUpdateHelper.Run(args, new WindowsUpdateExecutor(), AppHost.IsElevated(), Services.HelperSecurity.Checks);
        }

        // --demo runs on made-up data and writes nothing to this PC;
        // --screenshots <folder> then takes the README's pictures and exits.
        Demo.DemoMode.IsOn = args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
        var shots = Array.FindIndex(args, a => a.Equals("--screenshots", StringComparison.OrdinalIgnoreCase));

        if (Demo.DemoMode.IsOn && shots >= 0 && shots + 1 < args.Length)
        {
            Demo.DemoMode.ScreenshotFolder = Path.GetFullPath(args[shots + 1]);
        }

        // Explorer starts WinLevers with the file's path when a .winlevers
        // file is opened. Only a file that exists and has that extension is
        // taken; it is read and shown, never applied, until the user says so.
        App.ProfileToOpen = args.FirstOrDefault(a =>
            a.EndsWith(WinLevers.Presentation.Profiles.SettingsProfile.Extension, StringComparison.OrdinalIgnoreCase) && File.Exists(a));

        // Already open: the window there shows the profile, and this copy
        // does not start a second window with a second risk notice.
        if (App.ProfileToOpen is { } profile && Services.SingleInstance.TrySend(Path.GetFullPath(profile)))
        {
            return 0;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();

        Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));

            new App();
        });

        return 0;
    }
}
