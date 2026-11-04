using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Settings;

/// <summary>Which areas and pages the user has turned off, as saved.</summary>
/// <remarks>
/// Names rather than enum values, and a list of what is off rather than what
/// is on. An area added in a later version is then on without the user doing
/// anything, and a name a later version no longer knows is skipped instead of
/// failing the whole settings file.
/// </remarks>
public sealed class FeatureSettings
{
    /// <summary>The areas turned off, by <see cref="AppSection"/> name.</summary>
    public List<string> OffAreas { get; set; } = [];

    /// <summary>The pages turned off, by <see cref="LensKind"/> name.</summary>
    public List<string> OffPages { get; set; } = [];
}

/// <summary>The areas and pages the user has turned on or off in Settings.</summary>
/// <remarks>
/// An area that is off leaves the left-most column, Home and the full report,
/// and nothing it would read is read. Turning one off changes nothing on the
/// PC. Home, History, Settings and About cannot be turned off: History is how
/// a change is undone, and Settings is how an area is turned back on.
/// </remarks>
public sealed class Features
{
    private readonly Func<FeatureSettings> _settings;
    private readonly Action _save;

    /// <summary>Creates the switches over the saved settings.</summary>
    public Features(Func<FeatureSettings> settings, Action save)
    {
        _settings = settings;
        _save = save;
    }

    /// <summary>Every area and page on to start with, kept in memory only; for tests and a host without settings.</summary>
    public Features()
        : this(new FeatureSettings())
    {
    }

    private Features(FeatureSettings settings)
        : this(() => settings, () => { })
    {
    }

    /// <summary>Raised after any area or page is turned on or off.</summary>
    public event EventHandler? Changed;

    /// <summary>Whether an area can be turned off at all.</summary>
    public static bool CanTurnOff(AppSection area) =>
        area is not (AppSection.Home or AppSection.History or AppSection.Settings or AppSection.About);

    /// <summary>Whether a page can be turned off on its own, apart from its area.</summary>
    /// <remarks>
    /// The per-app grid and its lever pages go with the area: they are what
    /// the area is. The other pages of the always-on areas can go.
    /// </remarks>
    public static bool CanTurnOff(LensKind page) =>
        page is not (LensKind.Home or LensKind.History or LensKind.Settings or LensKind.About
            or LensKind.Lever or LensKind.AllApps);

    /// <summary>Whether an area is on.</summary>
    public bool IsOn(AppSection area) =>
        !CanTurnOff(area) || !_settings().OffAreas.Contains(area.ToString(), StringComparer.Ordinal);

    /// <summary>Whether a page is on: it is, and so is its area.</summary>
    public bool IsOn(LensKind page) =>
        IsOn(SectionViewModel.Of(page))
        && (!CanTurnOff(page) || !_settings().OffPages.Contains(page.ToString(), StringComparer.Ordinal));

    /// <summary>Whether a page's own switch is on, whatever its area's is.</summary>
    public bool IsPageSwitchOn(LensKind page) =>
        !CanTurnOff(page) || !_settings().OffPages.Contains(page.ToString(), StringComparer.Ordinal);

    /// <summary>How many areas and pages are off.</summary>
    public int OffCount => _settings().OffAreas.Count + _settings().OffPages.Count;

    /// <summary>Turns an area on or off; one that cannot be turned off is left alone.</summary>
    public void Set(AppSection area, bool on)
    {
        if (CanTurnOff(area) && Toggle(_settings().OffAreas, area.ToString(), on))
        {
            Saved();
        }
    }

    /// <summary>Turns a page on or off; one that cannot be turned off is left alone.</summary>
    public void Set(LensKind page, bool on)
    {
        if (CanTurnOff(page) && Toggle(_settings().OffPages, page.ToString(), on))
        {
            Saved();
        }
    }

    /// <summary>Turns everything back on.</summary>
    public void TurnAllOn()
    {
        var settings = _settings();

        if (settings.OffAreas.Count + settings.OffPages.Count == 0)
        {
            return;
        }

        settings.OffAreas.Clear();
        settings.OffPages.Clear();
        Saved();
    }

    // The lists hold what is off, so on removes and off adds. Says whether
    // anything changed, so a repeated click saves nothing.
    private static bool Toggle(List<string> off, string name, bool on)
    {
        if (on)
        {
            return off.RemoveAll(n => n == name) > 0;
        }

        if (off.Contains(name, StringComparer.Ordinal))
        {
            return false;
        }

        off.Add(name);
        return true;
    }

    private void Saved()
    {
        _save();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
