using System.Text;
using WinLevers.Presentation.Devices;
using WinLevers.Presentation.EnvVars;
using WinLevers.Presentation.Firewall;
using WinLevers.Presentation.Power;
using WinLevers.Presentation.Privacy;
using WinLevers.Presentation.Programs;
using WinLevers.Presentation.Settings;
using WinLevers.Presentation.Startup;
using WinLevers.Presentation.SystemInfo;
using WinLevers.Presentation.Tweaks;
using WinLevers.Presentation.Updates;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Reporting;

/// <summary>Every area of the app in one Markdown document: a snapshot of the whole machine.</summary>
/// <remarks>
/// Built from the same view models the pages show, so the report and the
/// pages cannot disagree. Areas that have not been opened yet are read first,
/// which can take a few seconds: Startup checks every file's signature and
/// Updates asks winget and Windows Update.
/// Startup leaves out what a verified Microsoft signature covers, as its
/// pages do by default, and says how many that was. An area or page the user
/// turned off in Settings is neither read nor reported; History always is.
/// </remarks>
public sealed class FullReport
{
    private readonly SystemInfoViewModel _system;
    private readonly DashboardViewModel _dashboard;
    private readonly PrivacyAdvisorViewModel _privacy;
    private readonly EnvironmentViewModel _environment;
    private readonly StartupViewModel _startup;
    private readonly FirewallViewModel _firewall;
    private readonly UsbHistoryViewModel _usb;
    private readonly BluetoothViewModel _bluetooth;
    private readonly ProgramsViewModel _programs;
    private readonly UpdatesViewModel _updates;
    private readonly HistoryViewModel _history;
    private readonly TweaksViewModel? _tweaks;
    private readonly UpdateDecoderViewModel? _updateChanges;
    private readonly Features _features;
    private readonly PowerViewModel? _power;
    private readonly AppNotificationsViewModel? _notifications;
    private readonly Network.KnownNetworksViewModel? _networks;

    /// <summary>Creates the report over the app's areas.</summary>
    public FullReport(
        SystemInfoViewModel system,
        DashboardViewModel dashboard,
        PrivacyAdvisorViewModel privacy,
        EnvironmentViewModel environment,
        StartupViewModel startup,
        FirewallViewModel firewall,
        UsbHistoryViewModel usb,
        BluetoothViewModel bluetooth,
        ProgramsViewModel programs,
        UpdatesViewModel updates,
        HistoryViewModel history,
        TweaksViewModel? tweaks = null,
        UpdateDecoderViewModel? updateChanges = null,
        Features? features = null,
        PowerViewModel? power = null,
        AppNotificationsViewModel? notifications = null,
        Network.KnownNetworksViewModel? networks = null)
    {
        _system = system;
        _dashboard = dashboard;
        _privacy = privacy;
        _environment = environment;
        _startup = startup;
        _firewall = firewall;
        _usb = usb;
        _bluetooth = bluetooth;
        _programs = programs;
        _updates = updates;
        _history = history;
        _tweaks = tweaks;
        _updateChanges = updateChanges;
        _features = features ?? new Features();
        _power = power;
        _notifications = notifications;
        _networks = networks;
    }

    /// <summary>The file name offered.</summary>
    public static string SlugName => "full-report";

