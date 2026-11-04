using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Core.EnvVars;
using WinLevers.Core.Registry;

namespace WinLevers.Presentation.EnvVars;

/// <summary>The Environment section: one reading of the machine, shared by the Variables and PATH pages.</summary>
/// <remarks>
/// One reading rather than one per page, so the two pages never disagree about
/// what PATH is, and a save from either refreshes both.
/// </remarks>
public sealed partial class EnvironmentViewModel : ObservableObject
{
    private readonly EnvironmentService _service;

    /// <summary>Creates the section over the service that reads and saves.</summary>
    public EnvironmentViewModel(EnvironmentService service)
    {
        _service = service;
    }

    /// <summary>The Variables page.</summary>
    public VariablesViewModel Variables { get; } = new();

    /// <summary>The PATH page.</summary>
    public PathHealthViewModel Path { get; } = new();

    /// <summary>Whether a reading is under way.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>When the variables were last read, or what the last save did.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Why the variables could not be read, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    public partial string LoadError { get; set; } = string.Empty;

    /// <summary>Whether the last reading failed.</summary>
    public bool HasLoadError => LoadError.Length > 0;

    /// <summary>Reads the variables again and checks PATH.</summary>
    /// <remarks>
    /// Off the UI thread: the health check looks up every PATH folder on disk,
    /// and one on a sleeping network drive can take seconds.
    /// </remarks>
    public async Task RefreshAsync(string? status = null)
    {
        IsBusy = true;

        try
        {
            var analysis = await Task.Run(_service.Load);
            Variables.Load(analysis, _service.FileSystem);
            Path.Load(analysis);
            LoadError = string.Empty;
            Status = status ?? $"Read at {DateTime.Now:HH:mm}.";
        }
        catch (RegistryAccessDeniedException exception)
        {
            LoadError = $"The variables could not be read: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Saves a reviewed plan. Slow: may wait on the administrator prompt.</summary>
    public EnvironmentSaveResult Save(ChangePlan plan) => _service.Save(plan);

    /// <summary>The line the pages show after a save.</summary>
    public static string Describe(EnvironmentSaveResult result) => result switch
    {
        { Problem: { } problem } => problem,
        { Succeeded: true } => $"Saved at {DateTime.Now:HH:mm}. {EnvironmentSaveResult.OpenProgramsNote}",
        { PartlyApplied: true } => "Some of the changes were saved and some were not. You can undo the saved part from History.",
        _ => "Nothing was changed.",
    };
}
