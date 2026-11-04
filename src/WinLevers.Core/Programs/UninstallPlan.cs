using System.Text.RegularExpressions;

namespace WinLevers.Core.Programs;

/// <summary>How to remove a desktop program: the program to start, its arguments, and whether it runs without a window.</summary>
/// <param name="FileName">The program, as registered; environment variables are expanded when it is started.</param>
/// <param name="Arguments">Its arguments.</param>
/// <param name="Silent">Whether it removes the program without asking anything.</param>
public sealed partial record UninstallPlan(string FileName, string Arguments, bool Silent)
{
    /// <summary>The quietest way the program's own registration allows, or null when it has none.</summary>
    /// <remarks>
    /// In order: Windows Installer by product code, quietly; the quiet command
    /// the installer registered; an Inno Setup uninstaller with its documented
    /// silent switches; otherwise the registered command as it is, which opens
    /// the program's own uninstaller for the user to step through.
    /// </remarks>
    public static UninstallPlan? For(InstalledProgram program)
    {
        if (program.MsiProductCode is { } code)
        {
            return Msi(code);
        }

        if (program.QuietUninstallCommand is { } quiet && Split(quiet) is var (quietFile, quietArgs))
        {
            return new UninstallPlan(quietFile, quietArgs, true);
        }

        if (program.UninstallCommand is not { } command || Split(command) is not var (file, args))
        {
            return null;
        }

        var exe = Path.GetFileName(file);

        // "MsiExec.exe /I{…}" opens the maintenance dialog; removing by the
        // code it names is what the entry means.
        if (exe.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || exe.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            return ProductCode().Match(args) is { Success: true } match ? Msi(match.Value) : new UninstallPlan(file, args, false);
        }

        if (InnoUninstaller().IsMatch(exe))
        {
            return new UninstallPlan(file, $"{args} /VERYSILENT /SUPPRESSMSGBOXES /NORESTART".Trim(), true);
        }

        return new UninstallPlan(file, args, false);
    }

    /// <summary>Splits a registered command into program and arguments, or null when it is empty.</summary>
    /// <remarks>
    /// Installers register both quoted paths and unquoted ones with spaces,
    /// such as C:\Program Files\App\uninstall.exe /x; an unquoted command is
    /// cut after its first ".exe".
    /// </remarks>
    public static (string File, string Arguments)? Split(string command)
    {
        var text = command.Trim();

        if (text.Length == 0)
        {
            return null;
        }

        if (text[0] == '"')
        {
            var close = text.IndexOf('"', 1);
            return close < 0 ? (text.Trim('"'), string.Empty) : (text[1..close], text[(close + 1)..].Trim());
        }

        var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);

        if (exe >= 0 && (exe + 4 == text.Length || text[exe + 4] == ' '))
        {
            return (text[..(exe + 4)], text[(exe + 4)..].Trim());
        }

        var space = text.IndexOf(' ');
        return space < 0 ? (text, string.Empty) : (text[..space], text[(space + 1)..].Trim());
    }

    /// <summary>What a Windows Installer exit code means: removed, removed but needing a restart, cancelled, or failed.</summary>
    public static (bool Removed, bool Restart, bool Cancelled) MsiResult(int exitCode) => exitCode switch
    {
        0 or 1605 => (true, false, false),
        3010 or 1641 => (true, true, false),
        1602 or 1223 => (false, false, true),
        _ => (false, false, false),
    };

    private static UninstallPlan Msi(string code) => new("msiexec.exe", $"/x {code} /qn /norestart", true);

    [GeneratedRegex(@"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}")]
    private static partial Regex ProductCode();

    [GeneratedRegex(@"^unins\d{3}\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex InnoUninstaller();
}
