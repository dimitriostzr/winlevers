using System.Globalization;
using System.Runtime.InteropServices;
using WinLevers.Core.Updates;

namespace WinLevers.Windows.Updates;

/// <summary>Windows Update through its own automation API, the one Settings and PowerShell's PSWindowsUpdate use.</summary>
/// <remarks>
/// Searching needs no administrator rights; downloading and installing do,
/// so <see cref="Install"/> runs in the administrator helper. Late-bound
/// through IDispatch rather than through hand-declared interfaces: the
/// automation API is designed for scripting, and a mistyped vtable slot
/// would fail far less clearly than a missing member does.
/// </remarks>
public sealed class WindowsUpdateAgent : IWindowsUpdateFinder
{
    // Not installed and not hidden: what Settings > Windows Update offers.
    private const string Criteria = "IsInstalled=0 and IsHidden=0";

    // OperationResultCode: succeeded, succeeded with errors.
    private const int Succeeded = 2;
    private const int SucceededWithErrors = 3;

    private dynamic? _session;
    private dynamic? _found;

    /// <inheritdoc/>
    public Task<UpdateScan> FindAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            try
            {
                var found = new WindowsUpdateAgent().Search();
                var updates = new List<PendingUpdate>();

                for (var i = 0; i < (int)found.Count; i++)
                {
                    updates.Add(ToPending(found.Item(i)));
                }

                return new UpdateScan(updates);
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                return UpdateScan.Failed($"Windows Update could not be checked: {Describe(exception)}");
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<WindowsUpdateStatus?> StatusAsync(CancellationToken cancellationToken = default) =>
        Task.Run<WindowsUpdateStatus?>(() =>
        {
            try
            {
                const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
                string Text(string name) => Microsoft.Win32.Registry.GetValue(key, name, null)?.ToString() ?? string.Empty;

                var build = Text("CurrentBuild");
                var edition = Text("ProductName");

                // Windows 11 still calls itself Windows 10 in ProductName.
                if (int.TryParse(build, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 22000)
                {
                    edition = edition.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
                }

                var ubr = Microsoft.Win32.Registry.GetValue(key, "UBR", null) is int revision ? $".{revision}" : string.Empty;

                DateTimeOffset? lastInstalled = null;
                var restart = false;

                try
                {
                    dynamic results = Create("Microsoft.Update.AutoUpdate").Results;
                    object installed = results.LastInstallationSuccessDate;

                    if (installed is DateTime when && when.Year > 2000)
                    {
                        lastInstalled = new DateTimeOffset(DateTime.SpecifyKind(when, DateTimeKind.Utc)).ToLocalTime();
                    }

                    restart = (bool)Create("Microsoft.Update.SystemInfo").RebootRequired;
                }
                catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
                {
                    // The dates are a nicety; the version is still worth showing.
                }

                return new WindowsUpdateStatus(edition, Text("DisplayVersion"), build + ubr, lastInstalled, restart);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return null;
            }
        }, cancellationToken);

    /// <summary>Downloads and installs one update by its id. Never throws.</summary>
    /// <remarks>The first call searches once; later calls in the same run reuse what it found.</remarks>
    public UpdateOutcome Install(UpdateJob job, Action<string> phase)
    {
        try
        {
            if (_found is null)
            {
                phase("Asking Windows Update…");
                _found = Search();
            }

            dynamic? update = null;

            for (var i = 0; i < (int)_found.Count && update is null; i++)
            {
                dynamic candidate = _found.Item(i);

                if (string.Equals((string)candidate.Identity.UpdateID, job.Id, StringComparison.OrdinalIgnoreCase))
                {
                    update = candidate;
                }
            }

            if (update is null)
            {
                return new UpdateOutcome(job.Id, UpdateStatus.Skipped, "Windows Update no longer offers it: it may have been installed meanwhile.");
            }

            // Ticking it on the page is the agreement Settings would ask for.
            if (!(bool)update.EulaAccepted)
            {
                update.AcceptEula();
            }

            dynamic list = Create("Microsoft.Update.UpdateColl");
            list.Add(update);

            if (!(bool)update.IsDownloaded)
            {
                phase("Downloading…");
                dynamic downloader = _session!.CreateUpdateDownloader();
                downloader.Updates = list;
                dynamic downloaded = downloader.Download();

                if ((int)downloaded.ResultCode is not (Succeeded or SucceededWithErrors))
                {
                    return new UpdateOutcome(job.Id, UpdateStatus.Failed, $"Windows Update could not download it ({Hex((int)downloaded.HResult)}).");
                }
            }

            phase("Installing…");
            dynamic installer = _session!.CreateUpdateInstaller();
            installer.Updates = list;
            dynamic result = installer.Install();

            return (int)result.ResultCode is Succeeded or SucceededWithErrors
                ? (bool)result.RebootRequired
                    ? new UpdateOutcome(job.Id, UpdateStatus.RestartNeeded, "Installed. Restart the PC to finish.")
                    : new UpdateOutcome(job.Id, UpdateStatus.Updated, "Installed.")
                : new UpdateOutcome(job.Id, UpdateStatus.Failed, $"Windows Update could not install it ({Hex((int)result.HResult)}).");
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return new UpdateOutcome(job.Id, UpdateStatus.Failed, $"Windows Update failed: {Describe(exception)}");
        }
    }

    private dynamic Search()
    {
        _session = Create("Microsoft.Update.Session");
        _session.ClientApplicationID = "WinLevers";

        dynamic searcher = _session.CreateUpdateSearcher();
        dynamic result = searcher.Search(Criteria);

        return result.Updates;
    }

    private static PendingUpdate ToPending(dynamic update)
    {
        var kb = new List<string>();

        for (var i = 0; i < (int)update.KBArticleIDs.Count; i++)
        {
            kb.Add("KB" + (string)update.KBArticleIDs.Item(i));
        }

        var detail = new List<string>();
        string? category = (int)update.Categories.Count > 0 ? (string)update.Categories.Item(0).Name : null;

        if (category is { Length: > 0 })
        {
            detail.Add(category);
        }

        var size = (decimal)update.MaxDownloadSize;

        if (size > 0)
        {
            detail.Add(size >= 1024 * 1024 * 1024
                ? string.Create(CultureInfo.CurrentCulture, $"up to {size / (1024 * 1024 * 1024):0.#} GB")
                : string.Create(CultureInfo.CurrentCulture, $"up to {Math.Max(1, size / (1024 * 1024)):0} MB"));
        }

        // RebootBehavior: 0 never, 1 always, 2 can ask.
        var reboot = (int)update.InstallationBehavior.RebootBehavior != 0;

        return new PendingUpdate(
            UpdateKind.Windows,
            (string)update.Identity.UpdateID,
            (string)update.Title,
            null,
            kb.Count > 0 ? string.Join(", ", kb) : string.Empty,
            "Windows Update")
        {
            Detail = detail.Count > 0 ? string.Join(" · ", detail) : null,
            MayRestart = reboot,
            IsOptional = (bool)update.BrowseOnly,
        };
    }

    private static dynamic Create(string progId) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(progId, throwOnError: true)!)!;

    private static string Describe(Exception exception) => exception is COMException com
        ? com.HResult switch
        {
            unchecked((int)0x8024402C) or unchecked((int)0x80072EE7) or unchecked((int)0x80072EFD) => "this PC cannot reach Windows Update. Check the internet connection.",
            unchecked((int)0x80240044) => "it needs administrator rights.",
            unchecked((int)0x8024001E) => "the Windows Update service is shutting down. Try again in a minute.",
            unchecked((int)0x80240016) => "another installation is under way. Try again when it finishes.",
            _ => $"{com.Message.Trim()} ({Hex(com.HResult)})",
        }
        : exception.Message;

    private static string Hex(int hresult) => $"0x{hresult:X8}";
}
