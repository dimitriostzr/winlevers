using WinLevers.Core.Programs;
using WinLevers.Core.Updates;
using WinLevers.Presentation.Programs;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The Installed apps page: filters, ticks, and who removes what.</summary>
public class ProgramsViewModelTests
{
    private static readonly InstalledProgram Vlc = new("desktop:HKLM64:VLC", "VLC media player", ProgramSource.Desktop)
    {
        Publisher = "VideoLAN", Version = "3.0.23", SizeBytes = 200, InstalledOn = new DateOnly(2026, 1, 1), ForAllUsers = true, UninstallCommand = "u.exe",
    };

    private static readonly InstalledProgram Code = new("desktop:HKCU:Code", "VS Code", ProgramSource.Desktop)
    {
        Publisher = "Microsoft", SizeBytes = 900, InstalledOn = new DateOnly(2026, 6, 1), QuietUninstallCommand = "unins000.exe /SILENT",
    };

    private static readonly InstalledProgram Calculator = new("store:Calc_1", "Calculator", ProgramSource.Store)
    {
        Publisher = "Microsoft", PackageFullName = "Calc_1", InstalledOn = new DateOnly(2025, 1, 1),
    };

    private static readonly InstalledProgram Shell = new("store:Shell_1", "Shell experience", ProgramSource.Store)
    {
        PackageFullName = "Shell_1", IsWindowsPart = true,
    };

    private readonly Recording _local = new();
    private readonly Recording _admin = new();
    private readonly InMemoryUpdateLog _log = new();

    [Fact]
    public async Task PartsOfWindowsAreHiddenUntilAskedFor()
    {
        var page = await Page();

        Assert.Equal(["Calculator", "VLC media player", "VS Code"], page.Rows.Select(r => r.Name));

        page.HideWindowsParts = false;

        Assert.Equal(4, page.Rows.Count);
        Assert.False(page.Rows.Single(r => r.Name == "Shell experience").CanTick);
    }

    [Fact]
    public async Task FiltersAndSortsNarrowAndReorder()
    {
        var page = await Page();

        page.SourceIndex = 1;
        Assert.Equal(["VLC media player", "VS Code"], page.Rows.Select(r => r.Name));

        page.SourceIndex = 0;
        page.SortIndex = (int)ProgramSort.Size;
        Assert.Equal("VS Code", page.Rows[0].Name);

        page.SortIndex = (int)ProgramSort.Installed;
        Assert.Equal("VS Code", page.Rows[0].Name);

        page.Search = "videolan";
        Assert.Equal("VLC media player", Assert.Single(page.Rows).Name);
    }

    [Fact]
    public async Task MachineWideProgramsGoToTheAdministratorTogetherAndLast()
    {
        var page = await Page();

        foreach (var row in page.Rows)
        {
            row.IsTicked = true;
        }

        Assert.Equal("Uninstall 3 apps…", page.RemoveLabel);

        await page.RemoveAsync(page.Ticked);

        Assert.Equivalent(new[] { "store:Calc_1", "desktop:HKCU:Code" }, _local.Jobs.Select(j => j.Id));
        Assert.Equal(["desktop:HKLM64:VLC"], _admin.Jobs.Select(j => j.Id));
        Assert.All(_local.Jobs.Concat(_admin.Jobs), j => Assert.Equal(UpdateJobKind.Uninstall, j.Kind));
        Assert.Equal(3, _log.Read().Count);
        Assert.All(_log.Read(), e => Assert.Equal("removed", e.ToVersion));
        Assert.Contains("3 uninstalled", page.Status);
    }

    [Fact]
    public async Task NothingIsAskedOfTheAdministratorWhenNothingNeedsIt()
    {
        var page = await Page();
        page.Rows.Single(r => r.Name == "VS Code").IsTicked = true;

        await page.RemoveAsync(page.Ticked);

        Assert.Single(_local.Jobs);
        Assert.Empty(_admin.Jobs);
    }

    [Fact]
    public async Task TheConfirmationNamesTheAppsThePromptAndThatItIsFinal()
    {
        var page = await Page();
        page.Rows.Single(r => r.Name == "VLC media player").IsTicked = true;

        var text = page.ConfirmText(page.Ticked);

        Assert.Contains("• VLC media player 3.0.23", text);
        Assert.Contains("administrator rights", text);
        Assert.Contains("its own uninstaller opens", text);
        Assert.Contains("cannot be undone", text);
    }

    [Fact]
    public async Task TheRemovedPageListsTheNewestFirst()
    {
        var page = await Page();
        page.Rows.Single(r => r.Name == "VS Code").IsTicked = true;
        await page.RemoveAsync(page.Ticked);
        page.Rows.Single(r => r.Name == "Calculator").IsTicked = true;
        await page.RemoveAsync(page.Ticked);

        var removed = new RemovedAppsViewModel(_log);
        removed.Refresh();

        Assert.Equal(["Calculator", "VS Code"], removed.Entries.Select(e => e.Entry.Name));
        Assert.Equal("Uninstalled", removed.Entries[0].StatusText);
    }

    [Fact]
    public async Task EssentialAppsAreLockedUntilAllowedAndLockedAgainUnticked()
    {
        var webView = new InstalledProgram("desktop:HKLM64:WV", "Microsoft Edge WebView2 Runtime", ProgramSource.Desktop) { ForAllUsers = true, UninstallCommand = "setup.exe" };
        var page = new ProgramsViewModel(new Fixed([Vlc, webView]), _local, _admin, _log);
        await page.ShowAsync();
        var row = page.Rows.Single(r => r.Program == webView);

        Assert.False(row.CanTick);
        Assert.Equal("Essential: kept unless you allow it", row.Note);

        page.AllowEssentials = true;
        Assert.True(row.CanTick);
        row.IsTicked = true;
        Assert.Contains("Look again at this one:", page.ConfirmText(page.Ticked));

        page.AllowEssentials = false;
        Assert.False(row.IsTicked);
        Assert.Empty(page.Ticked);
    }

    private async Task<ProgramsViewModel> Page()
    {
        var page = new ProgramsViewModel(new Fixed([Vlc, Code, Calculator, Shell]), _local, _admin, _log);
        await page.ShowAsync();
        return page;
    }

    private sealed class Fixed(IReadOnlyList<InstalledProgram> programs) : IProgramInventory
    {
        public Task<(IReadOnlyList<InstalledProgram> Programs, IReadOnlyList<string> Problems)> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult((programs, (IReadOnlyList<string>)[]));
    }

    private sealed class Recording : IUpdateInstaller
    {
        public List<UpdateJob> Jobs { get; } = [];

        public Task<IReadOnlyList<UpdateOutcome>> InstallAsync(IReadOnlyList<UpdateJob> jobs, IProgress<UpdateOutcome> progress, CancellationToken stop)
        {
            Jobs.AddRange(jobs);
            return Task.FromResult<IReadOnlyList<UpdateOutcome>>([.. jobs.Select(j => new UpdateOutcome(j.Id, UpdateStatus.Updated, "Removed."))]);
        }
    }
}