    /// <summary>Reads whatever has not been read yet, then writes the report.</summary>
    public async Task<string> BuildAsync(DateTimeOffset when, string machineName)
    {
        bool On(LensKind page) => _features.IsOn(page);

        var system = On(LensKind.SystemInfo);
        var dashboard = On(LensKind.Dashboard);
        var privacy = On(LensKind.Privacy);
        var variables = On(LensKind.Variables);
        var path = On(LensKind.Path);
        var startup = _features.IsOn(AppSection.Startup) || On(LensKind.StartupTasks);
        var firewall = _features.IsOn(AppSection.Firewall);
        var usb = On(LensKind.UsbHistory);
        var bluetooth = On(LensKind.Bluetooth);
        var programs = On(LensKind.Programs);
        var updates = On(LensKind.Updates);
        var updateChanges = _updateChanges is not null && On(LensKind.UpdateChanges);
        var tweaks = _tweaks is not null && On(LensKind.Tweaks);
        var power = _power is not null && On(LensKind.Power);
        var notifications = _notifications is not null && On(LensKind.AppNotifications);
        var networks = _networks is not null && On(LensKind.KnownNetworks);

        if (system)
        {
            await _system.ShowAsync();
        }

        if (variables || path)
        {
            await _environment.RefreshAsync();
        }

        if (startup)
        {
            await _startup.EnsureLoadedAsync();
        }

        if (firewall)
        {
            await _firewall.ShowAsync();
        }

        if (usb)
        {
            await _usb.ShowAsync();
        }

        if (bluetooth)
        {
            await _bluetooth.ShowAsync();
        }

        if (programs)
        {
            await _programs.ShowAsync();
        }

        if (updates)
        {
            await _updates.ShowAsync();
        }

        if (updateChanges)
        {
            await _updateChanges!.RefreshAsync();
        }

        if (tweaks)
        {
            _tweaks!.Refresh();
        }

        if (power)
        {
            _power!.Refresh();
        }

        if (notifications)
        {
            _notifications!.Refresh();
        }

        if (networks)
        {
            await _networks!.RefreshAsync();
        }

        if (dashboard)
        {
            _dashboard.Refresh();
        }

        if (privacy)
        {
            _privacy.Refresh();
        }

        _history.Refresh();

        var sections = new List<string>();
        var sb = new StringBuilder();

        // Each part is written into its own buffer first, so the list of
        // sections at the top names only the ones that are in the report.
        var body = new StringBuilder();

        void Section(string title, Action<StringBuilder> write)
        {
            sections.Add(title);
            body.AppendLine();
            body.AppendLine($"## {title}");
            write(body);
        }

        void Tables(StringBuilder to, IEnumerable<ReportTable> tables)
        {
            foreach (var table in tables)
            {
                Report.Append(to, table, 3);
            }
        }

        if (system)
        {
            Section("This PC", to => Tables(to, _system.ReportTables()));
        }

        if (dashboard || privacy)
        {
            Section("Privacy and permissions", to =>
            {
                if (dashboard)
                {
                    AppendDemoted(to, _dashboard.Markdown());
                }

                if (privacy)
                {
                    Tables(to, _privacy.ReportTables());
                }
            });
        }

        if (variables || path)
        {
            Section("Environment", to => Tables(to,
                (variables ? _environment.Variables.FullReportTables() : []).Concat(path ? _environment.Path.ReportTables() : [])));
        }

        if (startup)
        {
            Section("Startup", to => Tables(to, _startup.FullReportTables()));
        }

        if (firewall)
        {
            Section("Firewall", to => Tables(to, _firewall.ReportTables()));
        }

        if (usb)
        {
            Section("USB devices", to => Tables(to, _usb.ReportTables()));
        }

        if (bluetooth)
        {
            Section("Bluetooth", to => Tables(to, _bluetooth.ReportTables()));
        }

        if (programs)
        {
            Section("Installed apps", to => Tables(to, _programs.ReportTables()));
        }

        if (updates || updateChanges)
        {
            Section("Updates", to => Tables(to,
                (updates ? _updates.ReportTables() : []).Concat(updateChanges ? _updateChanges!.ReportTables() : [])));
        }

        if (tweaks)
        {
            Section("Tweaks", to => Tables(to, _tweaks!.ReportTables()));
        }

        if (power)
        {
            Section("Power", to => Tables(to, _power!.ReportTables()));
        }

        if (notifications)
        {
            Section("Notifications", to => Tables(to, _notifications!.ReportTables()));
        }

        if (networks)
        {
            Section("Known networks", to => Tables(to, _networks!.ReportTables()));
        }

        sections.Add("History");
        Report.Header(sb, "WinLevers full report", when, machineName);
        sb.AppendLine();
        sb.AppendLine($"Sections: {string.Join(" · ", sections)}");
        sb.Append(body);

        sb.AppendLine();
        sb.AppendLine("## History");

        Report.Append(sb, new ReportTable(
            "Recent batches",
            "What WinLevers changed, newest first. Each can be undone from History.",
            ["When", "Kind", "Outcome", "Note"],
            [.. _history.Batches.Select(b => (IReadOnlyList<string>)[b.When, b.Kind, b.Outcome, b.Note ?? string.Empty])]), 3);

        return sb.ToString();
    }

    // The dashboard's own report, without its title block and one heading
    // level down, so it sits inside this report's section.
    private static void AppendDemoted(StringBuilder sb, string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var start = Array.FindIndex(lines, l => l.StartsWith("## ", StringComparison.Ordinal));

        if (start < 0)
        {
            return;
        }

        sb.AppendLine();

        foreach (var line in lines[start..])
        {
            sb.AppendLine(line.StartsWith('#') ? "#" + line : line);
        }
    }
}
