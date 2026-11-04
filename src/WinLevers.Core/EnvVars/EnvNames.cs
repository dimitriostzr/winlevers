namespace WinLevers.Core.EnvVars;

/// <summary>Well-known variable names and helpers. Variable names are case-insensitive on Windows.</summary>
public static class EnvNames
{
    /// <summary>The PATH variable's name as Windows stores it.</summary>
    public const string Path = "Path";
    /// <summary>The variable that lists which file extensions are programs.</summary>
    public const string PathExt = "PATHEXT";
    /// <summary>PATHEXT as Windows sets it out of the box.</summary>
    public const string DefaultPathExt = ".COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC";

    /// <summary>Variable names are case-insensitive on Windows.</summary>
    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>Variables whose value is a semicolon-separated list and gets a list editor.</summary>
    private static readonly HashSet<string> s_listVariables = new(Comparer)
    {
        "Path", "PATHEXT", "PSModulePath", "LIB", "INCLUDE", "LIBPATH", "CLASSPATH", "PYTHONPATH",
    };

    /// <summary>Variables Windows concatenates (Machine value, then User value) instead of letting User override Machine.</summary>
    private static readonly HashSet<string> s_concatenatedVariables = new(Comparer) { "Path", "LibPath", "Os2LibPath" };

    /// <summary>Whether a name is PATH.</summary>
    public static bool IsPath(string name) => Comparer.Equals(name, Path);

    /// <summary>Whether a variable holds a semicolon-separated list and gets the list editor.</summary>
    public static bool IsListVariable(string name) => s_listVariables.Contains(name);

    /// <summary>Whether Windows joins the machine and user values instead of letting the user value win.</summary>
    public static bool IsConcatenated(string name) => s_concatenatedVariables.Contains(name);
}
