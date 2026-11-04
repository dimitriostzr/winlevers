using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.InteropServices;
using WinLevers.Core.Defender;

namespace WinLevers.Windows.Defender;

/// <summary>Microsoft Defender through its WMI provider, its event log and MpCmdRun, all usable without administrator rights.</summary>
public sealed class WindowsDefender : IDefender
{
    private const string Namespace = @"root\Microsoft\Windows\Defender";
    private const string Log = "Microsoft-Windows-Windows Defender/Operational";

    private static string MpCmdRun => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");

    /// <inheritdoc/>
    public Task<DefenderStatus?> StatusAsync(CancellationToken cancellationToken = default) =>
        Task.Run<DefenderStatus?>(() =>
        {
            try
            {
                var item = Query(
                    "MSFT_MpComputerStatus",
                    "AMRunningMode, AntivirusEnabled, RealTimeProtectionEnabled, BehaviorMonitorEnabled, IoavProtectionEnabled, NISEnabled, IsTamperProtected, AntivirusSignatureVersion, AntivirusSignatureLastUpdated, DefenderSignaturesOutOfDate, QuickScanEndTime, FullScanEndTime, AMEngineVersion, AMProductVersion")
                    .FirstOrDefault();

                return item is null ? null : new DefenderStatus
                {
                    Mode = Text(item, "AMRunningMode") is { Length: > 0 } mode ? mode : "Not running",
                    AntivirusEnabled = Bool(item, "AntivirusEnabled"),
                    RealTimeProtection = Bool(item, "RealTimeProtectionEnabled"),
                    BehaviorMonitor = Bool(item, "BehaviorMonitorEnabled"),
                    DownloadProtection = Bool(item, "IoavProtectionEnabled"),
                    NetworkInspection = Bool(item, "NISEnabled"),
                    TamperProtection = Bool(item, "IsTamperProtected"),
                    SignatureVersion = Text(item, "AntivirusSignatureVersion"),
                    SignaturesUpdated = Date(item, "AntivirusSignatureLastUpdated"),
                    SignaturesOutOfDate = Bool(item, "DefenderSignaturesOutOfDate"),
                    QuickScanEnded = Date(item, "QuickScanEndTime"),
                    FullScanEnded = Date(item, "FullScanEndTime"),
                    EngineVersion = Text(item, "AMEngineVersion"),
                    ProductVersion = Text(item, "AMProductVersion"),
                };
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                return null;
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<(IReadOnlyList<DefenderDetection> Detections, string? Problem)> DetectionsAsync(CancellationToken cancellationToken = default) =>
        Task.Run<(IReadOnlyList<DefenderDetection>, string?)>(() =>
        {
            try
            {
                var threats = Query("MSFT_MpThreat", "ThreatID, ThreatName, SeverityID, CategoryID, IsActive, DidThreatExecute")
                    .GroupBy(t => Long(t, "ThreatID"))
                    .ToDictionary(g => g.Key, g => g.First());

                var detections = Query(
                    "MSFT_MpThreatDetection",
                    "ThreatID, InitialDetectionTime, ProcessName, Resources, DomainUser, DetectionSourceTypeID, ThreatStatusID, ActionSuccess")
                    .Select(d =>
                    {
                        var id = Long(d, "ThreatID");
                        threats.TryGetValue(id, out var threat);

                        return new DefenderDetection
                        {
                            ThreatId = id,
                            Name = threat is null ? $"Threat {id}" : Text(threat, "ThreatName"),
                            Severity = DefenderDetection.SeverityName(threat is null ? 0 : (int)Long(threat, "SeverityID")),
                            Category = DefenderDetection.CategoryName(threat is null ? 0 : (int)Long(threat, "CategoryID")),
                            IsActive = threat is not null && Bool(threat, "IsActive"),
                            DidRun = threat is not null && Bool(threat, "DidThreatExecute"),
                            Detected = Date(d, "InitialDetectionTime"),
                            Resources = Strings(d, "Resources"),
                            Process = Text(d, "ProcessName") is { Length: > 0 } process && process != "Unknown" ? process : null,
                            User = Text(d, "DomainUser") is { Length: > 0 } user ? user : null,
                            Source = DefenderDetection.SourceName((int)Long(d, "DetectionSourceTypeID")),
                            Outcome = DefenderDetection.StatusName((int)Long(d, "ThreatStatusID")),
                            ActionSucceeded = Bool(d, "ActionSuccess"),
                        };
                    })
                    .OrderByDescending(d => d.Detected)
                    .ToList();

                return (detections, null);
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                return ([], $"Defender's detection history could not be read: {exception.Message.Trim()}");
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<(IReadOnlyList<DefenderEvent> Events, string? Problem)> EventsAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
        Task.Run<(IReadOnlyList<DefenderEvent>, string?)>(() =>
        {
            var events = new List<DefenderEvent>();

            try
            {
                var ms = (long)Math.Max(0, (DateTimeOffset.Now - since).TotalMilliseconds);
                var query = new EventLogQuery(Log, PathType.LogName, $"*[System[TimeCreated[timediff(@SystemTime) <= {ms}]]]") { ReverseDirection = true };
                using var reader = new EventLogReader(query);

                for (var record = reader.ReadEvent(); record is not null && events.Count < 5000; record = reader.ReadEvent())
                {
                    using (record)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var (kind, title) = DefenderEvent.Describe(record.Id);
                        string message;

                        try
                        {
                            message = record.FormatDescription() ?? string.Empty;
                        }
                        catch (EventLogException)
                        {
                            message = string.Empty;
                        }

                        events.Add(new DefenderEvent(record.TimeCreated is { } at ? new DateTimeOffset(at) : DateTimeOffset.MinValue, record.Id, kind, title, message.Trim()));
                    }
                }

                return (events, null);
            }
            catch (Exception exception) when (exception is EventLogException or UnauthorizedAccessException)
            {
                return (events, $"Defender's event log could not be read: {exception.Message}");
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<(bool Clean, string Summary)> ScanAsync(DefenderScan scan, string? path, IProgress<string> output, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(MpCmdRun)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "-Scan", "-ScanType", ((int)scan).ToString(CultureInfo.InvariantCulture) },
        };

        if (scan == DefenderScan.Custom)
        {
            if (string.IsNullOrWhiteSpace(path) || !(File.Exists(path) || Directory.Exists(path)))
            {
                return (false, "Pick a file or folder that exists.");
            }

            start.ArgumentList.Add("-File");
            start.ArgumentList.Add(path);
        }

        var (code, _) = await RunAsync(start, output, cancellationToken, cancel: () => Cancel());

        // MpCmdRun: 0 nothing found, 2 something found and dealt with or reported.
        return code switch
        {
            0 => (true, "Finished: no threats found."),
            2 => (false, "Finished: threats were found. See Detections for what and what Defender did."),
            _ when cancellationToken.IsCancellationRequested => (true, "Stopped before it finished."),
            _ => (false, $"Defender stopped the scan (code {code})."),
        };
    }

    /// <inheritdoc/>
    public async Task<(bool Ok, string Summary)> UpdateSignaturesAsync(CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(MpCmdRun)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "-SignatureUpdate" },
        };

        var lines = new List<string>();
        var (code, _) = await RunAsync(start, new SyncProgress(lines.Add), cancellationToken, cancel: null);
        var said = lines.LastOrDefault(l => l.Trim().Length > 0)?.Trim();

        return code == 0
            ? (true, said is { Length: > 0 } ? said : "Security intelligence is up to date.")
            : (false, said is { Length: > 0 } ? $"{said} (code {code})" : $"The update did not complete (code {code}).");
    }

    private static async Task<(int Code, bool Started)> RunAsync(ProcessStartInfo start, IProgress<string> output, CancellationToken cancellationToken, Action? cancel)
    {
        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                output.Report(e.Data.Trim());
            }
        };

        if (!process.Start())
        {
            return (-1, false);
        }

        process.BeginOutputReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Defender's service does the scanning; ask it to stop, not just this front end.
            cancel?.Invoke();
            await process.WaitForExitAsync(CancellationToken.None);
        }

        return (process.ExitCode, true);
    }

    /// <inheritdoc/>
    public Task CancelScanAsync() => Task.Run(Cancel);

    // "MpCmdRun -Scan -Cancel" needs administrator rights (0x80070005 for a
    // standard user), but Defender stops a scan when the MpCmdRun that asked
    // for it ends, and a scan this user started runs under a MpCmdRun this
    // user owns. So that process is ended first; -Cancel is still asked, for
    // a scan started some other way, and works when WinLevers is elevated.
    private static void Cancel()
    {
        foreach (var id in ScanRequests())
        {
            try
            {
                using var request = Process.GetProcessById(id);
                request.Kill();
                request.WaitForExit(10_000);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Gone already, or not ours to end.
            }
        }

        try
        {
            using var stop = Process.Start(new ProcessStartInfo(MpCmdRun) { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "-Scan", "-Cancel" } });
            stop?.WaitForExit(10_000);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Nothing more to do: the scan finishes on its own.
        }
    }

