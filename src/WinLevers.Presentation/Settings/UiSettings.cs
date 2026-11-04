using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinLevers.Presentation.Settings;

/// <summary>Which theme the window should use.</summary>
public enum AppTheme
{
    /// <summary>Follow Windows, and follow it live.</summary>
    System,

    /// <summary>Always light.</summary>
    Light,

    /// <summary>Always dark.</summary>
    Dark,
}

/// <summary>Everything the app remembers between runs.</summary>
public sealed class UiSettings
{
    /// <summary>Light, dark, or follow Windows.</summary>
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>The last window bounds, null before the first close.</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>Whether inbox and system apps are hidden from the grid.</summary>
    public bool HideSystemComponents { get; set; }

    /// <summary>Whether every second row of a table is lightly shaded.</summary>
    public bool AlternateRowShading { get; set; } = true;

    /// <summary>Whether a row denied under the active lens is tinted red.</summary>
    public bool TintDeniedRows { get; set; } = true;

    /// <summary>How the left-most column shows the areas.</summary>
    public SidebarStyle Sidebar { get; set; } = SidebarStyle.IconsAndLabels;

    /// <summary>How wide the column of an area's pages is, in pixels; the user drags it.</summary>
    public double PagesColumnWidth { get; set; } = 272;

    /// <summary>Whether apps an installer starts when it finishes are closed again after an update.</summary>
    public bool CloseAppsAfterUpdate { get; set; } = true;

    /// <summary>Seconds between samples on the Connections page.</summary>
    public int ConnectionsRefreshSeconds { get; set; } = 2;

    /// <summary>The pages pinned to Home, by <see cref="Home.Shortcuts"/> key.</summary>
    public List<string> HomeShortcuts { get; set; } = [];

    /// <summary>Which search engine the search buttons use.</summary>
    public SearchEngine SearchEngine { get; set; } = SearchEngine.Google;

    /// <summary>The app lock: its passcode's hash and when it locks.</summary>
    public Lock.LockSettings Lock { get; set; } = new();

    /// <summary>Which events show a Windows notification.</summary>
    public Notifications.NotificationSettings Notifications { get; set; } = new();

    /// <summary>The areas and pages turned off.</summary>
    public FeatureSettings Features { get; set; } = new();
}

/// <summary>Loads and saves <see cref="UiSettings"/> as JSON.</summary>
/// <remarks>
/// Deliberately a file under %LOCALAPPDATA%, never the registry. This
/// application writes enough of the registry as it is, and keeping its own
/// configuration out of a hive it also edits means a bug in the lever code can
/// never corrupt the settings a user would need to recover.
/// </remarks>
public sealed class UiSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    /// <summary>Creates a store over a file, which need not exist yet.</summary>
    public UiSettingsStore(string? path = null) => _path = path ?? DefaultPath;

    /// <summary>Where settings live unless told otherwise.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinLevers",
        "settings.json");

    /// <summary>The settings in force, replaced by <see cref="Load"/>.</summary>
    public UiSettings Current { get; private set; } = new();

    /// <summary>Reads the file, falling back to defaults if it is unusable.</summary>
    /// <remarks>
    /// A corrupt or unreadable settings file must not stop the app starting.
    /// Losing a remembered window position is a nuisance; refusing to launch the
    /// only tool that can undo a bad batch is not.
    /// </remarks>
    public UiSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                Current = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(_path), Options) ?? new();
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            Current = new UiSettings();
        }

        return Current;
    }

    /// <summary>Writes the current settings, swallowing an unwritable path.</summary>
    public void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_path, JsonSerializer.Serialize(Current, Options));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing here is worth interrupting the user for, and there is no
            // recovery: the next launch simply starts from defaults.
        }
    }
}
