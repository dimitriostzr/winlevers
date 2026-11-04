namespace WinLevers.Core.Programs;

/// <summary>Which app opens one file type or link.</summary>
/// <param name="Type">".pdf" for a file type, "https" for a link.</param>
/// <param name="Group">Web, Documents, Images and so on.</param>
/// <param name="ProgId">What Windows records as the choice, or null when none was made and Windows decides.</param>
/// <param name="AppName">The app's name, as Windows gives it.</param>
/// <param name="AppPath">The program, when it is a desktop one.</param>
public sealed record DefaultApp(string Type, string Group, string? ProgId, string AppName, string? AppPath)
{
    /// <summary>Whether it is a link type such as https rather than a file type.</summary>
    public bool IsLink => !Type.StartsWith('.');
}

/// <summary>A default that changed since WinLevers last looked.</summary>
/// <param name="Type">The type.</param>
/// <param name="Before">The app it was.</param>
/// <param name="After">The app it is.</param>
public sealed record DefaultAppChange(string Type, string Before, string After);

/// <summary>Reads defaults, and opens Windows' own chooser to change one.</summary>
/// <remarks>
/// Windows 11 guards these settings with a hash and, since 2024, a driver
/// (UCPD) that blocks other programs writing them; a value written directly
/// is ignored or reset. Windows' chooser is the supported way, and records
/// "Always use this app" properly.
/// </remarks>
public interface IDefaultApps
{
    /// <summary>The defaults for these types. Never throws.</summary>
    IReadOnlyList<DefaultApp> Read(IEnumerable<(string Type, string Group)> types);

    /// <summary>Every file type the user has chosen a default for.</summary>
    IReadOnlyList<string> ChosenTypes();

    /// <summary>Opens Windows' "Select an app" chooser for a type, over a window; true when the user picked one.</summary>
    bool Choose(string type, IntPtr owner);
}

/// <summary>Keeps the defaults as last seen, by type: what app.</summary>
public interface IDefaultAppsSeenStore
{
    /// <summary>Type to app name, or null the first time.</summary>
    IReadOnlyDictionary<string, string>? Load();

    /// <summary>Records them.</summary>
    void Save(IReadOnlyDictionary<string, string> seen);
}

/// <summary>The types worth showing, and comparing with what was seen.</summary>
public static class DefaultAppTypes
{
    /// <summary>The everyday file types and links, by group.</summary>
    public static IReadOnlyList<(string Type, string Group)> Common { get; } =
    [
        ("http", "Web"), ("https", "Web"), (".htm", "Web"), (".html", "Web"),
        ("mailto", "Email and calls"), ("tel", "Email and calls"),
        (".pdf", "Documents"), (".txt", "Documents"), (".md", "Documents"), (".rtf", "Documents"), (".docx", "Documents"), (".xlsx", "Documents"),
        (".pptx", "Documents"), (".odt", "Documents"), (".csv", "Documents"), (".json", "Documents"), (".xml", "Documents"), (".log", "Documents"),
        (".jpg", "Images"), (".jpeg", "Images"), (".png", "Images"), (".gif", "Images"), (".webp", "Images"), (".heic", "Images"), (".bmp", "Images"), (".svg", "Images"),
        (".mp4", "Video"), (".mkv", "Video"), (".mov", "Video"), (".avi", "Video"), (".webm", "Video"), (".wmv", "Video"),
        (".mp3", "Music"), (".m4a", "Music"), (".flac", "Music"), (".wav", "Music"), (".ogg", "Music"), (".aac", "Music"),
        (".zip", "Archives"), (".7z", "Archives"), (".rar", "Archives"), (".tar", "Archives"), (".gz", "Archives"),
    ];

    /// <summary>What changed between the defaults seen and now; types new to either side are left out.</summary>
    public static IReadOnlyList<DefaultAppChange> Changes(IReadOnlyDictionary<string, string> seen, IEnumerable<DefaultApp> now) =>
        [.. now.Where(d => seen.TryGetValue(d.Type, out var was) && was != d.AppName).Select(d => new DefaultAppChange(d.Type, seen[d.Type], d.AppName))];
}
