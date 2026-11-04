using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.SystemInfo;
using WinLevers.Core.Tools;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Reporting;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Tools;

/// <summary>A folder or file in the space list, with its share of the folder for the bar.</summary>
public sealed record SpaceRow(SpaceItem Item, double Fraction)
{
    /// <summary>"12.9 GB".</summary>
    public string SizeText => InfoFormat.Bytes(Item.Bytes);

    /// <summary>"38%".</summary>
    public string ShareText => $"{Fraction * 100:0}%";

    /// <summary>The bar's value, 0 to 100.</summary>
    public double Percent => Fraction * 100;

    /// <summary>"39,551 files" for a folder; the folder it is in for a file.</summary>
    public string Detail => Item.IsFolder ? $"{Item.Files.ToString("N0", CultureInfo.CurrentCulture)} files" : System.IO.Path.GetDirectoryName(Item.Path) ?? string.Empty;

    /// <summary>A folder or a file icon.</summary>
    public string Glyph => Item.IsFolder ? "" : "";
}

/// <summary>The Space page: what takes the room in a folder, one level at a time, and the largest files under it.</summary>
public sealed partial class SpaceViewModel(ISpaceScanner scanner) : ObservableObject, IReportable
{
    private readonly Stack<string> _back = [];
    private CancellationTokenSource? _stop;

    /// <summary>The drives to start from.</summary>
    public IReadOnlyList<string> Drives { get; } = [.. Environment.GetLogicalDrives()];

    /// <summary>The folder being looked at.</summary>
    [ObservableProperty]
    public partial string Folder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>What is directly in it, largest first.</summary>
    public ObservableCollection<SpaceRow> Items { get; } = [];

    /// <summary>The largest files anywhere under it.</summary>
    public ObservableCollection<SpaceRow> LargestFiles { get; } = [];

    /// <summary>Whether a scan is under way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsScanning { get; set; }

    /// <summary>Whether no scan is under way.</summary>
    public bool IsIdle => !IsScanning;

    /// <summary>What the scan is doing, or what it found.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = "Pick a drive or folder and press Scan.";

    /// <summary>Whether there is a folder to go back to.</summary>
    [ObservableProperty]
    public partial bool CanGoBack { get; set; }

    /// <summary>The row selected.</summary>
    [ObservableProperty]
    public partial SpaceRow? Selected { get; set; }

    /// <inheritdoc/>
    public string ReportTitle => "Disk space";

    /// <inheritdoc/>
    public string ReportSlug => "disk-space";

    /// <summary>Adds up the folder.</summary>
    public async Task ScanAsync()
    {
        if (IsScanning || !Directory.Exists(Folder))
        {
            Status = Directory.Exists(Folder) ? Status : "That folder does not exist.";
            return;
        }

        IsScanning = true;
        _stop = new CancellationTokenSource();
        Status = $"Adding up {Folder}…";
        var folder = Folder;

        try
        {
            var progress = new Progress<int>(n => Status = $"Adding up {folder}… {n.ToString("N0", CultureInfo.CurrentCulture)} folders read");
            var (children, largest, unreadable) = await scanner.ScanAsync(folder, progress, _stop.Token);
            var total = Math.Max(1, children.Sum(c => c.Bytes));
            var top = Math.Max(1, largest.Count == 0 ? 1 : largest.Max(f => f.Bytes));

            Items.Clear();
            LargestFiles.Clear();

            foreach (var child in children)
            {
                Items.Add(new SpaceRow(child, (double)child.Bytes / total));
            }

            foreach (var file in largest)
            {
                LargestFiles.Add(new SpaceRow(file, (double)file.Bytes / top));
            }

            Status = $"{InfoFormat.Bytes(children.Sum(c => c.Bytes))} in {folder}" + (unreadable > 0 ? $" · {unreadable} folders could not be read" : string.Empty);
        }
        catch (OperationCanceledException)
        {
            Status = "Stopped.";
        }
        finally
        {
            _stop.Dispose();
            _stop = null;
            IsScanning = false;
        }
    }

    /// <summary>Stops the scan.</summary>
    public void Stop() => _stop?.Cancel();

    /// <summary>Goes into a folder and adds it up.</summary>
    public async Task OpenAsync(SpaceRow row)
    {
        if (!row.Item.IsFolder || IsScanning)
        {
            return;
        }

        _back.Push(Folder);
        CanGoBack = true;
        Folder = row.Item.Path;
        await ScanAsync();
    }

    /// <summary>Goes back to the folder before.</summary>
    public async Task BackAsync()
    {
        if (_back.Count == 0 || IsScanning)
        {
            return;
        }

        Folder = _back.Pop();
        CanGoBack = _back.Count > 0;
        await ScanAsync();
    }

    /// <inheritdoc/>
    public ReportTable CsvTable() => new(
        "Disk space",
        $"What is in {Folder}, largest first.",
        ["Name", "Size", "Share", "Files", "Path"],
        [.. Items.Select(r => (IReadOnlyList<string>)[r.Item.Name, r.SizeText, r.ShareText, r.Item.Files.ToString(CultureInfo.InvariantCulture), r.Item.Path])]);

    /// <inheritdoc/>
    public IReadOnlyList<ReportTable> ReportTables() =>
    [
        CsvTable(),
        new ReportTable("Largest files", null, ["File", "Size", "Folder"], [.. LargestFiles.Select(r => (IReadOnlyList<string>)[r.Item.Name, r.SizeText, r.Detail])]),
    ];
}

/// <summary>One cleanup category as a row.</summary>
public sealed partial class CleanupRow(CleanupCategory category) : ObservableObject
{
    /// <summary>The category.</summary>
    public CleanupCategory Category { get; } = category;

    /// <summary>Whether to clean it.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; }

