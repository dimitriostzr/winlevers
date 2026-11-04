using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.Apply;
using WinLevers.Core.Startup;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Startup;

/// <summary>Reads the startup items and keeps WinLevers' own record of when each first appeared.</summary>
public sealed class StartupService
{
    private readonly Func<StartupScan> _read;
    private readonly IStartupHistoryStore _history;
    private readonly TimeProvider _clock;

    /// <summary>Creates the service.</summary>
    /// <param name="read">Reads every startup item; slow.</param>
    /// <param name="history">Where the first-seen record is kept.</param>
    /// <param name="clock">The time a check is stamped with, for tests.</param>
    public StartupService(Func<StartupScan> read, IStartupHistoryStore history, TimeProvider? clock = null)
    {
        _read = read;
        _history = history;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Reads everything and compares it with the last check, then records this one.</summary>
    public (StartupScan Scan, StartupCheck Check) Load()
    {
        var scan = _read();
        var check = _history.Load().Check(scan.Items, _clock.GetUtcNow());
        _history.Save(check.History);
        return (scan, check);
    }
}

/// <summary>The Startup area: one list per page, filters, and the switch.</summary>
/// <remarks>
/// One view model for the four pages, so one read of the machine serves them
/// all and the selection is per page. It plans; the preview applies.
/// </remarks>
public sealed partial class StartupViewModel : ObservableObject
{
    private readonly StartupService _service;
    private List<StartupRowViewModel> _all = [];
    private bool _loaded;

    /// <summary>Creates the area over the service that reads it.</summary>
    public StartupViewModel(StartupService service) => _service = service;

    /// <summary>The rows of the open page that the filters let through.</summary>
    public ObservableCollection<StartupRowViewModel> Rows { get; } = [];

    /// <summary>Which page is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Explanation))]
    public partial LensKind Page { get; set; } = LensKind.StartupSignIn;

    /// <summary>Narrows the list to names, publishers and commands that contain this.</summary>
    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    /// <summary>Whether items with a verified Microsoft signature are hidden.</summary>
    [ObservableProperty]
    public partial bool HideMicrosoft { get; set; } = true;

    /// <summary>Whether only items that appeared since the previous check are shown.</summary>
    [ObservableProperty]
    public partial bool OnlyNew { get; set; }

    /// <summary>Whether a read is under way.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>The line under the title: what the page holds.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>What appeared and disappeared since the previous check, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    public partial string Changes { get; set; } = string.Empty;

    /// <summary>Places that could not be read, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblems))]
    public partial string Problems { get; set; } = string.Empty;

    /// <summary>The row whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    public partial StartupRowViewModel? Selected { get; set; }

    /// <summary>"3 ticked".</summary>
    [ObservableProperty]
    public partial string SelectionText { get; set; } = string.Empty;

    /// <summary>Whether any row is ticked.</summary>
    [ObservableProperty]
    public partial bool HasTicked { get; set; }

    /// <summary>Whether a row's details are shown.</summary>
    public bool HasDetails => Selected is not null;

    /// <summary>Whether anything appeared or went since the last check.</summary>
    public bool HasChanges => Changes.Length > 0;

    /// <summary>Whether something could not be read.</summary>
    public bool HasProblems => Problems.Length > 0;

    /// <summary>The page's title.</summary>
    public string Title => TitleOf(Page);

    /// <summary>What the page lists and what switching off does.</summary>
    public string Explanation => Page switch
    {
        LensKind.StartupTasks =>
            "Tasks Windows and your programs run on a schedule, at sign-in or at boot. Switching one off disables it in Task Scheduler; it stays registered and can be switched back on.",
        LensKind.StartupServices =>
            "Programs Windows runs in the background, often before anyone signs in. Switching one off sets it to Disabled; switching on sets it to Manual. Undo from History puts back exactly what it was. Switching off a service something depends on can stop that from working.",
        LensKind.StartupShell =>
            "Add-ons Explorer loads into itself for context menus and icon overlays. A broken one can slow down or crash Explorer. Switching one off adds it to Explorer's blocked list; it takes effect when Explorer restarts.",
        _ =>
            "Programs started when you sign in, from the Run keys and the Startup folders. Switching one off is the same switch as Task Manager's Startup apps page: the entry stays where it is, and Windows skips it.",
    };

    /// <summary>The ticked rows of the open page.</summary>
    public IReadOnlyList<StartupItem> Ticked => [.. Rows.Where(r => r.IsTicked).Select(r => r.Item)];