    // MpCmdRun processes running a scan (not this page's own cancel request).
    private static List<int> ScanRequests()
    {
        var ids = new List<int>();

        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
            dynamic services = locator.ConnectServer(".", @"root\cimv2");
            dynamic set = services.ExecQuery("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'MpCmdRun.exe'");

            for (var i = 0; i < (int)set.Count; i++)
            {
                dynamic item = set.ItemIndex(i);
                string? command = item.CommandLine;

                if (command is not null && command.Contains("-Scan", StringComparison.OrdinalIgnoreCase) && !command.Contains("-Cancel", StringComparison.OrdinalIgnoreCase))
                {
                    ids.Add((int)item.ProcessId);
                }
            }
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            // Without the list, -Cancel is still asked.
        }

        return ids;
    }

    private static List<object> Query(string wmiClass, string properties)
    {
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
        dynamic services = locator.ConnectServer(".", Namespace);
        dynamic set = services.ExecQuery($"SELECT {properties} FROM {wmiClass}");
        var list = new List<object>();

        for (var i = 0; i < (int)set.Count; i++)
        {
            list.Add((object)set.ItemIndex(i));
        }

        return list;
    }

    private static object? Prop(object item, string name)
    {
        try
        {
            return (object?)((dynamic)item).Properties_.Item(name).Value;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static string Text(object item, string name) => Prop(item, name)?.ToString()?.Trim() ?? string.Empty;

    private static bool Bool(object item, string name) => Prop(item, name) is true;

    private static long Long(object item, string name) =>
        long.TryParse(Prop(item, name)?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static IReadOnlyList<string> Strings(object item, string name) =>
        Prop(item, name) is object[] values ? [.. values.Select(v => v?.ToString() ?? string.Empty).Where(v => v.Length > 0)] : [];

    // WMI dates are DMTF strings: 20261103122612.000000+120.
    private static DateTimeOffset? Date(object item, string name)
    {
        var text = Text(item, name);

        if (text.Length < 14 || !DateTime.TryParseExact(text[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return null;
        }

        var offset = text.Length >= 25 && int.TryParse(text[21..25], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var minutes)
            ? TimeSpan.FromMinutes(minutes)
            : TimeSpan.Zero;

        var value = new DateTimeOffset(local, offset);
        return value.Year < 2000 ? null : value;
    }

    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}