    /// <summary>What it holds, or null when it cannot be measured without administrator rights.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    public partial (long Bytes, int Files)? Size { get; set; }

    /// <summary>Whether it is being measured.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    public partial bool IsMeasuring { get; set; }

    /// <summary>Why it cannot be cleaned now, such as its browser being open, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTick))]
    public partial string Blocked { get; set; } = string.Empty;

    /// <summary>What cleaning it did.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultTone))]
    public partial string Result { get; set; } = string.Empty;

    /// <summary>Whether the result was a failure.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultTone))]
    public partial bool Failed { get; set; }

    /// <summary>Whether it can be ticked.</summary>
    public bool CanTick => Blocked.Length == 0;

    /// <summary>"2.1 GB in 9,299 files", "Measuring…", or "Needs administrator rights to measure".</summary>
    public string SizeText => IsMeasuring ? "Measuring…"
        : Size is { } size ? (size.Bytes == 0 ? "Empty" : $"{InfoFormat.Bytes(size.Bytes)} in {size.Files.ToString("N0", CultureInfo.CurrentCulture)} files")
        : "Size needs administrator rights to read";

    /// <summary>"Needs administrator rights" for the system's categories.</summary>
    public string AdminText => Category.NeedsAdmin ? "Administrator" : "You";

    /// <summary>How the result is drawn.</summary>
    public StateTone ResultTone => Failed ? StateTone.Negative : StateTone.Positive;
}

/// <summary>The Cleanup page: what can go, how big it is, and emptying the ticked ones.</summary>
/// <remarks>
/// Your own categories are emptied in this process; Windows' go to the
/// administrator helper together, as category names it resolves itself.
/// Deleted files do not go to the Recycle Bin and cannot be brought back.
/// </remarks>
public sealed partial class CleanupViewModel(ICleaner cleaner, IUpdateInstaller admin) : ObservableObject
{
    private bool _loaded;

    /// <summary>Every category.</summary>
    public ObservableCollection<CleanupRow> Rows { get; } = [.. CleanupCatalog.All.Select(c => new CleanupRow(c))];

    /// <summary>Whether anything is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    /// <summary>What happened last.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Whether nothing is running.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The ticked rows.</summary>
    public IReadOnlyList<CleanupRow> Ticked => [.. Rows.Where(r => r.IsTicked && r.CanTick)];

    /// <summary>Measures every category the first time the page opens.</summary>
    public async Task ShowAsync()
    {
        if (!_loaded && !IsBusy)
        {
            _loaded = true;
            await MeasureAsync();
        }
    }

    /// <summary>Measures every category again.</summary>
    public async Task MeasureAsync()
    {
        IsBusy = true;
        Status = "Measuring…";

        try
        {
            foreach (var row in Rows)
            {
                row.IsMeasuring = true;
                row.Blocked = cleaner.IsBlocked(row.Category) ? $"Close {(row.Category.MustBeClosed == "msedge" ? "Edge" : "Chrome")} first" : string.Empty;

                if (row.Blocked.Length > 0)
                {
                    row.IsTicked = false;
                }
            }

            await Task.WhenAll(Rows.Select(async row =>
            {
                row.Size = await cleaner.MeasureAsync(row.Category, CancellationToken.None);
                row.IsMeasuring = false;
            }));

            var total = Rows.Sum(r => r.Size?.Bytes ?? 0);
            Status = $"{InfoFormat.Bytes(total)} can be cleaned, not counting what needs administrator rights to measure.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>What the confirmation says.</summary>
    public string ConfirmText(IReadOnlyList<CleanupRow> rows)
    {
        var lines = rows.Select(r => $"• {r.Category.Name}: {r.SizeText}").ToList();
        lines.Add(string.Empty);

        if (rows.Any(r => r.Category.NeedsAdmin))
        {
            lines.Add("Windows asks once for administrator rights for the system's folders.");
        }

        lines.Add("Files in use are left alone. Deleted files do not go to the Recycle Bin and cannot be brought back.");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Empties the ticked categories, then measures again.</summary>
    public async Task CleanAsync(IReadOnlyList<CleanupRow> rows)
    {
        if (rows.Count == 0 || IsBusy)
        {
            return;
        }

        IsBusy = true;
        long freed = 0;

        try
        {
            foreach (var row in rows.Where(r => !r.Category.NeedsAdmin))
            {
                row.Result = "Cleaning…";
                var result = await cleaner.CleanAsync(row.Category, CancellationToken.None);
                freed += result.FreedBytes;
                row.Failed = false;
                row.Result = $"Freed {InfoFormat.Bytes(result.FreedBytes)}" + (result.Skipped > 0 ? $"; {result.Skipped} left (in use or too new)" : string.Empty);
            }

            var system = rows.Where(r => r.Category.NeedsAdmin).ToList();

            if (system.Count > 0)
            {
                foreach (var row in system)
                {
                    row.Result = "Waiting for administrator approval…";
                }

                var outcomes = await admin.InstallAsync([.. system.Select(r => AdminJob.Cleanup(r.Category.Key, r.Category.Name))], new Progress<UpdateOutcome>(), CancellationToken.None);

                foreach (var outcome in outcomes)
                {
                    if (system.FirstOrDefault(r => r.Category.Key == outcome.Id) is { } row)
                    {
                        row.Failed = !outcome.Succeeded;
                        row.Result = outcome.Message;
                    }
                }
            }

            foreach (var row in rows)
            {
                row.IsTicked = false;
            }

            Status = $"Freed {InfoFormat.Bytes(freed)} from your own folders" + (system.Count > 0 ? "; the system's results are on their rows." : ".");
        }
        finally
        {
            IsBusy = false;
        }

        var status = Status;
        await MeasureAsync();
        Status = status;
    }
}