    /// <summary>Opens a page, reading the machine the first time.</summary>
    public async Task ShowAsync(LensKind page)
    {
        Page = page;

        if (!_loaded)
        {
            await RefreshAsync();
        }
    }

    /// <summary>Reads everything again.</summary>
    /// <remarks>Off the UI thread: checking every file's signature takes seconds.</remarks>
    public async Task RefreshAsync()
    {
        IsBusy = true;
        Status = "Reading what Windows starts…";

        try
        {
            var (scan, check) = await Task.Run(_service.Load);
            var added = check.Added.Select(i => i.Id).ToHashSet();

            foreach (var row in _all)
            {
                row.PropertyChanged -= OnRowChanged;
            }

            _all = [.. scan.Items.Select(item => new StartupRowViewModel(item, added.Contains(item.Id), check.History.FirstSeen(item.Id)))];

            foreach (var row in _all)
            {
                row.PropertyChanged += OnRowChanged;
            }

            Problems = string.Join(" ", scan.Problems);
            Changes = DescribeChanges(check);
            _loaded = true;
            ApplyFilter();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The batch that switches the ticked rows off or on.</summary>
    public BatchPlan PlanTicked(StartupState target) => StartupPlanner.Plan(Ticked, target);

    /// <summary>Ticks every visible row, or clears them if all are ticked.</summary>
    public void TickAll()
    {
        var tick = Rows.Any(r => !r.IsTicked);

        foreach (var row in Rows)
        {
            row.IsTicked = tick;
        }
    }

    partial void OnPageChanged(LensKind value) => ApplyFilter();

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnHideMicrosoftChanged(bool value) => ApplyFilter();

    partial void OnOnlyNewChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        var kinds = KindsOf(Page);
        var text = Search.Trim();
        var onPage = _all.Where(r => kinds.Contains(r.Item.Kind)).ToList();

        Rows.Clear();

        foreach (var row in onPage)
        {
            if ((HideMicrosoft && row.Item.IsMicrosoft)
                || (OnlyNew && !row.IsNew)
                || (text.Length > 0 && !row.Matches(text)))
            {
                continue;
            }

            Rows.Add(row);
        }

        var microsoft = onPage.Count(r => r.Item.IsMicrosoft);
        var off = onPage.Count(r => r.Item.State == StartupState.Disabled);
        var news = onPage.Count(r => r.IsNew);

        Status = $"{onPage.Count} in all · {off} switched off"
            + (microsoft > 0 ? $" · {microsoft} signed by Microsoft{(HideMicrosoft ? ", hidden" : string.Empty)}" : string.Empty)
            + (news > 0 ? $" · {news} new" : string.Empty);

        if (Selected is not null && !Rows.Contains(Selected))
        {
            Selected = null;
        }

        UpdateTicked();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StartupRowViewModel.IsTicked))
        {
            UpdateTicked();
        }
    }

    private void UpdateTicked()
    {
        var ticked = Rows.Count(r => r.IsTicked);
        HasTicked = ticked > 0;
        SelectionText = ticked == 0 ? string.Empty : $"{ticked} ticked";
    }

    private static string DescribeChanges(StartupCheck check)
    {
        if (check.PreviousCheckUtc is not { } previous)
        {
            return "First check: from now on, anything that appears or disappears between visits is pointed out here.";
        }

        if (check.Added.Count == 0 && check.Removed.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>();

        if (check.Added.Count > 0)
        {
            parts.Add($"{check.Added.Count} new ({Names(check.Added.Select(i => i.Name))})");
        }

        if (check.Removed.Count > 0)
        {
            parts.Add($"{check.Removed.Count} gone ({Names(check.Removed.Select(i => i.Name))})");
        }

        return $"Since {previous.ToLocalTime():d MMM HH:mm}: " + string.Join("; ", parts) + ".";
    }

    private static string Names(IEnumerable<string> names)
    {
        var list = names.ToList();
        return string.Join(", ", list.Take(4)) + (list.Count > 4 ? $" and {list.Count - 4} more" : string.Empty);
    }
}

/// <summary>One startup item as a row of the list, with its details.</summary>
public sealed partial class StartupRowViewModel : ObservableObject
{
    /// <summary>Creates the row.</summary>
    /// <param name="item">The item.</param>
    /// <param name="isNew">Whether it appeared since the previous check.</param>
    /// <param name="firstSeen">When WinLevers first saw it.</param>
    public StartupRowViewModel(StartupItem item, bool isNew, DateTimeOffset? firstSeen)
    {
        Item = item;
        IsNew = isNew;
        FirstSeen = firstSeen;
    }

