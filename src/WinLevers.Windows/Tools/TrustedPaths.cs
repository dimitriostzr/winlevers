using System.Text.RegularExpressions;

namespace WinLevers.Windows.Tools;

/// <summary>Paths for programs and folders as Windows itself knows them, for code that may run as an administrator.</summary>
/// <remarks>
/// A program started by bare name is looked for in the folder the process
/// started in, and machine-wide variables such as %WINDIR% come from the
/// environment, which a user can add to. Both are replaced here by what the
/// system reports through its own folder functions.
/// </remarks>
public static partial class TrustedPaths
{
    /// <summary>A program in System32, by its file name.</summary>
    public static string System(string program) => Path.Combine(Environment.SystemDirectory, program);

    /// <summary>A program in the Windows folder, by its file name.</summary>
    public static string Windows(string program) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), program);

    /// <summary>Expands %VARIABLES%: the machine-wide ones from Windows' known folders, any others from the environment.</summary>
    public static string Expand(string text)
    {
        var machine = Variable().Replace(text, m => Known(m.Groups[1].Value) ?? m.Value);
        return Environment.ExpandEnvironmentVariables(machine);
    }

    private static string? Known(string name)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        return name.ToUpperInvariant() switch
        {
            "WINDIR" or "SYSTEMROOT" => windows,
            "SYSTEMDRIVE" => Path.GetPathRoot(windows)?.TrimEnd('\\'),
            "PROGRAMFILES" or "PROGRAMW6432" => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "PROGRAMFILES(X86)" => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "COMMONPROGRAMFILES" or "COMMONPROGRAMW6432" => Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
            "COMMONPROGRAMFILES(X86)" => Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
            "PROGRAMDATA" or "ALLUSERSPROFILE" => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            _ => null,
        } is { Length: > 0 } path ? path : null;
    }

    [GeneratedRegex(@"%([^%]+)%")]
    private static partial Regex Variable();
}
