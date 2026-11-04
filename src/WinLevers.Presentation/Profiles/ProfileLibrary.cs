namespace WinLevers.Presentation.Profiles;

/// <summary>A profile saved in the library, and the file it is in.</summary>
/// <param name="Path">The .winlevers file.</param>
/// <param name="Profile">What it holds.</param>
public sealed record SavedProfile(string Path, SettingsProfile Profile)
{
    /// <summary>"Saved 2026-11-04 14:02 on PC-1".</summary>
    public string SavedText =>
        $"Saved {Profile.SavedUtc.ToLocalTime():yyyy-MM-dd HH:mm}" + (Profile.Machine.Length > 0 ? $" on {Profile.Machine}" : string.Empty)
        + (Profile.Author.Length > 0 ? $" by {Profile.Author}" : string.Empty);
}

/// <summary>The profiles kept on this PC: one .winlevers file each, in a folder under %LOCALAPPDATA%.</summary>
/// <remarks>
/// Plain files rather than a database, so a profile in the library is the
/// same file that is sent to someone, and can be copied in or out by hand.
/// A file that does not read as a profile is skipped, never fatal.
/// </remarks>
public sealed class ProfileLibrary(string? folder = null)
{
    /// <summary>Where the library lives unless told otherwise.</summary>
    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinLevers", "profiles");

    /// <summary>The folder in use.</summary>
    public string Folder { get; } = folder ?? DefaultFolder;

    /// <summary>Every profile in the library, newest first.</summary>
    public IReadOnlyList<SavedProfile> List()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        var found = new List<SavedProfile>();

        foreach (var path in Directory.EnumerateFiles(Folder, "*" + SettingsProfile.Extension))
        {
            if (Read(path) is { } profile)
            {
                found.Add(new SavedProfile(path, profile));
            }
        }

        return [.. found.OrderByDescending(p => p.Profile.SavedUtc)];
    }

    /// <summary>Reads one file, or null when it is not a profile this build can read.</summary>
    public static SettingsProfile? Read(string path)
    {
        try
        {
            return new FileInfo(path).Length > SettingsProfile.MaxBytes ? null : SettingsProfile.FromJson(File.ReadAllText(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Saves a profile, over the file it was loaded from when given, otherwise under a new name from the profile's.</summary>
    /// <returns>The file written.</returns>
    public string Save(SettingsProfile profile, string? replacing = null)
    {
        Directory.CreateDirectory(Folder);

        var path = replacing is not null && IsInLibrary(replacing) ? replacing : FreeName(profile.Name);
        File.WriteAllText(path, profile.ToJson());
        return path;
    }

    /// <summary>Removes a profile from the library; a file outside the library is never touched.</summary>
    public void Delete(string path)
    {
        if (IsInLibrary(path) && File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>A file name from a profile's name: letters, digits, spaces and dashes, never a path.</summary>
    public static string FileNameFor(string name)
    {
        var safe = new string([.. name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '-')]).Trim(' ', '-', '.');
        return (safe.Length == 0 ? "profile" : safe.Length > 60 ? safe[..60] : safe) + SettingsProfile.Extension;
    }

    /// <summary>Whether a path is a file in the library's folder.</summary>
    public bool Contains(string path)
    {
        try
        {
            return IsInLibrary(path) && File.Exists(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private bool IsInLibrary(string path) =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Folder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    private string FreeName(string name)
    {
        var file = FileNameFor(name);
        var path = Path.Combine(Folder, file);

        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(Folder, $"{Path.GetFileNameWithoutExtension(file)} ({n}){SettingsProfile.Extension}");
        }

        return path;
    }
}