    /// <summary>The item.</summary>
    public StartupItem Item { get; }

    /// <summary>Whether it appeared since the previous check.</summary>
    public bool IsNew { get; }

    /// <summary>When WinLevers first saw it.</summary>
    public DateTimeOffset? FirstSeen { get; }

    /// <summary>Whether it is ticked for the switch.</summary>
    [ObservableProperty]
    public partial bool IsTicked { get; set; }

    /// <summary>What to call it.</summary>
    public string Name => Item.Name;

    /// <summary>What to search the web for: its name and the file it runs.</summary>
    public string SearchQuery => Item.ImagePath is { Length: > 0 } file ? $"{Item.Name} {System.IO.Path.GetFileName(file)}" : Item.Name;

    /// <summary>Who signed it, or else whom it claims to be from.</summary>
    public string Publisher => Item.File switch
    {
        { Signer: { } signer } => signer,
        { Company: { } company } => company,
        null when Item.ImagePath is null => "—",
        _ => "Unknown",
    };

    /// <summary>The signature in one word.</summary>
    public string SignatureLabel => Item.File?.Signature switch
    {
        SignatureState.Verified => "Signed",
        SignatureState.Unsigned => "Unsigned",
        SignatureState.Invalid => "Bad signature",
        SignatureState.Missing => "File missing",
        _ => "Not checked",
    };

    /// <summary>How the signature word is drawn.</summary>
    public StateTone SignatureTone => Item.File?.Signature switch
    {
        SignatureState.Verified => StateTone.Positive,
        SignatureState.Invalid => StateTone.Negative,
        SignatureState.Unsigned or SignatureState.Missing => StateTone.Caution,
        _ => StateTone.Muted,
    };

    /// <summary>On or Off.</summary>
    public string StateLabel => Item.State == StartupState.Enabled ? "On" : "Off";

    /// <summary>How the state is drawn.</summary>
    public StateTone StateTone => Item.State == StartupState.Enabled ? StateTone.Positive : StateTone.Muted;

    /// <summary>What it runs.</summary>
    public string Command => Item.Command;

    /// <summary>Where it is registered.</summary>
    public string Location => Item.Location;

    /// <summary>When it runs.</summary>
    public string Trigger => Item.Trigger ?? string.Empty;

    /// <summary>The earliest date known for it, or a dash.</summary>
    public string AddedText => Item.AddedUtc is { } added ? added.ToLocalTime().ToString("yyyy-MM-dd") : "—";

    /// <summary>The file that runs, or why there is none.</summary>
    public string FileText => Item.ImagePath ?? "No file could be told from the command.";

    /// <summary>Who registered it, or the account it runs as.</summary>
    public string AuthorText => Item.Author ?? "Not recorded";

    /// <summary>What it says about itself, or what WinLevers noticed about it.</summary>
    public string Description => Item.Description ?? Item.File?.Description ?? string.Empty;

    /// <summary>Every date known for it, in one line.</summary>
    public string DatesText
    {
        get
        {
            var parts = new List<string>();

            if (Item.RegisteredUtc is { } registered)
            {
                parts.Add($"registered {registered.ToLocalTime():yyyy-MM-dd}");
            }

            if (Item.File?.CreatedUtc is { } created)
            {
                parts.Add($"file created {created.ToLocalTime():yyyy-MM-dd}");
            }

            if (FirstSeen is { } seen)
            {
                parts.Add($"first seen by WinLevers {seen.ToLocalTime():yyyy-MM-dd}");
            }

            return parts.Count == 0 ? "No dates recorded" : string.Join(" · ", parts);
        }
    }

    /// <summary>Why it cannot be switched, or empty.</summary>
    public string NoSwitchText => Item.Switch is null ? Item.NoSwitchReason ?? "WinLevers cannot switch this." : string.Empty;

    /// <summary>Whether it changes the whole machine when switched.</summary>
    public string ScopeText => Item.Switch?.Scope == Core.Levers.LeverScope.Machine
        ? "Switching it needs administrator permission."
        : Item.Switch is null ? string.Empty : "Switching it needs no special permission.";

    /// <summary>Whether a filter word matches it.</summary>
    public bool Matches(string text) =>
        Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || Publisher.Contains(text, StringComparison.OrdinalIgnoreCase)
        || Command.Contains(text, StringComparison.OrdinalIgnoreCase)
        || Location.Contains(text, StringComparison.OrdinalIgnoreCase);

    /// <summary>Used by screen readers to name the row.</summary>
    public override string ToString() => Name;
}
