using System.Text.RegularExpressions;

namespace WinLevers.Core.EnvVars.Analysis;

/// <summary>Guesses which application a PATH folder belongs to, so dead entries can say who left them.</summary>
public static partial class AppInference
{
    // Checked in this order, so put specific names before broad vendors (Java before Oracle).
    private static readonly (string Segment, string App)[] s_known =
    [
        ("nodejs", "Node.js"),
        ("nvm", "nvm for Windows"),
        ("Volta", "Volta"),
        ("pnpm", "pnpm"),
        ("Yarn", "Yarn"),
        ("Git", "Git for Windows"),
        ("GitHub CLI", "GitHub CLI"),
        ("Microsoft VS Code", "Visual Studio Code"),
        ("dotnet", ".NET"),
        ("Docker", "Docker Desktop"),
        ("Go", "Go"),
        (".cargo", "Rust"),
        ("Anaconda3", "Anaconda"),
        ("miniconda3", "Miniconda"),
        ("Eclipse Adoptium", "Eclipse Temurin (Java)"),
        ("Java", "Java"),
        ("Oracle", "Oracle"),
        ("PowerShell", "PowerShell"),
        ("CMake", "CMake"),
        ("PuTTY", "PuTTY"),
        ("NVIDIA Corporation", "an NVIDIA driver"),
        ("Microsoft SQL Server", "Microsoft SQL Server"),
        ("JetBrains", "a JetBrains IDE"),
        ("Calibre2", "calibre"),
        ("scoop", "Scoop"),
        ("chocolatey", "Chocolatey"),
    ];

    /// <summary>Folders that hold applications rather than being one.</summary>
    private static readonly HashSet<string> s_containers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program Files", "Program Files (x86)", "ProgramData", "Programs", "AppData", "Local", "Roaming",
        "Users", "Common Files", "Apps", "tools",
    };

    /// <summary>Subfolder names that say nothing about the application.</summary>
    private static readonly HashSet<string> s_generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "cmd", "sbin", "lib", "libexec", "Scripts", "x64", "x86", "amd64", "arm64", "Binn", "Tools", "current",
    };

    /// <summary>The application a folder probably belongs to, or null when nothing in its path says.</summary>
    public static string? Guess(string path)
    {
        var segments = path.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToList();

        foreach (var segment in segments)
        {
            var python = PythonFolder().Match(segment);
            if (python.Success)
            {
                return $"Python {python.Groups[1].Value}.{python.Groups[2].Value}";
            }
        }

        foreach (var (name, app) in s_known)
        {
            if (segments.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return app;
            }
        }

        // Generic: the first meaningful folder below a container such as Program Files.
        var containerIndex = segments.FindIndex(s_containers.Contains);
        if (containerIndex < 0)
        {
            return null;
        }

        return segments
            .Skip(containerIndex + 1)
            .FirstOrDefault(s => !s_containers.Contains(s) && !s_generic.Contains(s) && !LooksLikeUserName(segments, s));
    }

    // C:\Users\<name>\AppData\...: the user name is not an application.
    private static bool LooksLikeUserName(List<string> segments, string segment)
    {
        var users = segments.FindIndex(s => s.Equals("Users", StringComparison.OrdinalIgnoreCase));
        return users >= 0 && users + 1 < segments.Count && segments[users + 1] == segment;
    }

    [GeneratedRegex(@"^Python(\d)(\d{1,2})(?:-32|-arm64)?$", RegexOptions.IgnoreCase)]
    private static partial Regex PythonFolder();
}
