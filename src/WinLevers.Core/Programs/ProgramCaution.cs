namespace WinLevers.Core.Programs;

/// <summary>How careful to be before removing an app.</summary>
public enum CautionLevel
{
    /// <summary>An ordinary app.</summary>
    None,

    /// <summary>Removable, but other things may rely on it: say why before it goes.</summary>
    Caution,

    /// <summary>Other apps, the hardware or Windows' own tools need it: not tickable unless the user unlocks essentials.</summary>
    Essential,
}

/// <summary>Which apps should not be removed lightly, and why.</summary>
/// <remarks>
/// Judged by name and package name, not by publisher alone: Microsoft
/// publishes both Paint and the runtime half the PC's apps start with. The
/// lists are deliberately short and well known; anything not on them is an
/// ordinary app.
/// </remarks>
public static class ProgramCaution
{
    private static readonly (string Match, string Reason)[] EssentialNames =
    [
        ("WebView2 Runtime", "Many apps draw their windows with it, including Office, Teams and widgets; they stop working without it."),
        ("Parallels Tools", "This virtual machine's drivers: without them the display, mouse, shared folders and clipboard stop working properly."),
        ("VMware Tools", "This virtual machine's drivers: without them the display, mouse and shared folders stop working properly."),
        ("Guest Additions", "This virtual machine's drivers: without them the display, mouse and shared folders stop working properly."),
        ("Windows App Runtime", "Apps built on the Windows App SDK need it to start."),
        ("WindowsAppRuntime", "Apps built on the Windows App SDK need it to start."),
        ("Chipset", "Hardware support for this PC's motherboard."),
        ("Graphics Driver", "The display driver: without it the screen falls back to a basic, slow driver."),
        ("Display Driver", "The display driver: without it the screen falls back to a basic, slow driver."),
        ("Audio Driver", "The sound driver: without it there may be no sound."),
        ("Realtek High Definition Audio", "The sound driver: without it there may be no sound."),
        ("Touchpad", "The touchpad driver: gestures and settings stop working."),
        ("Precision Touchpad", "The touchpad driver: gestures and settings stop working."),
        ("Bluetooth Driver", "The Bluetooth driver: paired devices stop connecting."),
        ("Wireless LAN", "The Wi-Fi driver: the PC may lose its connection."),
        ("Wi-Fi Driver", "The Wi-Fi driver: the PC may lose its connection."),
        ("Management Engine", "Intel firmware support the PC's power and security features use."),
        ("Rapid Storage", "The storage driver the disks may run through."),
        ("WinLevers", "This app. Uninstall it from Settings when you are done with it."),
    ];

    private static readonly (string Match, string Reason)[] EssentialPackages =
    [
        ("Microsoft.WindowsStore", "The Microsoft Store: Store apps update through it."),
        ("Microsoft.DesktopAppInstaller", "App Installer provides winget, which the Updates page and many installers use."),
        ("Microsoft.SecHealthUI", "Windows Security, where Defender and the firewall are managed."),
        ("Microsoft.StorePurchaseApp", "Store purchases go through it."),
        ("Microsoft.WindowsAppRuntime", "Apps built on the Windows App SDK need it to start."),
        ("Microsoft.Winget.Source", "winget's own package catalogue."),
    ];

    private static readonly (string Match, string Reason)[] CautionNames =
    [
        ("Visual C++", "A runtime other programs are built against; some may stop starting without it."),
        (".NET Runtime", "A runtime other programs are built against; some may stop starting without it."),
        ("Desktop Runtime", "A runtime other programs are built against; some may stop starting without it."),
        ("ASP.NET Core", "A runtime web apps and tools on this PC may use."),
        (".NET SDK", "Development tools on this PC may need this exact version."),
        ("Windows Software Development Kit", "Development tools on this PC may need it."),
        ("DirectX", "Older games may need it."),
        ("Java", "Programs written in Java need a Java runtime to start."),
        ("Driver", "A driver: hardware may stop working without it."),
        ("Antivirus", "Security software: make sure something still protects the PC."),
        ("Security", "Security software: make sure something still protects the PC."),
        ("VPN", "A VPN client: connections that rely on it stop working."),
        ("Update Health Tools", "Windows uses it to keep updates working."),
        ("Microsoft Edge", "Windows and some apps open links and help pages in Edge."),
        ("Microsoft Update", "Part of how Windows keeps itself updated."),
    ];

    /// <summary>How careful to be with an app, and why.</summary>
    public static (CautionLevel Level, string Reason) Assess(InstalledProgram program)
    {
        if (program.PackageFullName is { } package
            && EssentialPackages.FirstOrDefault(p => package.StartsWith(p.Match, StringComparison.OrdinalIgnoreCase)) is { Match: not null } essentialPackage)
        {
            return (CautionLevel.Essential, essentialPackage.Reason);
        }

        if (EssentialNames.FirstOrDefault(n => program.Name.Contains(n.Match, StringComparison.OrdinalIgnoreCase)) is { Match: not null } essential)
        {
            return (CautionLevel.Essential, essential.Reason);
        }

        if (CautionNames.FirstOrDefault(n => program.Name.Contains(n.Match, StringComparison.OrdinalIgnoreCase)) is { Match: not null } caution)
        {
            return (CautionLevel.Caution, caution.Reason);
        }

        return (CautionLevel.None, string.Empty);
    }
}
